using MordheimLedgerApp.Core.Models;
using MordheimLedgerApp.Core.Rules;
using MordheimLedgerApp.Presentation.EndOfGame;
using MordheimLedgerApp.Services;
using MordheimLedgerApp.Presentation.EndOfGame.Steps.Recruitment;

namespace MordheimLedgerApp.Features.Warbands.EndOfGame;

/// <summary>Réserve d'équipement de la bande : UNE seule source de vérité pour tout le wizard (2026-09-25,
/// retour utilisateur - "le tout c'est qu'on ait qu'une seule source de vérité", fin de l'unification
/// commencée le 2026-09-23 avec ReserveCollection).
///
/// **Principe** : la réserve n'est jamais stockée ni mutée par une étape. _session.Draft la RECALCULE à
/// chaque lecture à partir de l'instantané d'ouverture (_session.Opening) et de toutes les décisions du
/// wizard, enregistrées comme contributeurs du brouillon (StartSession), dans l'ordre du livre :
/// 1. sorties d'avant-Exploration sur la réserve d'origine - "Céder du matériel" (Où est l'Argent ?,
///    MercenaryStepsViewModel) et paiement d'un Dramatis Persona en objet (Johann) ;
/// 2. apports - Exploration, Récompenses du scénario, objets rares achetés (groupe Commerce), équipement
///    rendu par les renvois, achats de l'étape Achat/Vente ;
/// 3. ventes (groupe Commerce) ;
/// 4. recrutement - réserve consommée en priorité par les vétérans (PlanTopUps) puis par les picks
///    FromReserve des nouvelles recrues ;
/// 5. déplacements de Réallouer (groupe Commerce).
/// Chaque étape lit la réserve à SON stade (DraftStage) : la Vente voit l'état avant ventes, le
/// Recrutement l'état après ventes, Réallouer l'état final. Plus aucune copie propre à une étape, plus
/// aucun instantané qui ignore une décision prise ailleurs.
///
/// **Persistance** : une seule écriture à Terminer, ReserveSaveStep, qui compare la réserve finale à
/// l'instantané d'ouverture (ligne réelle réduite/supprimée, ligne nouvelle créée). Les autres Apply*Async
/// ne touchent plus du tout WarbandEquipment - seulement l'équipement porté par les guerriers, la
/// trésorerie et l'historique.
///
/// **Retour en arrière** : une décision qui vise une ligne précise (vente, déplacement de Réallouer)
/// retient sa clé (ReserveLineKey). Pour qu'un changement fait plus haut ne la laisse jamais pointer vers
/// un objet disparu, quitter Achat/Vente ou Réallouer par Précédent annule ces décisions (voir Back()) ;
/// ce qu'une recrue prend dans la réserve est recalculé en direct (ConsumeRecruitment/RecruitPicks),
/// jamais figé. RemoveByKey reste tolérant par sécurité.</summary>
public partial class EndOfGamePageViewModel
{
    /// <summary>Nouvelle session sur cet instantané, et nouveaux groupes Résultat, Blessures, Exploration, Mercenaires et Commerce dessus, avec les
    /// décisions de la page et des groupes comme contributeurs du brouillon, dans l'ordre du livre (ceux du groupe Blessures,
    /// qui portent sur ses lignes de guerriers, sont enregistrés au chargement). Trésorerie : scénario, Blessures et captifs
    /// au stade AfterInjuries, gains et dépenses jusqu'à l'Exploration à AfterExploration, Mercenaires à BeforeSales, recrutement
    /// et commerce à Final - le solde de la page est celui du brouillon final. Une décision d'un groupe relit le solde de
    /// la page.</summary>
    private EndOfGameSession StartSession(WarbandSnapshot opening)
    {
        var session = new EndOfGameSession(opening);
        var connected = new LobbyConnectedGame(_lobby, opening.WarbandId);
        _connectedGame = connected;
        if (Result is not null)
        {
            Result.PropertyChanged -= OnResultPropertyChanged;
            Result.Dispose();
        }
        Result = CreateResult(session, connected);
        if (Advances is not null)
        {
            Advances.PromotedHeroRowAdded -= OnPromotedHeroRowAdded;
            Advances.PromotedHeroRowRemoved -= OnPromotedHeroRowRemoved;
        }
        Advances = CreateAdvances(session);
        Injuries?.Dispose();
        Injuries = CreateInjuries(session, connected);
        if (Mercenaries is not null) Mercenaries.PropertyChanged -= OnMercenariesPropertyChanged;
        Mercenaries = CreateMercenaries(session, connected);
        Mercenaries.IsPersonaRecruitedThisGame = id => Trading.IsPersonaRecruited(id);
        if (Exploration is not null) Exploration.PropertyChanged -= OnExplorationPropertyChanged;
        Exploration = CreateExploration(session);
        if (Trading is not null) Trading.PropertyChanged -= OnTradingPropertyChanged;
        Trading = CreateTrading(session);
        session.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName == nameof(EndOfGameSession.Draft)) NotifyTreasuryChanged();
        };

        foreach (var contributor in Exploration.Contributors)
            session.Register(contributor);
        foreach (var contributor in Mercenaries.Contributors)
            session.Register(contributor);
        foreach (var contributor in Trading.Contributors)
            session.Register(contributor);
        // Apports à la réserve dans l'ordre des étapes : Exploration, scénario (groupe Résultat), objets rares achetés
        // (groupe Commerce), renvois, achats (groupe Commerce).
        session.Register(Exploration.ReserveItemsContributor);
        foreach (var contributor in Result.Contributors)
            session.Register(contributor);
        foreach (var contributor in Trading.ReserveContributors)
            session.Register(contributor);
        session.Register(new DelegateDraftContributor(DraftStage.BeforeSales, draft =>
        {
            foreach (var inflow in PendingDismissedEquipment())
                draft.Reserve.Add(inflow, ReserveLineOrigin.Dismissal);
        }));
        foreach (var contributor in Trading.EquipmentContributors)
            session.Register(contributor);
        session.Register(new DelegateDraftContributor(DraftStage.AfterRecruitment, draft => ConsumeRecruitment(draft.Reserve)));
        session.Register(new DelegateDraftContributor(DraftStage.Final, draft => draft.TreasuryInput = WithRecruitmentTreasury(draft.TreasuryInput)));
        return session;
    }

    /// <summary>Stade AfterRecruitment du brouillon : les vétérans (PlanTopUps), puis les Héros recrutés (un exemplaire) et les
    /// nouveaux groupes (un par figurine). Rend les choix réellement servis par la réserve (voir RecruitPicks).</summary>
    private HashSet<EquipmentPick> ConsumeRecruitment(ReserveCollection reserve)
    {
        foreach (var plan in PlanTopUps().Values.SelectMany(p => p))
            reserve.ConsumeUpTo(plan.Equipment.Item.Id, plan.Equipment.MaterialRule?.Id, plan.FromStash);

        var heroPicks = HeroRecruitRows.SelectMany(r => r.NameSlots).SelectMany(Trading.RecruitedWith).Select(p => (p, 1));
        var groupPicks = HenchmanRecruitRows.SelectMany(r => r.HenchmanGroupDrafts).SelectMany(g => g.Equipment.Select(p => (p, g.Count)));
        return RecruitPicks.TakeFromReserve(reserve, heroPicks.Concat(groupPicks));
    }

    /// <summary>Choix des recrues que la réserve sert en ce moment.</summary>
    private HashSet<EquipmentPick> ServedReservePicks() => ConsumeRecruitment(_session.Draft(DraftStage.AfterSales).Reserve);

    /// <summary>Une ligne d'équipement d'un groupe existant renforcé : combien il en faut pour les
    /// recrues ajoutées, combien viennent de la réserve (gratuits) et le coût de ce qui reste à acheter.</summary>
    private sealed record TopUpEquipmentPlan(WarriorEquipment Equipment, int NeededQty, int FromStash, int ToBuy, int Cost);

    /// <summary>Consommation de la réserve par les groupes existants renforcés (vétérans), dans l'ordre
    /// d'ExistingHenchmanTopUps, depuis la réserve après ventes - un même exemplaire n'est jamais compté
    /// deux fois. Seule définition de ce calcul : lue par GetTopUpBreakdown (aperçu), _session.Draft
    /// (réserve après recrutement) et ApplyHenchmanRecruitmentAsync (Terminer).
    ///
    /// WarriorEquipment.Quantity d'un groupe d'Hommes de main est une quantité PAR MODÈLE (confirmé par
    /// l'utilisateur 2026-09-21) : chaque recrue ajoutée a besoin d'autant d'exemplaires que Quantity.</summary>
    private Dictionary<ExistingHenchmanTopUp, List<TopUpEquipmentPlan>> PlanTopUps()
    {
        var pool = _session.Draft(DraftStage.AfterSales).Reserve.ToPool();
        var plans = new Dictionary<ExistingHenchmanTopUp, List<TopUpEquipmentPlan>>();
        foreach (var topUp in LivingHenchmanTopUps.Where(t => t.AddCount > 0))
        {
            var lines = new List<TopUpEquipmentPlan>();
            var daggersBought = 0;
            foreach (var equipment in topUp.CurrentEquipment)
            {
                var neededQty = topUp.AddCount * equipment.Quantity;
                var key = (equipment.Item.Id, equipment.MaterialRule?.Id);
                var fromStash = Math.Min(pool.GetValueOrDefault(key), neededQty);
                if (fromStash > 0) pool[key] -= fromStash;
                var toBuy = neededQty - fromStash;
                // Dague gratuite (livre des règles - "in addition to his free dagger") : chaque recrue
                // ajoutée est un modèle NEUF qui n'en porte encore aucune - une seule par modèle, comptée sur
                // toutes les lignes de dagues du groupe (deux dagues = deux lignes), jamais gratuite avec un
                // matériau (voir EquipmentPricing.IsFreeDaggerEligible).
                var copiesToPay = toBuy;
                if (equipment.Item.IsFreeDagger && equipment.MaterialRule is null)
                {
                    copiesToPay = EquipmentPricing.DaggersToPay(daggersBought + toBuy, topUp.AddCount)
                        - EquipmentPricing.DaggersToPay(daggersBought, topUp.AddCount);
                    daggersBought += toBuy;
                }
                var cost = copiesToPay * EquipmentPricing.CalculateCost(equipment.Item.Cost, equipment.MaterialRule?.CostMultiplier, isFree: false);
                lines.Add(new TopUpEquipmentPlan(equipment, neededQty, fromStash, toBuy, cost));
            }
            plans[topUp] = lines;
        }
        return plans;
    }
}
