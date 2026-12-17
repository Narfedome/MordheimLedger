using MordheimLedgerApp.Core.Models;

namespace MordheimLedgerApp.Core.Rules;

/// <summary>
/// Statut qu'une Blessure grave impose au Héros qui y survit (Malade pour les parties manquées, Retraité pour la retraite
/// forcée) et le jet « Œil crevé » (31), dont la seconde occurrence force la retraite (SeriousInjuryEffectTable).
/// Utilisé par l'écriture (InjuryService, Fin de partie) et par le brouillon (WarriorOutcomeContributions).
/// </summary>
public static class InjuryStatusRules
{
    /// <summary>Œil crevé : -1 CT la première fois, retraite forcée la seconde.</summary>
    public const int BlindedInOneEyeRoll = 31;

    /// <summary>Malade ou Retraité ; null pour un effet qui ne touche pas au statut.</summary>
    public static WarriorStatus? StatusImposedBy(SeriousInjuryEffectKind kind) => kind switch
    {
        SeriousInjuryEffectKind.MissNextGame or SeriousInjuryEffectKind.MissGamesRollD3 => WarriorStatus.Sick,
        SeriousInjuryEffectKind.ForcedRetirement => WarriorStatus.Retired,
        _ => null,
    };

    /// <summary>Le jet fait perdre un œil.</summary>
    public static bool LosesAnEye(int roll) => roll == BlindedInOneEyeRoll;

    /// <summary>Le guerrier a déjà perdu un œil : une de ses blessures couvre le jet 31.</summary>
    public static bool HasLostAnEye(IEnumerable<WarriorInjury> injuries) =>
        injuries.Any(i => InjuryCatalogLookup.RollRangeMatches(i.Item.RollRange, BlindedInOneEyeRoll));
}
