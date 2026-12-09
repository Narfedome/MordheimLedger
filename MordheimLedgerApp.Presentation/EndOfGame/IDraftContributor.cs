namespace MordheimLedgerApp.Presentation.EndOfGame;

/// <summary>Une source de décisions de la Fin de partie : elle les applique au brouillon à son stade.</summary>
public interface IDraftContributor
{
    DraftStage Stage { get; }

    void Contribute(WarbandDraft draft);
}

/// <summary>Contributeur défini par une fonction : sert aux parties de la page pas encore extraites en ViewModel
/// d'étape.</summary>
public sealed class DelegateDraftContributor(DraftStage stage, Action<WarbandDraft> contribute) : IDraftContributor
{
    public DraftStage Stage => stage;

    public void Contribute(WarbandDraft draft) => contribute(draft);
}
