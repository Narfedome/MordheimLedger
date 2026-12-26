using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using MordheimLedgerApp.Core.Models;
using MordheimLedgerApp.Core.Models.Library;
using MordheimLedgerApp.Presentation.EndOfGame;

namespace MordheimLedgerApp.Presentation.Warbands.Recruits;

/// <summary>Une recrue en brouillon : un Héros (<see cref="WarriorNameSlot"/>) ou un groupe d'Hommes de main
/// (<see cref="HenchmanGroupDraft"/>), avec son équipement, ses compétences, ses sorts et les sous-onglets de
/// RecruitSlotTabsView. Le nom est déclaré par chaque sous-classe : personnel pour l'un, de groupe pour l'autre.</summary>
public abstract partial class RecruitSlot : ObservableObject
{
    /// <summary>Ligne du type recruté.</summary>
    public WarriorRecruitRow Row { get; }

    /// <summary>Guerrier déjà en base (bande rouverte pour édition) : l'enregistrement le compare à son état d'ouverture.
    /// Null pour une nouvelle recrue, créée à l'enregistrement.</summary>
    public Warrior? ExistingWarrior { get; }

    /// <summary>État en base à l'ouverture, jamais modifié : référence de l'enregistrement pour savoir quoi ajouter ou
    /// retirer. Vide sans <see cref="ExistingWarrior"/>.</summary>
    public IReadOnlyList<WarriorEquipment> BaselineEquipment { get; } = Array.Empty<WarriorEquipment>();
    public IReadOnlyList<WarriorSkill> BaselineSkills { get; } = Array.Empty<WarriorSkill>();
    public IReadOnlyList<WarriorSpell> BaselineSpells { get; } = Array.Empty<WarriorSpell>();
    public IReadOnlyList<WarriorMutation> BaselineMutations { get; } = Array.Empty<WarriorMutation>();
    public IReadOnlyList<WarriorInjury> BaselineInjuries { get; } = Array.Empty<WarriorInjury>();

    /// <summary>Effectif en base à l'ouverture, 0 pour une nouvelle recrue.</summary>
    public int BaselineHeadCount { get; }

    /// <summary>Un choix par exemplaire. Partagé par tout un groupe d'Hommes de main (livre des règles : « Every model in each
    /// Henchman group must be armed and armoured in the same way »), propre à chaque Héros.</summary>
    public ObservableCollection<EquipmentPick> Equipment { get; } = new();

    /// <summary>Rappel de l'équipement à côté du champ de nom, vide si rien n'est acheté.</summary>
    public string EquipmentSummary => string.Join(", ", Equipment.Select(e => e.Name));

    /// <summary>Faux pour un type qui ne porte jamais d'équipement (Zombie, Rat Ogre…).</summary>
    public bool CanUseEquipment => Row.Archetype.CanUseEquipment;

    /// <summary>Compétences déjà apprises.</summary>
    public ObservableCollection<Skill> Skills { get; } = new();

    /// <summary>Sorts connus : choix libre en Bande existante, sinon sort de départ tiré au 1D6 (livre des règles).</summary>
    public ObservableCollection<Spell> Spells { get; } = new();

    /// <summary>Un lanceur fraîchement recruté n'a qu'un sort (livre des règles) : son bouton de tirage laisse la place à la
    /// puce du sort.</summary>
    public bool HasSpells => Spells.Count > 0;

    public bool IsSpellcaster => Row.Archetype.IsSpellcaster;

    /// <summary>Mutations achetées au recrutement (livre des règles, Possédés et Mutants : « 90 gold crowns to hire (+ the cost
    /// of mutations) »).</summary>
    public ObservableCollection<Mutation> Mutations { get; } = new();

    public bool CanBuyMutations => Row.Archetype.CanBuyMutations;

    /// <summary>Blessures déjà subies, en Bande existante : Héros seulement, un Homme de main n'en garde aucune.</summary>
    public ObservableCollection<Injury> Injuries { get; } = new();

    public bool ShowInjuriesTab => IsExistingWarband && Row.IsHero;

    /// <summary>Mode Bande existante (saisie d'une bande déjà jouée sur papier), tenu à jour par l'assistant de création.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ShowTabsView))]
    [NotifyPropertyChangedFor(nameof(ShowSkillsTab))]
    [NotifyPropertyChangedFor(nameof(ShowInjuriesTab))]
    private bool isExistingWarband;

    /// <summary>Au moins un sous-onglet à montrer.</summary>
    public bool ShowTabsView => CanUseEquipment || IsExistingWarband || ShowSkillsTab || IsSpellcaster || CanBuyMutations;

    /// <summary>Compétences : en Bande existante, ou sur une bande déjà sauvegardée.</summary>
    public bool ShowSkillsTab => IsExistingWarband || Row.IsEditingWarband;

    /// <summary>Modifiable en Bande existante seulement ; sinon l'expérience de départ du type.</summary>
    [ObservableProperty]
    private int experience;

    /// <summary>Profil recopié de la fiche papier (onglet Profil, Bande existante).</summary>
    public RecruitProfile Profile { get; }

    /// <summary>Sous-onglet actif, propre à cette recrue.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsEquipmentSection))]
    [NotifyPropertyChangedFor(nameof(IsSkillsSection))]
    [NotifyPropertyChangedFor(nameof(IsSpellsSection))]
    [NotifyPropertyChangedFor(nameof(IsXpSection))]
    [NotifyPropertyChangedFor(nameof(IsMutationsSection))]
    [NotifyPropertyChangedFor(nameof(IsInjuriesSection))]
    [NotifyPropertyChangedFor(nameof(IsProfileSection))]
    private int selectedSection;

    public bool IsEquipmentSection => SelectedSection == 0;
    public bool IsSkillsSection => SelectedSection == 1;
    public bool IsSpellsSection => SelectedSection == 2;
    public bool IsXpSection => SelectedSection == 3;
    public bool IsMutationsSection => SelectedSection == 4;
    public bool IsInjuriesSection => SelectedSection == 5;
    public bool IsProfileSection => SelectedSection == 6;

    /// <summary>Premier onglet visible, dans l'ordre d'affichage de RecruitSlotTabsView : un type sans équipement n'ouvre pas
    /// sur un onglet masqué.</summary>
    public int DefaultSection => CanUseEquipment ? 0
        : ShowSkillsTab ? 1
        : IsSpellcaster ? 2
        : CanBuyMutations ? 4
        : ShowInjuriesTab ? 5
        : IsExistingWarband ? 3
        : 0;

    [RelayCommand]
    private void ShowEquipmentSection() => SelectedSection = 0;

    [RelayCommand]
    private void ShowSkillsSection() => SelectedSection = 1;

    [RelayCommand]
    private void ShowSpellsSection() => SelectedSection = 2;

    [RelayCommand]
    private void ShowXpSection() => SelectedSection = 3;

    [RelayCommand]
    private void ShowMutationsSection() => SelectedSection = 4;

    [RelayCommand]
    private void ShowInjuriesSection() => SelectedSection = 5;

    [RelayCommand]
    private void ShowProfileSection() => SelectedSection = 6;

    protected RecruitSlot(WarriorRecruitRow row, bool isExistingWarband, Warrior? existingWarrior = null)
    {
        Row = row;
        this.isExistingWarband = isExistingWarband;
        ExistingWarrior = existingWarrior;

        Profile = existingWarrior is null
            ? new RecruitProfile(row.Archetype.MovementDisplay, row.Archetype.WeaponSkill, row.Archetype.BallisticSkill, row.Archetype.Strength,
                row.Archetype.Toughness, row.Archetype.Wounds, row.Archetype.Initiative, row.Archetype.Attacks, row.Archetype.Leadership)
            : new RecruitProfile(existingWarrior.MovementDisplay, existingWarrior.WeaponSkill, existingWarrior.BallisticSkill, existingWarrior.Strength,
                existingWarrior.Toughness, existingWarrior.Wounds, existingWarrior.Initiative, existingWarrior.Attacks, existingWarrior.Leadership);

        if (existingWarrior is null)
        {
            experience = row.Archetype.StartingExperience;
        }
        else
        {
            // Compétences et sorts gardent leur instance : l'enregistrement les compare par identité. ExistingId marque un
            // équipement déjà payé, à laisser tel quel.
            experience = existingWarrior.Experience;
            BaselineEquipment = existingWarrior.Equipment.ToList();
            BaselineSkills = existingWarrior.Skills.ToList();
            BaselineSpells = existingWarrior.Spells.ToList();
            BaselineMutations = existingWarrior.Mutations.ToList();
            BaselineInjuries = existingWarrior.Injuries.ToList();
            BaselineHeadCount = existingWarrior.HeadCount;
            foreach (var we in existingWarrior.Equipment)
                Equipment.Add(new EquipmentPick(we.Item, we.MaterialRule) { ExistingId = we.Id, BlessingRule = we.BlessingRule });
            foreach (var ws in existingWarrior.Skills)
                Skills.Add(ws.Item);
            foreach (var wsp in existingWarrior.Spells)
                Spells.Add(wsp.Item);
            foreach (var wm in existingWarrior.Mutations)
                Mutations.Add(wm.Item);
            foreach (var wi in existingWarrior.Injuries)
                Injuries.Add(wi.Item);
        }

        selectedSection = DefaultSection;
        // Propriétés calculées sur une collection : rien ne les notifie sans ce relais.
        Equipment.CollectionChanged += (_, _) => OnPropertyChanged(nameof(EquipmentSummary));
        Spells.CollectionChanged += (_, _) => OnPropertyChanged(nameof(HasSpells));
    }
}
