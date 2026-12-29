using MordheimLedgerApp.Core.Models;
using MordheimLedgerApp.Core.Models.Library;
using MordheimLedgerApp.Core.Rules;
using MordheimLedgerApp.Presentation.Components;
using MordheimLedgerApp.Presentation.EndOfGame.Steps.Trading;

namespace MordheimLedgerApp.Presentation.EndOfGame;

/// <summary>Ce que la Fin de partie demande à l'interface : messages, indicateur de chargement, sélecteurs, fermeture du
/// wizard. L'appli l'implémente avec ses dialogs et Shell ; les tests, avec un faux.</summary>
public interface IEndOfGameDialogs
{
    Task ShowInfoAsync(string title, string message);

    /// <summary>Question à deux boutons, l'action en rouge si <paramref name="destructive"/> ; vrai si le joueur confirme.</summary>
    Task<bool> ConfirmAsync(string title, string message, string confirmLabel, string cancelLabel, bool destructive);

    Task RunWithLoadingAsync(Func<Task> work);

    /// <summary>Exécute <paramref name="change"/>, qui affiche une autre étape, sous l'indicateur de chargement : la vue de l'étape se
    /// construit sur le thread d'interface.</summary>
    Task RunStepChangeAsync(Action change);

    Task CloseAsync();

    /// <summary>La Fin de partie est enregistrée et la fiche de bande revenue à l'écran : rappel « Soutenir le projet », de temps en
    /// temps.</summary>
    Task GameSavedAsync();

    /// <summary>Sélecteur d'équipement ; liste vide si le joueur n'a rien choisi.</summary>
    Task<IReadOnlyList<EquipmentItem>> PickEquipmentAsync(int warbandArchetypeId, bool allowCreate, bool unrestricted);

    /// <summary>Sélecteur d'équipement à l'achat ; liste vide si le joueur n'a rien choisi. <paramref name="availableGold"/> est
    /// affiché, <paramref name="commonOnly"/> écarte les objets rares ; chaque arme ou armure dit lesquels des
    /// <paramref name="carriers"/> peuvent la porter.</summary>
    Task<IReadOnlyList<EquipmentItem>> PickEquipmentAsync(int warbandArchetypeId, int availableGold, bool commonOnly, bool allowCreate,
        bool alreadyHasFreeDagger, IReadOnlyList<EquipmentCarrier> carriers);

    /// <summary>Sélecteur d'équipement d'une recrue : objets communs de la liste d'équipement de son type, sans création ; liste vide si
    /// le joueur n'a rien choisi. <paramref name="availableGold"/> est affiché, le prix compte <paramref name="unitCount"/>
    /// figurines ; <paramref name="reserveQuantities"/> donne, par objet, les exemplaires de la réserve et leur matériau.</summary>
    Task<IReadOnlyList<EquipmentItem>> PickRecruitEquipmentAsync(int warbandArchetypeId, int? equipmentListId, int warriorArchetypeId,
        int availableGold, int unitCount, bool alreadyHasFreeDagger, IReadOnlyDictionary<int, (int Quantity, SpecialRule? MaterialRule)> reserveQuantities);

    /// <summary>Sélecteur de mutations d'une recrue ; liste vide si le joueur n'a rien choisi. Le prix affiché compte
    /// <paramref name="unitCount"/> figurines et celles qu'elle a déjà (<paramref name="owned"/>).</summary>
    Task<IReadOnlyList<Mutation>> PickMutationsAsync(int warbandArchetypeId, int availableGold, int unitCount, IReadOnlyList<Mutation> owned);

    /// <summary>Fiche d'une mutation en lecture seule.</summary>
    Task ShowMutationDetailAsync(Mutation mutation);

    /// <summary>Fiche d'un type de guerrier en lecture seule, relue en entier dans le Codex.</summary>
    Task ShowWarriorArchetypeDetailAsync(int warriorArchetypeId);

    /// <summary>Fiche d'un type de guerrier déjà lu.</summary>
    Task ShowWarriorArchetypeDetailAsync(WarriorArchetype archetype);

    /// <summary>Fiche d'un guerrier de la bande : son profil et ce qu'il porte, <paramref name="equipment"/> compris de ce que Réallouer lui a donné.</summary>
    Task ShowWarriorDetailAsync(Warrior warrior, string archetypeName, IReadOnlyList<SpecialRuleChip> specialRules,
        IReadOnlyList<WarriorEquipment> equipment);

    Task ShowSpecialRuleDetailAsync(SpecialRule rule);

    Task ShowSkillDetailAsync(Skill skill);

    Task ShowSpellDetailAsync(Spell spell);

    Task ShowWarbandArchetypeDetailAsync(WarbandArchetype archetype);

    Task ShowHiredSwordDetailAsync(HiredSword hiredSword);

    /// <summary>Saisie d'une valeur ; null si le joueur annule.</summary>
    Task<string?> ShowPromptAsync(string title, string message, string initialValue);

    /// <summary>Fiche d'un objet précis, avec sa valeur trouvée et sa bénédiction.</summary>
    Task ShowEquipmentDetailAsync(EquipmentItem item, SpecialRule? materialRule, int? foundValueOverride, SpecialRule? blessingRule);

    /// <summary>Sélecteur de vente : les lignes choisies, avec leur quantité ; liste vide si le joueur annule.</summary>
    Task<IReadOnlyList<SellableEquipmentCandidate>> PickSaleAsync(IReadOnlyList<SellableEquipmentCandidate> candidates);

    /// <summary>Matériau et bénédiction de chaque arme : les choix validés, ou null pour « Tout normal ».</summary>
    Task<IReadOnlyList<MaterialChoice>?> PickMaterialsAsync(IReadOnlyList<MaterialChoice> choices);

    /// <summary>Liste de choix avec Annuler : l'index choisi, ou -1.</summary>
    Task<int> ShowActionSheetAsync(string title, IReadOnlyList<string> options);

    /// <summary>Fiche d'un objet en lecture seule, avec son matériau.</summary>
    Task ShowEquipmentDetailAsync(EquipmentItem item, SpecialRule? materialRule);

    /// <summary>Sélecteur de l'objet qu'un Héros cherche (une seule tuile, avec ses variantes Gromril et Ithilmar) ; null si le
    /// joueur n'a rien choisi. <paramref name="availableGold"/> est affiché, il ne filtre rien.</summary>
    Task<(EquipmentItem Item, SpecialRule? MaterialRule)?> PickRareEquipmentAsync(int warbandArchetypeId, HashSet<int> allowedEquipmentListItemIds,
        int availableGold);

    /// <summary>Sélecteur d'un personnage spécial que la bande peut engager, sans les exclus ; null si le joueur n'a rien
    /// choisi.</summary>
    Task<DramatisPersona?> PickDramatisPersonaAsync(int? warbandArchetypeId, IReadOnlyCollection<int>? excludedDramatisPersonaIds);

    /// <summary>Fiche d'un personnage spécial en lecture seule, ou de son duo.</summary>
    Task ShowDramatisPersonaDetailAsync(DramatisPersona persona, bool asPair);

    /// <summary>Lot d'équipement d'un Franc-Tireur qu'on engage (Ogre, Tueur de Trolls) : null = ✕. Sans lots, rien n'est
    /// demandé et l'équipement fixe est renvoyé tel quel.</summary>
    Task<HiredSwordLoadoutPick?> ChooseHiredSwordLoadoutAsync(HiredSword hiredSword, IReadOnlyCollection<EquipmentItem> catalogue,
        int? currentChoiceIndex);

    /// <summary>Sélecteur d'un Franc-Tireur (voir IHiredSwordPickerService de l'appli) : tout le catalogue si
    /// <paramref name="warbandArchetypeId"/> est null, sans les types exclus ; null si le joueur n'a rien choisi.</summary>
    Task<HiredSword?> PickHiredSwordAsync(int? warbandArchetypeId, IReadOnlyList<int>? excludedHiredSwordIds);

    /// <summary>Sélecteur de compétences (voir ISkillPickerService de l'appli) ; liste vide si le joueur n'a rien choisi.</summary>
    Task<IReadOnlyList<Skill>> PickSkillAsync(int warbandArchetypeId, int? warriorArchetypeId = null,
        IReadOnlyList<SkillCategory>? allowedCategories = null, IReadOnlyList<int>? extraAllowedSkillIds = null, bool singleSelect = false,
        Warrior? forWarrior = null, bool forWarriorIsSpellcaster = false, IReadOnlyCollection<int>? excludedSkillIds = null);

    /// <summary>Sélecteur de sorts des écoles données ; liste vide si le joueur n'a rien choisi.</summary>
    Task<IReadOnlyList<Spell>> PickSpellsAsync(IReadOnlyList<int> allowedMagicSchoolIds);

    /// <summary>Tirage d'un sort au 1D6 dans les écoles données : le sort tiré, ou null si le joueur a annulé. Un sort déjà
    /// connu n'est accepté que si <paramref name="allowDuplicate"/> (sa difficulté baissera de 1).</summary>
    Task<Spell?> RollSpellAsync(IReadOnlyList<MagicSchool> schools, IReadOnlyCollection<int> knownSpellIds, bool allowDuplicate);
}
