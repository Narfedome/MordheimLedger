using MordheimLedgerApp.Core.Models;
using MordheimLedgerApp.Core.Rules;
using MordheimLedgerApp.Core.Services;
using MordheimLedgerApp.Presentation.EndOfGame;
using MordheimLedgerApp.Services;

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
/// 2. apports - Exploration, Récompenses du scénario, objets rares achetés (ReserveGains), équipement
///    rendu par les renvois, achats de l'étape Achat/Vente ;
/// 3. ventes (PendingSales) ;
/// 4. recrutement - réserve consommée en priorité par les vétérans (PlanTopUps) puis par les picks
///    FromReserve des nouvelles recrues ;
/// 5. déplacements de Réallouer (_reallocationReserveMoves).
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
/// ce qu'une recrue prend dans la réserve est recalculé en direct (ConsumeRecruitment/RecruitPickCost),
/// jamais figé. RemoveByKey reste tolérant par sécurité.</summary>
public partial class EndOfGamePageViewModel
{
    /// <summary>Déplacements de/vers la Réserve à l'étape Réallouer, dans l'ordre chronologique (un objet
    /// peut y entrer puis en ressortir) : Out = clé de la ligne quittée, In = ce qui arrive.</summary>
    private readonly List<ReserveMove> _reallocationReserveMoves = new();

    private sealed record ReserveMove(ReserveLineKey? Out, int Quantity, ReserveInflow? In);

    /// <summary>Nouvelle session sur cet instantané, et nouveaux groupes Résultat, Blessures, Exploration et Mercenaires dessus, avec les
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
        Mercenaries.IsPersonaRecruitedThisGame = id => RareItemSearchEntries.Any(e => e.IsRecruited && e.SelectedCharacter?.Id == id);
        if (Exploration is not null) Exploration.PropertyChanged -= OnExplorationPropertyChanged;
        Exploration = CreateExploration(session);
        session.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName == nameof(EndOfGameSession.Draft)) NotifyTreasuryChanged();
        };

        session.Register(new DelegateDraftContributor(DraftStage.AfterExploration,
            draft => draft.TreasuryInput = WithExplorationTreasury(draft.TreasuryInput)));
        foreach (var contributor in Exploration.Contributors)
            session.Register(contributor);
        foreach (var contributor in Mercenaries.Contributors)
            session.Register(contributor);
        session.Register(new DelegateDraftContributor(DraftStage.BeforeSales, draft =>
        {
            foreach (var paymentLine in AlternativePaymentLines().Values)
                draft.Reserve.RemoveSource(paymentLine.SourceId!.Value);
        }));
        // Apports à la réserve dans l'ordre des étapes : Exploration, scénario (groupe Résultat), objets rares achetés.
        session.Register(Exploration.ReserveItemsContributor);
        foreach (var contributor in Result.Contributors)
            session.Register(contributor);
        session.Register(new DelegateDraftContributor(DraftStage.BeforeSales, draft =>
        {
            foreach (var inflow in RarePurchaseGains())
                draft.Reserve.Add(inflow, ReserveLineOrigin.RarePurchase);
        }));
        session.Register(new DelegateDraftContributor(DraftStage.BeforeSales, draft =>
        {
            foreach (var inflow in PendingDismissedEquipment())
                draft.Reserve.Add(inflow, ReserveLineOrigin.Dismissal);
        }));
        session.Register(new DelegateDraftContributor(DraftStage.BeforeSales, draft =>
        {
            foreach (var pick in PurchasedReserveItems)
                draft.Reserve.Add(pick.Item, pick.MaterialRule, 1, ReserveLineOrigin.Purchase);
        }));
        session.Register(new DelegateDraftContributor(DraftStage.AfterSales, draft =>
        {
            foreach (var sale in PendingSales.Where(s => s.ReserveKey is not null))
                draft.Reserve.RemoveByKey(sale.ReserveKey!, sale.SelectedQuantity);
        }));
        session.Register(new DelegateDraftContributor(DraftStage.AfterRecruitment, draft => ConsumeRecruitment(draft.Reserve)));
        session.Register(new DelegateDraftContributor(DraftStage.Final, draft =>
        {
            foreach (var move in _reallocationReserveMoves)
            {
                if (move.Out is { } key) draft.Reserve.RemoveByKey(key, move.Quantity);
                if (move.In is { } inflow) draft.Reserve.Add(inflow, ReserveLineOrigin.Reallocation);
            }
        }));
        session.Register(new DelegateDraftContributor(DraftStage.Final, draft => draft.TreasuryInput = WithRecruitmentTreasury(draft.TreasuryInput)));
        return session;
    }

    /// <summary>Stade AfterRecruitment du brouillon : les vétérans (PlanTopUps) puis les picks marqués FromReserve des
    /// nouvelles recrues - 1 exemplaire pour un Héros, group.Count pour un nouveau groupe d'Hommes de main
    /// (tout-ou-rien, voir AddRecruitEquipment's own doc). Renvoie les picks RÉELLEMENT servis par la
    /// réserve : FromReserve n'est qu'une intention posée au moment du pick ; si la réserve ne le couvre
    /// plus (retour en arrière vers la Vente, par exemple), le pick n'y prend rien et redevient payant
    /// (RecruitPickCost) - jamais un objet gratuit sorti de nulle part.</summary>
    private HashSet<EquipmentPick> ConsumeRecruitment(ReserveCollection reserve)
    {
        foreach (var plan in PlanTopUps().Values.SelectMany(p => p))
            reserve.ConsumeUpTo(plan.Equipment.Item.Id, plan.Equipment.MaterialRule?.Id, plan.FromStash);

        var served = new HashSet<EquipmentPick>();
        void Serve(EquipmentPick pick, int needed)
        {
            if (reserve.TotalQuantity(pick.Item.Id, pick.MaterialRule?.Id) < needed) return;
            reserve.ConsumeUpTo(pick.Item.Id, pick.MaterialRule?.Id, needed);
            served.Add(pick);
        }

        foreach (var pick in HeroRecruitRows.SelectMany(r => r.NameSlots).SelectMany(s => s.Equipment).Where(p => p.FromReserve))
            Serve(pick, 1);
        foreach (var group in HenchmanRecruitRows.SelectMany(r => r.HenchmanGroupDrafts))
            foreach (var pick in group.Equipment.Where(p => p.FromReserve))
                Serve(pick, group.Count);
        return served;
    }

    /// <summary>Picks de recrutement réellement servis par la réserve en ce moment (voir
    /// ConsumeRecruitment).</summary>
    private HashSet<EquipmentPick> ServedReservePicks() => ConsumeRecruitment(_session.Draft(DraftStage.AfterSales).Reserve);

    /// <summary>Coût unitaire réel d'un pick de recrutement : son Cost habituel, sauf un pick FromReserve
    /// que la réserve ne couvre plus, alors acheté au plein tarif (matériau compris). Seule formule de coût
    /// d'un pick pour l'aperçu de trésorerie ET pour Terminer.</summary>
    private static int RecruitPickCost(EquipmentPick pick, HashSet<EquipmentPick> served) =>
        pick.FromReserve && !served.Contains(pick)
            ? EquipmentPricing.CalculateCost(pick.Item.Cost, pick.MaterialRule?.CostMultiplier, pick.IsFree || pick.IsReallocated)
            : pick.Cost;

    /// <summary>Ligne réelle cédée par chaque Dramatis Persona recruté contre un objet plutôt que de l'or
    /// (Johann) - une pile entière, première ligne de l'objet pas déjà cédée à un autre personnage. Même
    /// sélection pour la réserve (_session.Draft) et pour l'historique (ApplyRareItemSearchAsync).</summary>
    private Dictionary<RareItemSearchEntry, ReserveLine> AlternativePaymentLines()
    {
        var result = new Dictionary<RareItemSearchEntry, ReserveLine>();
        foreach (var entry in RareItemSearchEntries.Where(e => e.IsRecruited && !e.HasWyrdstoneCost && e.IsPayingWithAlternativeItem))
        {
            var line = _session.Opening.Reserve.FirstOrDefault(w => w.Item.Id == entry.SelectedCharacter!.AlternativePaymentItemId
                && !result.Values.Contains(w));
            if (line is not null) result[entry] = line;
        }
        return result;
    }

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
