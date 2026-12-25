using MordheimLedgerApp.Presentation.EndOfGame.Warriors;

namespace MordheimLedgerApp.Presentation.EndOfGame.Steps.Advances;

/// <summary>Ce que le groupe Progression reçoit à l'ouverture : le contexte des promotions de la Fin de partie (déjà
/// transmis aux lignes des guerriers), l'id en base de chaque compétence par id officiel (compétence précise ouverte par
/// un objet porté, voir SkillEligibility.EffectiveExtraSkillOfficialIds) et la valeur de la bande avant la partie
/// (outsider).</summary>
public sealed record AdvanceCatalog(PromotionContext Promotion, IReadOnlyDictionary<string, int> SkillIdsByOfficialId, int RatingBeforeGame)
{
    public static readonly AdvanceCatalog Empty = new(new PromotionContext(() => 0, []), new Dictionary<string, int>(), 0);
}
