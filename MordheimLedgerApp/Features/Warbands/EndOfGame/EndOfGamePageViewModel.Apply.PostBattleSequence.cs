using MordheimLedgerApp.Core.Data;
using MordheimLedgerApp.Core.Models;
using MordheimLedgerApp.Core.Models.Library;
using MordheimLedgerApp.Core.Rules;
using MordheimLedgerApp.Features.Warbands;
using MordheimLedgerApp.Services;
using MordheimLedgerApp.Core.Services;

namespace MordheimLedgerApp.Features.Warbands.EndOfGame;

/// <summary>Pipeline de persistance de Fin de Partie (Apply*Async) - séquence post-bataille
/// (étapes 1-7 du livre : Prisonniers, Vente de pierre magique, Objets rares, Francs-Tireurs/
/// Wanderers, Dramatis Personae, Une Poignée d'Or, Duel). Scindé depuis EndOfGamePageViewModel.
/// Apply.cs (2026-09-23, retour utilisateur - "on a un view model assez énorme est ce qu'on peut
/// le découper") : pur déplacement de méthode(s), aucun changement de comportement. Voir
/// EndOfGamePageViewModel.cs's Finish() pour l'ordre d'appel complet du pipeline.</summary>
public partial class EndOfGamePageViewModel
{
    /// <summary>Étape "Prisonniers ennemis" (EndOfGamePageViewModel.IsCaptivesStep) - une seule fois
    /// pour toute la bande, pas par guerrier (contrairement à ApplyWarriorOutcomesAsync ci-dessus).
    /// Contrepartie de Capturé (61, un DE NOS guerriers capturé PAR l'adversaire, simplifié en rançon/
    /// mort faute de vrai capteur modélisé, voir SERIOUS_INJURIES_STATUS.md) : ici NOUS sommes le
    /// capteur, donc notre propre type de bande (EndOfGamePageViewModel.IsUndeadWarband/
    /// IsPossessedWarband) est une donnée bien réelle - les 4 issues du livre restent toutes
    /// distinguées plutôt que simplifiées.</summary>
    private async Task ApplyCapturedEnemiesAsync(
        IReadOnlyDictionary<string, WarriorArchetype> warriorArchetypesByOfficialId, List<string> sentences)
    {
        if (Warband is null) return;

        // Les écritures (or, Zombie, XP du chef) : PostBattleSequenceService (Core, testé) ; ici les phrases.
        var outcomes = new List<CaptiveOutcome>();
        // Captifs de la partie connectée (v2, lot 4b) d'abord, puis ceux saisis à la main.
        foreach (var (outcome, sentence) in ConnectedCaptiveOutcomes())
        {
            outcomes.Add(outcome);
            if (sentence is not null) sentences.Add(sentence);
        }
        if (outcomes.Count == 0 && !HasCapturedEnemies) return;
        foreach (var entry in HasCapturedEnemies ? CapturedEnemies : [])
        {
            var hasGold = int.TryParse(entry.GoldAmount, out var gold);
            switch (entry.SelectedFate)
            {
                case CapturedEnemyFate.Ransomed when hasGold:
                    outcomes.Add(new CaptiveOutcome(CaptiveFate.Ransomed, gold));
                    sentences.Add(string.Format(Loc["HistoryCapturedEnemyRansomedSentence"], gold));
                    break;
                case CapturedEnemyFate.SoldToSlavers when hasGold:
                    outcomes.Add(new CaptiveOutcome(CaptiveFate.SoldToSlavers, gold));
                    sentences.Add(string.Format(Loc["HistoryCapturedEnemySoldSentence"], gold));
                    break;
                case CapturedEnemyFate.KilledForZombie:
                    outcomes.Add(new CaptiveOutcome(CaptiveFate.KilledForZombie));
                    sentences.Add(Loc["HistoryCapturedEnemyKilledSentence"]);
                    break;
                case CapturedEnemyFate.SacrificedForXp:
                    outcomes.Add(new CaptiveOutcome(CaptiveFate.SacrificedForXp));
                    break;
            }
        }

        var leader = SurvivingLeader?.Warrior;
        var sacrifices = await _services.Sequence.ApplyCaptivesAsync(Warband, outcomes,
            Henchmen.Select(r => r.Warrior), warriorArchetypesByOfficialId.GetValueOrDefault(OfficialIds.ZombieWarrior), leader);
        for (var i = 0; i < sacrifices; i++)
            sentences.Add(string.Format(Loc["HistoryCapturedEnemySacrificedSentence"], leader!.Name));
    }

    /// <summary>Étape "Vente de pierre magique" (livre, étape 4 - EndOfGamePageViewModel.
    /// IsWyrdstoneSaleStep) : absente du wizard si le stock était vide à l'ouverture (voir Steps), donc
    /// ShardsToSell reste à 0 par défaut dans ce cas - rien à faire, pas besoin de re-vérifier ici.</summary>
    private async Task ApplyWyrdstoneSaleAsync(List<string> sentences)
    {
        if (Warband is null || ShardsToSell <= 0) return;

        var gold = WyrdstoneSaleValue;
        var sold = await _services.Sequence.SellWyrdstoneAsync(Warband, ShardsToSell, gold);
        if (sold > 0) sentences.Add(string.Format(Loc["HistoryWyrdstoneSaleSentence"], sold, gold));
    }

    /// <summary>Étape "Disponibilité des Vétérans" (livre, étape 5 - EndOfGamePageViewModel.
    /// IsAvailableVeteransStep) : toujours présente dans le wizard, donc VeteranExperienceRoll est
    /// toujours renseigné ici (bloqué par ValidateAvailableVeteransStep sinon). Contrairement à un
    /// premier essai de ce chantier, ce pool n'est PAS persisté sur Warband - retour utilisateur
    /// 2026-08-28, texte du livre à l'appui ("Nouvelles recrues et groupes d'Hommes de main existants",
    /// p.144) : ce jet ne sert qu'à recruter DURANT CETTE séquence (étape 8, pas encore construite), les
    /// points excédentaires sont perdus, rien ne se cumule d'une Fin de Partie à l'autre. Juste une
    /// entrée d'Historique pour trace du jet, aucun état durable.</summary>
    private void ApplyAvailableVeterans(List<string> sentences)
    {
        if (!int.TryParse(VeteranExperienceRoll, out var pool)) return;

        sentences.Add(string.Format(Loc["HistoryAvailableVeteransSentence"], pool));
    }

    /// <summary>Étapes "Objets rares" + "Achat" (livre, étape 6, scindée en 2 - EndOfGamePageViewModel.
    /// IsRareItemsStep/IsRareItemPurchaseStep, retour utilisateur 2026-08-28 : jamais d'achat automatique
    /// sur un jet réussi, une case "Acheter" décidée par le joueur sur une étape séparée) : chaque
    /// recherche réellement ACHETÉE (RareItemSearchEntry.IsPurchased - jet réussi ET case cochée ET prix
    /// définitivement connu, le step Achat bloquant Next si le total coché dépasserait la trésorerie) va
    /// dans l'inventaire de bande NON assigné (IWarbandService.AddWarbandEquipmentAsync, même flux qu'un
    /// objet trouvé en Exploration - à équiper plus tard via WarbandInventoryDialog), payé (Warband.
    /// Treasury -= EffectiveCost, prix de base ajusté Gromril/Ithilmar si un matériau est attaché PLUS le
    /// supplément de prix variable éventuel - voir RareItemSearchEntry.EffectiveCost/HasVariablePrice) et
    /// emporte la SpecialRule avec elle (MaterialRule, même mécanisme que "Épée Ornée" - Charrette
    /// Renversée). Une recherche sans objet choisi, ratée, ou décochée ne fait rien pour ce Héros -
    /// aucune pénalité au livre dans aucun de ces cas.</summary>
    /// <summary>Étape Achat/Recrutement (EndOfGamePageViewModel.IsRareItemPurchaseStep) - traite les
    /// deux modes (RareItemSearchEntry.IsSearchingForCharacter) : objets achetés (IsPurchased, inchangé)
    /// ET personnages recrutés (IsRecruited). Un personnage à frais en or (RareItemSearchEntry.
    /// HasHireCost - Johann/Veskit/Marianna, PAS Bertha/None ni Nicodemus/Wyrdstone ni Ulli et Marquand/
    /// Pair) prélève désormais réellement son HireCost sur la trésorerie (2026-09-01, user request),
    /// SAUF s'il a un objet de paiement alternatif ET que le joueur a coché cette option
    /// (IsPayingWithAlternativeItem, ex. Johann/Ombre Cramoisie) - dans ce cas un exemplaire de l'objet
    /// est retiré de l'inventaire de bande à la place (retrait total de la pile, voir DramatisPersona.
    /// AlternativePaymentItemId's own doc - pas de mécanisme de pile partielle dans cette app). Un
    /// personnage sans frais (Bertha) reste inséré gratuitement comme avant.</summary>
    private async Task ApplyRareItemSearchAsync(List<EquipmentItem> localizedEquipment, List<string> sentences)
    {
        if (Warband is null) return;

        // Écritures (prix débités, recrutements, partenaire d'une paire) : PostBattleTradingService (Core, testé) -
        // ici seulement les décisions et l'Historique.
        var itemCosts = new List<int>();
        var recruitments = new List<PersonaRecruitment>();
        foreach (var entry in RareItemSearchEntries.Where(e => e.IsPurchased))
        {
            // L'objet entre dans la réserve via ReserveGains (voir _session.Draft), écrite par ReserveSaveStep.
            var item = entry.SelectedItem!;
            itemCosts.Add(entry.EffectiveCost!.Value);
            var displayName = entry.SelectedMaterial is { } material ? $"{item.Name} ({material.Abbreviation})" : item.Name;
            sentences.Add(string.Format(Loc["HistoryRareItemFoundSentence"], entry.HeroName, displayName));
        }

        // Même sélection que la réserve (_session.Draft retire déjà ces lignes) - ici seulement l'historique.
        var alternativePaymentLines = AlternativePaymentLines();

        foreach (var entry in RareItemSearchEntries.Where(e => e.IsRecruited))
        {
            var persona = entry.SelectedCharacter!;

            if (entry.HasWyrdstoneCost)
            {
                // Nicodemus - "he has no interest in gold... must be paid a wyrdstone shard when he
                // joins the warband" (2026-09-01, "on a qu'a brancher la wyrstone à son paiement"). Pas
                // de repli sur l'or : il n'a aucune option de paiement en or, contrairement à Johann.
                recruitments.Add(new PersonaRecruitment(persona, PersonaPayment.Wyrdstone, entry.EffectiveWyrdstoneCostForShards));
                sentences.Add(string.Format(Loc["HistoryDramatisPersonaRecruitedWyrdstoneSentence"], entry.HeroName, persona.Name));
            }
            else if (!entry.HasHireCost)
            {
                recruitments.Add(new PersonaRecruitment(persona, PersonaPayment.None, 0));
                sentences.Add(string.Format(Loc["HistoryDramatisPersonaRecruitedSentence"], entry.HeroName, persona.Name));
            }
            else if (alternativePaymentLines.TryGetValue(entry, out var paymentStash))
            {
                // L'objet remis est déjà retiré de la réserve (_session.Draft).
                recruitments.Add(new PersonaRecruitment(persona, PersonaPayment.None, 0));
                sentences.Add(string.Format(Loc["HistoryDramatisPersonaRecruitedWithItemSentence"], entry.HeroName, persona.Name, paymentStash.Item.Name));
            }
            else
            {
                // Repli sur l'or si "payer avec l'objet" était coché mais que l'objet a entre-temps
                // disparu de l'inventaire (deux Héros cherchant/recrutant le même personnage la même Fin
                // de Partie, cas limite non bloqué par l'UI) - même comportement que si la case n'avait
                // jamais été cochée. Couvre aussi Ulli & Marquand (FeeKind.Pair, "30 Couronnes d'Or pour
                // les deux" - un seul HireCost partagé, jamais doublé) : sentence dédiée nommant les deux
                // quand persona.PairedWithDramatisPersona est renseigné.
                recruitments.Add(new PersonaRecruitment(persona, PersonaPayment.Gold, persona.HireCost!.Value));
                sentences.Add(persona.PairedWithDramatisPersona is { } pairPartner
                    ? string.Format(Loc["HistoryDramatisPersonaPairRecruitedGoldSentence"], entry.HeroName, persona.Name, pairPartner.Name, persona.HireCost!.Value)
                    : string.Format(Loc["HistoryDramatisPersonaRecruitedGoldSentence"], entry.HeroName, persona.Name, persona.HireCost!.Value));
            }

        }

        // "Ulli et Marquand ne se séparent jamais" : le service recrute aussi le partenaire, sans frais de plus.
        await _services.Trading.ApplyRareItemSearchAsync(Warband, itemCosts, recruitments, localizedEquipment);
    }
}
