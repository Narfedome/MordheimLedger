using CommunityToolkit.Mvvm.ComponentModel;
using MordheimLedgerApp.Core.Rules;

namespace MordheimLedgerApp.Presentation.EndOfGame;

/// <summary>État d'une Fin de partie : l'instantané d'ouverture, jamais muté, et les contributeurs qui y appliquent les
/// décisions des étapes. Le brouillon n'est jamais gardé : <see cref="Draft"/> le recalcule à chaque lecture, si bien
/// qu'une décision devenue sans objet (ligne de réserve disparue) est ignorée sans être effacée, et revient si son
/// objet revient.</summary>
public sealed class EndOfGameSession(WarbandSnapshot opening) : ObservableObject
{
    private readonly List<IDraftContributor> _contributors = new();

    public WarbandSnapshot Opening { get; } = opening;

    public void Register(IDraftContributor contributor) => _contributors.Add(contributor);

    /// <summary>La bande projetée à <paramref name="stage"/> : l'instantané, puis chaque contributeur d'un stade inférieur
    /// ou égal, par stade puis dans l'ordre d'enregistrement.</summary>
    public WarbandDraft Draft(DraftStage stage)
    {
        var draft = new WarbandDraft
        {
            TreasuryInput = new PostBattleTreasuryInput { TreasuryWithGains = Opening.Treasury },
            Wyrdstone = Opening.Wyrdstone,
        };
        foreach (var line in Opening.Reserve)
            draft.Reserve.Add(line.Item, line.MaterialRule, line.Quantity, line.Origin, line.SourceId, line.FoundValueOverride);
        draft.Warriors.AddRange(Opening.Warriors);

        foreach (var contributor in _contributors.Where(c => c.Stage <= stage).OrderBy(c => c.Stage))
            contributor.Contribute(draft);
        return draft;
    }

    /// <summary>À appeler quand une décision change : les lecteurs du brouillon se relisent.</summary>
    public void NotifyDecisionsChanged() => OnPropertyChanged(nameof(Draft));
}
