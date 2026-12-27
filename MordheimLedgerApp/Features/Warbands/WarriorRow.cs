using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using MordheimLedgerApp.Core.Models;
using MordheimLedgerApp.Core.Models.Library;
using MordheimLedgerApp.Core.Rules;
using MordheimLedgerApp.Presentation.Components;
using MordheimLedgerApp.Presentation.Warbands;
using MordheimLedgerApp.Services;

namespace MordheimLedgerApp.Features.Warbands;

/// <summary>
/// Ligne du roster (WarbandDetailPage) : pas de sélection. Éditer est le seul bouton directement sur
/// la carte - Équipement/Compétences/Blessures sont toutes en lecture seule ici, gérées depuis
/// WarriorEditDialog (onglets dédiés) plutôt qu'à deux endroits différents.
/// </summary>
public partial class WarriorRow : ObservableObject
{
    public Warrior Warrior { get; }

    /// <summary>The archetype's name (e.g. "Mercenary Captain") shown instead of a plain Hero/Henchman
    /// label — looked up by the ViewModel from the warband's recruitable archetypes, "?" if unknown
    /// (e.g. the archetype was since deleted from the Library).</summary>
    public string RoleName { get; }

    /// <summary>Mirrors Warrior.Equipment - read-only display, managed via WarriorEditDialog.</summary>
    public ObservableCollection<WarriorEquipment> Equipment { get; }

    /// <summary>Mirrors Warrior.Skills - read-only display, managed via WarriorEditDialog.</summary>
    public ObservableCollection<WarriorSkill> Skills { get; }

    /// <summary>Mirrors Warrior.Injuries - fed both by the End of Game Serious Injury roll and by
    /// manual additions via WarriorEditDialog - read-only display here.</summary>
    public ObservableCollection<WarriorInjury> Injuries { get; }

    /// <summary>Two merged sources (see WarriorRosterBuilder.HatredsOf) -
    /// Warrior.Hatreds (End of Game "Rancune" Serious Injury result) and any special-rule-granted Hatred
    /// target (SpecialRule.HatredTargetWarbandArchetypeIds), both wrapped with the "Haine : {0}" prefix.
    /// No manual-add UI either way, read-only display here.</summary>
    public ObservableCollection<WarriorHatredChip> HatredChips { get; }

    /// <summary>Not stored on the Warrior itself - resolved by the ViewModel from the warrior's own
    /// WarriorArchetype.SpecialRules, the band's WarbandArchetype.SpecialRules (band-wide rules apply to
    /// every warrior regardless of type) - see WarriorRosterBuilder. Purely a
    /// reference/read-only display, same as RoleName - editing happens on the archetype, not per-Warrior.</summary>
    public ObservableCollection<SpecialRuleChip> SpecialRules { get; }

    /// <summary>Mirrors Warrior.Spells - read-only display, managed via WarriorEditDialog (conditional
    /// Sorts tab, only shown when the warrior's archetype is a spellcaster).</summary>
    public ObservableCollection<WarriorSpell> Spells { get; }

    /// <summary>Mirrors Warrior.Mutations - read-only display, managed via WarriorEditDialog (conditional
    /// Mutations tab, only shown when the warrior's archetype has WarriorArchetype.CanBuyMutations).</summary>
    public ObservableCollection<WarriorMutation> Mutations { get; }

    /// <summary>Bande entière (WarbandArchetype.MagicSchools), pas propre à ce guerrier - un lanceur de
    /// sorts pioche dans les écoles de SA bande, il n'a pas sa propre affiliation. Vide (et donc
    /// invisible, voir HasMagicSchools) pour tout guerrier dont l'archétype n'est pas IsSpellcaster -
    /// résolu par WarriorRosterBuilder, même idiome que SpecialRules band-wide.</summary>
    public ObservableCollection<MagicSchool> MagicSchools { get; }

    /// <summary>Mirrors Warrior.Animal (an EquipmentItem, Category == Animal) - read-only display,
    /// managed via WarriorEditDialog.</summary>
    public EquipmentItem? Animal => Warrior.Animal;

    /// <summary>What the roster card's "Blessures" ChipListView actually binds to - Injuries grouped by
    /// catalog Injury (two separate "Vieille blessure" results become one "Vieille blessure x2" chip,
    /// see InjuryChipGroup) after filtering out results with no lasting condition worth a chip
    /// (Dépouillé/Rancune/Capturé, see Core.Rules.SeriousInjuryTable.HidesRosterChip) - user feedback
    /// 2026-08-27. Injuries itself stays raw/ungrouped (WarriorEditDialog's own Injuries tab still needs
    /// to add/remove individual instances, not collapsed groups).</summary>
    public List<InjuryChipGroup> InjuryChips => Injuries
        .Where(i => !(int.TryParse(i.Item.RollRange, out var roll) && SeriousInjuryTable.HidesRosterChip(roll)))
        .GroupBy(i => i.Item.Id)
        .Select(g => new InjuryChipGroup { Representative = g.First(), Count = g.Count() })
        .ToList();

    /// <summary>Chemin absolu de la photo de la figurine (Warrior.PhotoPath) pour la miniature de la carte,
    /// null = silhouette (pas de photo, ou fichier disparu). Résolu une fois : WarriorRow est reconstruit à
    /// chaque LoadAsync, comme SickChipText.</summary>
    public string? PhotoSource { get; }
    public bool HasPhoto => PhotoSource is not null;

    // --- Objets à usage unique de la partie en cours (voir Core.Models.GameItemUse), posés par WarbandDetailViewModel ---

    /// <summary>Bonus de la partie, affichés en couleur d'accent dans le profil (StatRowView.GameModifiers).</summary>
    public List<RolledStatModifier> GameModifiers { get; set; } = new();

    /// <summary>Puces « Cette partie » : « Ombre Cramoisie · I +2, M +1, F +1 », « Lotus Noir · Épée ».</summary>
    public List<GameUseChip> GameUseChips { get; set; } = new();
    public bool HasGameUses => GameUseChips.Count > 0;

    /// <summary>« Pour cette partie : M 4 → 5, I 3 → 5 » sous le profil, null sans bonus.</summary>
    public string? GameProfileText { get; set; }
    public bool HasGameProfile => !string.IsNullOrEmpty(GameProfileText);

    /// <summary>« Dépendant · Ombre Cramoisie » (Warrior.AddictedToEquipmentItemId), null sinon.</summary>
    public string? AddictionText { get; set; }
    public bool HasAddiction => AddictionText is not null;

    public bool HasEquipment => Equipment.Count > 0;
    public bool HasSkills => Skills.Count > 0;
    public bool HasInjuries => Injuries.Count > 0;
    public bool HasSpecialRules => SpecialRules.Count > 0;
    public bool HasSpells => Spells.Count > 0;
    public bool HasMutations => Mutations.Count > 0;
    public bool HasAnimal => Animal is not null;
    public bool HasMagicSchools => MagicSchools.Count > 0;

    /// <summary>Drives the read-only treatment of the card in the "Morts" group (hides Edit/Add/Remove
    /// buttons) - Dead is only ever reached via the End of Game wizard, see WarriorStatus.</summary>
    public bool IsDead => Warrior.Status == WarriorStatus.Dead;

    /// <summary>Same read-only treatment as IsDead, but for the distinct "Retraités" group - permanent
    /// like Dead, but the warrior never actually died (currently only reachable by losing a second eye,
    /// see Core.Rules.SeriousInjuryEffectKind.ForcedRetirement). Only ever reached via the End of Game
    /// wizard, same as Dead.</summary>
    public bool IsRetired => Warrior.Status == WarriorStatus.Retired;

    // --- Mentions honorables (morts et départs, voir Core.Rules.HonorableMentionRules) ---

    public bool IsHonorableMention => HonorableMentionRules.IsHonorableMention(Warrior);

    /// <summary>« Died », « Left », « Dismissed », « Lost » (HonorableMentionKind) : la carte et sa pastille prennent la
    /// couleur de la famille par DataTrigger, null pour un guerrier qui combat encore.</summary>
    public string? MentionKind => HonorableMentionRules.Kind(Warrior)?.ToString();

    /// <summary>Texte de la pastille : Mort, Parti, Renvoyé, Perdu.</summary>
    public string? MentionLabel => MentionKind is { } kind ? LocalizationService.Instance[$"HonorableMention{kind}"] : null;

    /// <summary>« Équipement au départ : Épée, Bouclier » - l'équipement réel a quitté la bande avec lui.</summary>
    public string? EquipmentAtDepartureText => string.IsNullOrEmpty(Warrior.EquipmentAtDeparture) ? null
        : string.Format(LocalizationService.Instance["HonorableMentionEquipmentFormat"], Warrior.EquipmentAtDeparture);
    public bool HasEquipmentAtDeparture => EquipmentAtDepartureText is not null;

    /// <summary>Drives the roster card's Edit (Pen) button - both permanent statuses freeze the card
    /// the same way, see IsDead/IsRetired.</summary>
    public bool IsEditable => !IsDead && !IsRetired && !IsWarbandArchived;

    /// <summary>La bande est archivée (1.6) : fiche en lecture seule, aucune carte modifiable.</summary>
    public bool IsWarbandArchived { get; set; }

    /// <summary>Manqué la partie précédente pour cause de maladie (ex. le Puits de la table
    /// d'Exploration, échec du test d'Endurance) - juste un pense-bête visuel, effacé automatiquement
    /// au prochain Fin de Partie (voir WarbandDetailViewModel.EndOfGame), pas un statut permanent comme
    /// IsDead.</summary>
    public bool IsSick => Warrior.Status == WarriorStatus.Sick;

    /// <summary>"Indisponible (2)" - l'indicateur du nombre de parties restantes demandé par
    /// l'utilisateur (2026-08-26), jusqu'ici invisible partout (Warrior.SickGamesRemaining n'était
    /// affiché nulle part). Recalculé à chaque affichage plutôt qu'observable : WarriorRow est
    /// entièrement reconstruit à chaque LoadAsync, pas de notification de changement nécessaire ici.</summary>
    public string SickChipText => string.Format(LocalizationService.Instance["WarriorStatusSickCount"], Warrior.SickGamesRemaining);

    /// <summary>Bouton Retirer des figurines de la carte - un groupe d'Hommes de main encore actif
    /// d'au moins 2 figurines (jamais un Héros ni un Franc-Tireur).</summary>
    public bool CanManageGroup => IsEditable && !Warrior.IsHero && !Warrior.IsHiredSword && Warrior.HeadCount > 1;

    /// <summary>"× 3" next to the name for a Henchman group with more than one living model - empty for
    /// a Hero (always HeadCount 1) or a lone Henchman, see Warrior.HeadCount.</summary>
    public string HeadCountDisplay => !Warrior.IsHero && Warrior.HeadCount > 1 ? $"× {Warrior.HeadCount}" : string.Empty;

    /// <summary>Only set for a Dramatis Persona row (see WarriorRosterBuilder) - the catalog
    /// profile, needed here for CanToggleHostile/PairHireFee below. Null for every other warrior.</summary>
    private DramatisPersona? Persona { get; }

    /// <summary>True only for Ulli &amp; Marquand (FeeKind.Pair) - drives the roster card's "Rendre
    /// hostile" toggle for the "A Fistful of Crowns" bribe rule (2026-09-01, see Warrior.
    /// IsHostileThisBattle). False for every other warrior, including every other Dramatis Persona.</summary>
    public bool CanToggleHostile => Persona?.FeeKind == DramatisPersonaHireFeeKind.Pair;

    /// <summary>The pair's shared hire fee (30), shown next to the toggle so the table can compare it
    /// live against an enemy's bribe offer during "A Fistful of Crowns" - null (hidden) unless
    /// CanToggleHostile.</summary>
    public int? PairHireFee => CanToggleHostile ? Persona!.HireCost : null;

    /// <summary>"Frais : 30 CO" next to the toggle - empty (invisible) unless CanToggleHostile.</summary>
    public string PairHireFeeDisplay => PairHireFee is { } fee ? string.Format(LocalizationService.Instance["WarriorsPairHireFeeFormat"], fee) : string.Empty;

    /// <summary>Mirrors Warrior.IsHostileThisBattle - an ObservableProperty (rather than a plain
    /// passthrough) so WarbandDetailViewModel.ToggleHostile can flip it and have the roster card's toggle
    /// button repaint immediately, without a full LoadAsync rebuild.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HostileToggleLabel))]
    private bool isHostileThisBattle;

    /// <summary>"Rendre hostile" / "Hostile" - the toggle chip's own label, flips with IsHostileThisBattle
    /// so the XAML can bind Text directly instead of a StringFormat-in-DataTrigger dance.</summary>
    public string HostileToggleLabel => LocalizationService.Instance[IsHostileThisBattle ? "WarriorsHostileActiveLabel" : "WarriorsHostileToggleLabel"];

    // --- Ennemis hors de combat (compteur du Héros pendant la partie, voir Core.Rules.EnemiesOutOfActionRules) ---

    /// <summary>Compteur dans l'en-tête de la carte, à la place du crayon. Posé par WarbandDetailViewModel.</summary>
    public bool HasEnemiesCounter { get; set; }
    /// <summary>La ligne elle-même, ou rien : le compteur n'est construit que s'il s'affiche.</summary>
    public IReadOnlyList<WarriorRow> EnemiesCounter => HasEnemiesCounter ? [this] : [];
    public bool ShowsEditButton => IsEditable && !HasEnemiesCounter;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(EnemiesOutOfActionDescription))]
    private int enemiesOutOfAction;

    /// <summary>Noms des boutons pour Narrateur et TalkBack : sans le Héros, ils seraient les mêmes sur chaque carte.</summary>
    public string AddEnemyDescription => $"{LocalizationService.Instance["WarriorsEnemiesOutAdd"]} · {Warrior.Name}";
    public string RemoveEnemyDescription => $"{LocalizationService.Instance["WarriorsEnemiesOutRemove"]} · {Warrior.Name}";

    /// <summary>Lu par Narrateur et TalkBack : la carte ne montre que l'icône et le nombre.</summary>
    public string EnemiesOutOfActionDescription =>
        string.Format(LocalizationService.Instance["WarriorsEnemiesOutCount"], EnemiesOutOfAction);

    public WarriorRow(RosterWarrior resolved)
    {
        var warrior = resolved.Warrior;
        Warrior = warrior;
        RoleName = resolved.RoleName;
        Equipment = new ObservableCollection<WarriorEquipment>(warrior.Equipment);
        Skills = new ObservableCollection<WarriorSkill>(warrior.Skills);
        Injuries = new ObservableCollection<WarriorInjury>(warrior.Injuries);
        HatredChips = new ObservableCollection<WarriorHatredChip>(resolved.HatredChips);
        Spells = new ObservableCollection<WarriorSpell>(warrior.Spells);
        Mutations = new ObservableCollection<WarriorMutation>(warrior.Mutations);
        SpecialRules = new ObservableCollection<SpecialRuleChip>(resolved.SpecialRules);
        MagicSchools = new ObservableCollection<MagicSchool>(resolved.MagicSchools);
        Persona = resolved.Persona;
        isHostileThisBattle = warrior.IsHostileThisBattle;
        enemiesOutOfAction = warrior.EnemiesOutOfAction;
        PhotoSource = WarriorPhotos.Store.GetExistingFullPath(warrior.PhotoPath);
    }
}
