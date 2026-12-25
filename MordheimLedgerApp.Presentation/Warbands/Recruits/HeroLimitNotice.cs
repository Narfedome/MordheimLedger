using MordheimLedgerApp.Core.Rules;
using MordheimLedgerApp.Presentation.Text;

namespace MordheimLedgerApp.Presentation.Warbands.Recruits;

/// <summary>Avertissement ambre au recrutement d'un Héros au-delà de la limite de 6, à la création d'une bande comme en Fin de
/// partie : il cite l'auteur du jeu et ne bloque rien (décision de l'utilisateur, 2026-12-25).</summary>
public static class HeroLimitNotice
{
    /// <summary>Vide sous la limite, ou si aucun Héros n'est recruté : la bande était déjà ainsi.</summary>
    /// <param name="heroCount">Héros de la bande qui comptent dans la limite, recrues comprises.</param>
    public static string TextFor(ILocalizer loc, bool recruitsAHero, int heroCount) =>
        recruitsAHero && PromotionRules.ExceedsHeroLimit(heroCount)
            ? string.Format(loc["RecruitHeroLimitFormat"], heroCount, PromotionRules.MaxHeroes)
            : string.Empty;
}
