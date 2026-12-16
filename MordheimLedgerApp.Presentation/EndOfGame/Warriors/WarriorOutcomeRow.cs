using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using MordheimLedgerApp.Core.Models;
using MordheimLedgerApp.Core.Models.Library;
using MordheimLedgerApp.Core.Rules;
using MordheimLedgerApp.Presentation.Components;
using MordheimLedgerApp.Presentation.EndOfGame.Effects;
using MordheimLedgerApp.Presentation.Text;

namespace MordheimLedgerApp.Presentation.EndOfGame.Warriors;

/// <summary>One row per active Warrior in the End of Game dialog — collects the outcome, the caller
/// (WarbandDetailViewModel) applies it via IWarbandService and builds the History sentence.</summary>
public partial class WarriorOutcomeRow : ObservableObject, IPitFightOutcome
{
    private readonly Dictionary<string, WarriorStatus> _statusByLabel = new();
    private readonly ILocalizer _loc;

    public Warrior Warrior { get; }
    public string Name => Warrior.Name;

    /// <summary>Instantané des ids WarriorEquipment RÉELLEMENT en base pour ce guerrier, capturé UNE FOIS
    /// à la construction (avant toute interaction du joueur) - permet à WarbandDetailViewModel.EndOfGame.
    /// ApplyEquipmentReallocationAsync de savoir, après une session de Réallouer l'équipement qui mute
    /// Warrior.Equipment directement en mémoire, ce qui a été RETIRÉ (id présent ici mais absent de
    /// Warrior.Equipment maintenant) - un id ajouté par Réallouer est toujours négatif (synthétique,
    /// jamais présent ici), donc jamais confondu avec un retrait.</summary>
    public IReadOnlyCollection<int> OriginalEquipmentIds { get; }

    /// <summary>Quantité RÉELLEMENT en base pour chaque id d'OriginalEquipmentIds, capturée au même
    /// instant (2026-09-23, ajouté pour la sélection de quantité de Réallouer) - permet à
    /// ApplyEquipmentReallocationAsync de détecter un déplacement PARTIEL (la ligne reste, avec son id
    /// réel inchangé, mais sa Quantity a été réduite en mémoire) en plus des cas déjà couverts
    /// (disparue/arrivée) - sans ce second instantané, une réduction de quantité ne serait jamais
    /// synchronisée vers la DB et dupliquerait silencieusement l'objet déplacé.</summary>
    public IReadOnlyDictionary<int, int> OriginalEquipmentQuantities { get; }

    /// <summary>The archetype's name (e.g. "Zombie", "Capitaine") shown instead of a plain Héros/Homme
    /// de main label on every step of this wizard - same value as WarriorRow.RoleName, passed in by
    /// the caller (WarbandDetailViewModel.EndOfGame already has it resolved for the roster).</summary>
    public string ArchetypeName { get; }

    /// <summary>Copie de Warrior.GainsExperience (donc, en amont, WarriorArchetype.GainsExperience -
    /// false pour les types comme Zombie, voir sa doc). Exclut ce guerrier de l'étape Expérience
    /// (ShowsInExperienceStep) et donc, en cascade, de la Progression (HasMilestone).</summary>
    public bool GainsExperience { get; }

    /// <summary>Copie de WarriorRow.MagicSchools (bande entière, déjà vide côté appelant pour tout
    /// guerrier dont l'archétype n'est pas IsSpellcaster - voir WarriorRow) - consommée par
    /// EndOfGamePageViewModel.PickAdvanceSpell (tirage 1D6 sur ces écoles, même mécanisme que
    /// WarriorEditDialogViewModel.AddSpell). IsSpellcaster (passé à chaque AdvanceRollEntry créé par ce
    /// row, pour ShowSpellOption) en est directement dérivé.</summary>
    public IReadOnlyList<MagicSchool> MagicSchools { get; }

    public bool IsSpellcaster => MagicSchools.Count > 0;

    /// <summary>Un guerrier mort (étape Blessure) ou qui ne gagne jamais d'XP n'a rien à faire à
    /// l'étape Expérience - retiré de la liste plutôt que juste grisé/désactivé.</summary>
    public bool ShowsInExperienceStep => !IsDeadFromInjuries && GainsExperience;

    /// <summary>Saisie libre du PX gagné cette partie (scénario + survie + bonus outsider - non calculé,
    /// voir la doc de classe d'EndOfGamePageViewModel) - texte plutôt qu'int pour que le champ parte
    /// vide au lieu d'afficher "0" par défaut, même motif que ManualRoll plus bas.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(SummaryText))]
    [NotifyPropertyChangedFor(nameof(ExperienceGained))]
    [NotifyPropertyChangedFor(nameof(MilestoneCount))]
    [NotifyPropertyChangedFor(nameof(HasMilestone))]
    [NotifyPropertyChangedFor(nameof(ExplorationMilestoneCount))]
    [NotifyPropertyChangedFor(nameof(HasExplorationMilestone))]
    private string experienceGainedText = string.Empty;

    partial void OnExperienceGainedTextChanged(string value)
    {
        SyncAdvanceRolls();
        // ExplorationMilestoneCount's starting point (Warrior.Experience + ExperienceGained) shifts too -
        // only reachable in practice if the player backs up to the Experience step after already having
        // assigned Exploration XP, but kept in sync regardless rather than left stale.
        SyncExplorationAdvanceRolls();
        NotifyDecisionsChanged();
    }

    public int ExperienceGained => int.TryParse(ExperienceGainedText, out var xp) ? xp : 0;

    /// <summary>Astuce sous le total d'XP (1.6) : d'où vient le pré-remplissage (« Pré-rempli : survie 1, chef
    /// vainqueur 1, outsider 2. »). Vide si rien n'a été pré-rempli. Voir EndOfGamePageViewModel.ApplyExperiencePrefill.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasExperiencePrefillTip))]
    private string experiencePrefillTip = string.Empty;

    public bool HasExperiencePrefillTip => !string.IsNullOrEmpty(ExperiencePrefillTip);

    /// <summary>Dernier total posé par le pré-remplissage : tant que le champ vaut encore ce texte (le joueur n'y a
    /// pas touché), un changement de résultat le recalcule ; sinon la saisie du joueur est gardée.</summary>
    public string? AppliedExperiencePrefillText { get; set; }

    /// <summary>Points d'Expérience alloués à ce Héros via le steppeur de répartition (Prisonniers,
    /// Possédés, Cimetière - voir ExplorationOutcome.GrantsDistributedHeroExperienceFormula) -
    /// totalement distinct d'ExperienceGained (l'étape Expérience, plus tôt dans le wizard, pour l'XP de
    /// bataille normale) : deux sources d'XP différentes, jamais mélangées pour éviter qu'un retour en
    /// arrière sur l'étape Expérience affiche une valeur modifiée par une étape plus tardive. Remis à 0 à
    /// chaque nouveau résultat d'Exploration déclenché (EndOfGamePageViewModel.ResolveExplorationResult),
    /// pas seulement quand ce guerrier change.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ExplorationBonusExperience))]
    [NotifyPropertyChangedFor(nameof(ExplorationMilestoneCount))]
    [NotifyPropertyChangedFor(nameof(HasExplorationMilestone))]
    private int distributedExplorationExperience;

    partial void OnDistributedExplorationExperienceChanged(int value) => SyncExplorationAdvanceRolls();

    /// <summary>Montant fixe accordé par une branche d'Exploration ciblant TOUJOURS le chef, sans jet ni
    /// choix du joueur (Traînard, branche Possédés - "le chef gagne +1 Expérience", voir
    /// ExplorationOutcome.GrantsLeaderExperience) - renseigné par EndOfGamePageViewModel sur la seule
    /// ligne dont Warrior.IsLeader est vrai quand cette branche se résout (0 pour tout autre guerrier),
    /// même idiome que DistributedExplorationExperience mais sans steppeur puisqu'il n'y a rien à
    /// répartir.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ExplorationBonusExperience))]
    [NotifyPropertyChangedFor(nameof(ExplorationMilestoneCount))]
    [NotifyPropertyChangedFor(nameof(HasExplorationMilestone))]
    private int leaderExplorationExperience;

    partial void OnLeaderExplorationExperienceChanged(int value) => SyncExplorationAdvanceRolls();

    /// <summary>Total de l'XP accordée par l'Exploration pour ce guerrier, toutes sources confondues
    /// (répartition Héros + chef fixe - jamais les deux en même temps en pratique aujourd'hui, mais rien
    /// n'empêche qu'un futur résultat les cumule).</summary>
    public int ExplorationBonusExperience => DistributedExplorationExperience + LeaderExplorationExperience;

    public bool IsHero => Warrior.IsHero;

    /// <summary>Effectif d'AVANT cette bataille, figé à l'ouverture du wizard - Terminer mute Warrior.HeadCount
    /// (morts, promotion) avant d'appliquer le renvoi, qui doit pourtant raisonner sur les mêmes chiffres
    /// que ceux affichés pendant le wizard (voir SurvivingHeadCount/EffectiveDismissCount).</summary>
    public int HeadCount { get; }

    /// <summary>Nombre de figurines hors de combat à la fin de la partie - toujours 0 ou 1 pour un Héros
    /// (HeadCount vaut 1), mais peut monter jusqu'à HeadCount pour un groupe d'Hommes de main : chaque
    /// figurine hors de combat a son propre jet de Blessure Grave (règle confirmée, voir
    /// SyncFigureInjuryRolls) - pas un seul jet pour tout le groupe. Piloté par le stepper +/- de
    /// l'étape "Hors de combat" (IncrementOutOfAction/DecrementOutOfAction) pour un groupe, par la case
    /// à cocher IsOutOfAction pour un Héros.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsOutOfAction))]
    [NotifyPropertyChangedFor(nameof(CanSearchRareItems))]
    [NotifyPropertyChangedFor(nameof(OutOfActionLabel))]
    private int outOfActionCount;

    /// <summary>Wrapper booléen pour la case à cocher d'un Héros (HeadCount toujours 1, donc 0/1
    /// suffit) - un groupe d'Hommes de main utilise directement OutOfActionCount via le stepper, jamais
    /// cette case.</summary>
    public bool IsOutOfAction
    {
        get => OutOfActionCount > 0;
        set => OutOfActionCount = value ? 1 : 0;
    }

    public string OutOfActionLabel => $"{OutOfActionCount}/{HeadCount}";

    /// <summary>Nombre de figurines renvoyées volontairement à l'étape "Renvoyer" (livre des règles,
    /// "Disbanding a Warband" + FAQ officielle - "you are allowed to dismiss any warrior at any time
    /// during the post-battle sequence... transfer the warrior's weapons and gear to your stash and then
    /// dismiss him") - toujours 0 ou 1 pour un Héros, jusqu'à HeadCount pour un groupe d'Hommes de main
    /// (renvoi partiel supporté, même mécanique que le stepper de Recrutement des vétérans). Son
    /// équipement rejoint la réserve à Terminer (voir WarbandDetailViewModel.EndOfGame.
    /// ApplyDismissalsAsync), jamais perdu.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsDismissed))]
    [NotifyPropertyChangedFor(nameof(DismissLabel))]
    [NotifyPropertyChangedFor(nameof(EffectiveDismissCount))]
    [NotifyPropertyChangedFor(nameof(IsFullyDismissed))]
    private int dismissCount;

    /// <summary>Wrapper booléen pour la case à cocher d'un Héros - même idiome qu'IsOutOfAction.</summary>
    public bool IsDismissed
    {
        get => DismissCount > 0;
        set => DismissCount = value ? 1 : 0;
    }

    /// <summary>Affiche l'effectif RESTANT (HeadCount - DismissCount), pas le nombre renvoyé - retour
    /// utilisateur 2026-09-22 : "il faut pour les hommes de main partir de l'effectif max... afficher 3/3
    /// et juste mettre le moins pour renvoyer un membre" - plus intuitif que partir de 0/3 et
    /// incrémenter. Le "-" (IncrementDismissCommand) réduit donc ce nombre affiché, le "+"
    /// (DecrementDismissCommand) l'augmente (annule un renvoi) - DismissCount lui-même reste inchangé
    /// (toujours "combien de figurines renvoyées"), seul l'affichage/les boutons sont inversés.</summary>
    public string DismissLabel => $"{SurvivingHeadCount - EffectiveDismissCount}/{SurvivingHeadCount}";

    /// <summary>True quand TOUTES les figurines restantes sont renvoyées - déclenche WarriorStatus.
    /// Retired à Terminer plutôt qu'une simple réduction de HeadCount (voir ApplyDismissalsAsync).</summary>
    public bool IsFullyDismissed => EffectiveDismissCount > 0 && EffectiveDismissCount >= SurvivingHeadCount;

    /// <summary>Éligible à l'étape Renvoyer - jamais un Franc-Tireur/Dramatis Persona (déjà leur propre
    /// mécanisme Payer/Renvoyer, HiredSwordUpkeepEntry/DramatisPersonaUpkeepEntry), jamais un guerrier
    /// déjà mort ce tour (rien à renvoyer).</summary>
    public bool CanBeDismissed => !IsDead && !Warrior.IsHiredSword && !Warrior.IsDramatisPersona;

    /// <summary>OutOfActionCount change (case cochée/décochée pour un Héros, stepper +/- pour un groupe
    /// d'Hommes de main) : ce guerrier n'a plus d'étape Blessure dans le wizard si la valeur retombe à 0
    /// (voir EndOfGamePageViewModel.Steps), donc plus rien à y montrer. Héros et groupe divergent
    /// ensuite : un Héros efface son unique jet (ManualRoll/InjuryResultText/Blessures multiples/statut
    /// dérivé) ; un groupe resynchronise juste FigureInjuryRolls sur le nouveau compte (peut aussi
    /// grandir, contrairement au cas Héros qui ne vaut jamais plus que 1).</summary>
    partial void OnOutOfActionCountChanged(int value)
    {
        if (Warrior.IsHero)
        {
            if (value > 0) return;

            ManualRoll = string.Empty;
            InjuryResultText = string.Empty;
            MultipleInjuryCountRoll = string.Empty;
            if (MultipleInjuryRolls.Count > 0)
            {
                MultipleInjuryRolls.Clear();
                OnPropertyChanged(nameof(HasMultipleInjuryRolls));
            }
            SelectedStatusLabel = _statusByLabel.First(kv => kv.Value == Warrior.Status).Key;
        }
        else
        {
            SyncFigureInjuryRolls();
        }
    }

    /// <summary>Le score D66 (Héros) ou D6 (Homme de main) - saisi à la main (jet physique) ou rempli
    /// par AutoRoll. Dès que la valeur est un jet complet et valide, InjuryResultText se résout tout
    /// seul (OnManualRollChanged) - pas de bouton "Voir le résultat" à cliquer après une saisie
    /// physique, décision explicite du 2026-08-17.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ShowMultipleInjuriesSection))]
    [NotifyPropertyChangedFor(nameof(ShowHatredSection))]
    [NotifyPropertyChangedFor(nameof(ShowInjuryBranchSubRoll))]
    [NotifyPropertyChangedFor(nameof(InjuryBranchSpecialRules))]
    [NotifyPropertyChangedFor(nameof(HasInjuryBranchSpecialRules))]
    [NotifyPropertyChangedFor(nameof(ShowDeepWoundSubRoll))]
    [NotifyPropertyChangedFor(nameof(ShowCapturedChoice))]
    [NotifyPropertyChangedFor(nameof(ShowSoldToThePits))]
    [NotifyPropertyChangedFor(nameof(SeriousInjuryBonusExperience))]
    [NotifyPropertyChangedFor(nameof(MilestoneCount))]
    [NotifyPropertyChangedFor(nameof(HasMilestone))]
    [NotifyPropertyChangedFor(nameof(ExplorationMilestoneCount))]
    [NotifyPropertyChangedFor(nameof(HasExplorationMilestone))]
    private string manualRoll = string.Empty;

    /// <summary>Message affiché sous le champ ManualRoll si le joueur essaie de passer à l'étape
    /// suivante (EndOfGamePageViewModel.Next) sans jet valide - jamais posé par une simple frappe,
    /// seulement par cette validation ; effacé dès que le jet redevient valide (ci-dessous), pas
    /// seulement au prochain essai de Suivant.</summary>
    [ObservableProperty]
    private string? rollError;

    partial void OnManualRollChanged(string value)
    {
        NotifyConnectedCaptureChanged();
        InjuryResultText = string.Empty;
        if (int.TryParse(value, out var roll))
            ResolveInjuryResult(roll);
        else
            // Jet effacé/invalide (ex. retiré après un résultat de Mort) - repasse Actif plutôt que de
            // laisser le marquage Mort précédent affiché sans jet qui le justifie (bug corrigé
            // 2026-08-25, voir ApplyInjuryRoll).
            SelectedStatusLabel = _statusByLabel.First(kv => kv.Value == WarriorStatus.Active).Key;
        if (!string.IsNullOrWhiteSpace(InjuryResultText)) RollError = null;

        // Si le jet principal ne donne plus "Rancune", le sous-jet/la cible précédemment saisis n'ont
        // plus de sens - effacés plutôt que laissés affichés pour un résultat qui ne les déclenche plus.
        if (Warrior.IsHero && !ShowHatredSection && HatredSubRoll.Length > 0)
            HatredSubRoll = string.Empty;

        // Même principe pour le sous-jet de branche (Blessure au bras/Jambe écrasée, 23/25) - un
        // nouveau jet principal qui ne tombe plus sur l'un de ces deux résultats invalide le sous-jet
        // déjà saisi.
        if (Warrior.IsHero && !ShowInjuryBranchSubRoll && InjuryBranchSubRoll.Length > 0)
            InjuryBranchSubRoll = string.Empty;

        // Même principe pour le sous-jet de Blessure profonde (35) - un nouveau jet principal qui ne
        // tombe plus sur ce résultat invalide le sous-jet déjà saisi.
        if (Warrior.IsHero && !ShowDeepWoundSubRoll && DeepWoundSubRoll.Length > 0)
            DeepWoundSubRoll = string.Empty;

        // Même principe pour le choix de Capturé (61) - un nouveau jet principal qui ne tombe plus sur
        // ce résultat invalide le choix déjà fait.
        if (Warrior.IsHero && !ShowCapturedChoice && IsRansomed)
            IsRansomed = false;

        // Vendu aux Fosses (65) : le sous-jet de relance (défaite) est affiché dès l'entrée dans ce
        // résultat, WonPitFight partant décoché par défaut - même principe d'auto-peuplement que
        // PopulateMultipleInjuryRolls, mais sans jet intermédiaire ("combien de sous-jets") puisqu'il n'y
        // en a toujours qu'un seul ici.
        if (Warrior.IsHero && ShowSoldToThePits && !WonPitFight && SoldToPitsRerollRoll.Count == 0)
            PopulateSoldToPitsRerollRoll();

        // Même principe pour Vendu aux Fosses (65) - un nouveau jet principal qui ne tombe plus sur ce
        // résultat invalide le choix victoire/défaite et le sous-jet de relance déjà saisis.
        if (Warrior.IsHero && !ShowSoldToThePits && WonPitFight)
            WonPitFight = false;
        if (Warrior.IsHero && !ShowSoldToThePits && SoldToPitsRerollRoll.Count > 0)
        {
            SoldToPitsRerollRoll.Clear();
            OnPropertyChanged(nameof(HasSoldToPitsRerollRoll));
        }

        // Survie Miraculeuse contre Toute Attente (66) accorde +1 XP (voir SeriousInjuryBonusExperience/
        // Core.Rules.SeriousInjuryEffectTable.GainExperience) - ce bonus peut à lui seul faire franchir un
        // palier de Progression, donc resynchronise AdvanceRolls/ExplorationAdvanceRolls ici plutôt que
        // d'attendre OnExperienceGainedTextChanged (2026-09-04, retour utilisateur - "si avec ce px on
        // atteint un advance... on a pas de sélection de skill"). Inconditionnel (avant le early-return
        // ci-dessous) : doit tourner même si ce jet n'est plus "Blessures multiples", y compris pour
        // effacer un palier qui ne serait plus atteint si le joueur change son jet après coup.
        SyncAdvanceRolls();
        SyncExplorationAdvanceRolls();

        // Si le jet principal est refait vers un résultat qui n'est plus "Blessures multiples", les
        // sous-jets précédemment saisis n'ont plus de sens - on les efface plutôt que de les laisser
        // affichés pour un résultat qui ne les déclenche plus.
        if (!Warrior.IsHero || ShowMultipleInjuriesSection) return;
        if (MultipleInjuryCountRoll.Length == 0 && MultipleInjuryRolls.Count == 0) return;

        MultipleInjuryCountRoll = string.Empty;
        MultipleInjuryRolls.Clear();
        OnPropertyChanged(nameof(HasMultipleInjuryRolls));
        OnPropertyChanged(nameof(SummaryText));
    }

    /// <summary>Le jet/la classification (mort ou non) vivent dans Core.Rules, sans dépendance à la
    /// localisation - cette résolution de clé -> texte affiché reste ici côté tête MAUI (WarriorOutcomeRow
    /// a déjà accès aux textes via _loc, comme pour SelectedStatusLabel).</summary>
    private void ResolveInjuryResult(int roll)
    {
        // Toujours synchronisé, même si le jet ne correspond à aucune entrée valide de la table
        // (ex. "17") - IsDeath(roll) est alors simplement false, ce qui repasse correctement Actif au
        // lieu de laisser un marquage Mort précédent affiché sans jet qui le justifie.
        ApplyInjuryRoll(roll);

        bool found;
        string key;
        found = Warrior.IsHero ? SeriousInjuryTable.TryGetTextKey(roll, out key) : HenchmanInjuryTable.TryGetTextKey(roll, out key);
        if (!found) return;

        InjuryResultText = _loc[key];
    }

    /// <summary>Texte complet du résultat une fois consulté (via AutoRoll ou ShowInjuryResult) -
    /// c'est ce texte qui alimente la note du guerrier et la phrase d'Historique à la sauvegarde.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(SummaryText))]
    [NotifyPropertyChangedFor(nameof(ResolvedInjuryText))]
    private string injuryResultText = string.Empty;

    /// <summary>Un jet 2D6 par palier d'XP franchi cette partie (voir SyncAdvanceRolls) - un guerrier
    /// qui saute plusieurs cases à bord épais d'un coup doit relancer autant de fois sur la table de
    /// progression (Campagne.md § Expérience). Distincte du jet de Blessure Grave (ManualRoll) : les
    /// deux peuvent coexister le même End of Game.</summary>
    public ObservableCollection<AdvanceRollEntry> AdvanceRolls { get; } = new();

    /// <summary>Même mécanique qu'AdvanceRolls (mêmes AdvanceRollEntry/tables de jet), pour les paliers
    /// franchis uniquement par ExplorationBonusExperience - voir ExplorationMilestoneCount pour pourquoi
    /// c'est une deuxième collection plutôt que la même, synchronisée par SyncExplorationAdvanceRolls.</summary>
    public ObservableCollection<AdvanceRollEntry> ExplorationAdvanceRolls { get; } = new();

    /// <summary>True dès que le jet principal (ManualRoll) donne "Blessures multiples" (16, 21,
    /// Héros uniquement) - pilote l'affichage du bloc "combien de sous-jets" (1D6) dans le XAML, avant
    /// même que ce 1D6 ait été tiré.</summary>
    public bool ShowMultipleInjuriesSection => Warrior.IsHero && int.TryParse(ManualRoll, out var roll) && SeriousInjuryTable.IsMultipleInjuries(roll);

    /// <summary>Le score du 1D6 tiré pour savoir combien de sous-jets faire - saisi à la main ou
    /// rempli par AutoRollMultipleInjuryCount. Dès que la valeur est 1 à 6, MultipleInjuryRolls se
    /// peuple tout seul (OnMultipleInjuryCountRollChanged), même principe que ManualRoll ci-dessus.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(SummaryText))]
    private string multipleInjuryCountRoll = string.Empty;

    /// <summary>Même principe que RollError, pour le champ 1D6 "combien de sous-jets" plutôt que le jet
    /// principal.</summary>
    [ObservableProperty]
    private string? multipleInjuryCountError;

    partial void OnMultipleInjuryCountRollChanged(string value)
    {
        if (int.TryParse(value, out var count) && count is >= 1 and <= 6)
        {
            PopulateMultipleInjuryRolls(count);
            MultipleInjuryCountError = null;
        }
    }

    /// <summary>Un sous-jet D66 par point du 1D6 ci-dessus - peuplée par SetMultipleInjuryCount une
    /// fois ce 1D6 résolu. Vide tant qu'il ne l'est pas, et pour tout guerrier/résultat qui n'est pas
    /// concerné par les Blessures multiples.</summary>
    public ObservableCollection<InjurySubRollEntry> MultipleInjuryRolls { get; } = new();
    public bool HasMultipleInjuryRolls => MultipleInjuryRolls.Count > 0;

    /// <summary>True dès que le jet principal (ManualRoll) donne "Rancune" (56, Héros uniquement) -
    /// pilote l'affichage du bloc "qui hait-il" dans le XAML : le sous-jet 1D6 d'abord (portée), puis un
    /// champ adapté à cette portée. L'appli ne suit pas les bandes/guerriers adverses comme données
    /// structurées (retour utilisateur explicite : rien à choisir dans un picker de toute façon) - seule
    /// la portée "toutes les bandes de ce type" (6) référence un vrai WarbandArchetype du catalogue ;
    /// les 3 autres portées sont un simple nom tapé au clavier (voir HatredTargetFreeTextInput).</summary>
    public bool ShowHatredSection => Warrior.IsHero && int.TryParse(ManualRoll, out var roll) && SeriousInjuryTable.IsBitterEnmity(roll);

    /// <summary>Le score du 1D6 tiré pour savoir quelle est la portée de la Haine (voir Core.Rules.
    /// HatredTargetTable) - saisi à la main ou rempli par AutoRollHatred, même convention que les autres
    /// jets de cette étape.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(SummaryText))]
    [NotifyPropertyChangedFor(nameof(HatredScope))]
    [NotifyPropertyChangedFor(nameof(ShowHatredFreeTextEntry))]
    [NotifyPropertyChangedFor(nameof(ShowHatredArchetypePicker))]
    [NotifyPropertyChangedFor(nameof(HatredFreeTextPlaceholder))]
    private string hatredSubRoll = string.Empty;

    /// <summary>Résolu depuis HatredSubRoll (voir Core.Rules.HatredTargetTable) - null tant que le
    /// sous-jet n'est pas encore saisi/valide. Nommé "Scope" plutôt que "Kind" pour ne pas entrer en
    /// collision avec le nom du type énuméré Core.Rules.HatredTargetKind lui-même (même précédent que
    /// Warrior Warrior dans ce fichier, mais un enum ne peut pas être référencé par membre statique
    /// (HatredTargetKind.SpecificWarrior) une fois son propre nom masqué par une propriété - contrairement
    /// à une classe, l'accès qualifié via l'espace de noms n'aide pas ici).</summary>
    public HatredTargetKind? HatredScope =>
        int.TryParse(HatredSubRoll, out var roll) && HatredTargetTable.TryGetOutcome(roll, out var kind) ? kind : null;

    /// <summary>Portées "individu" (1-4) et "cette bande" (5) : un simple champ texte, pas de picker -
    /// l'app ne suit pas les guerriers/bandes adverses. Placeholder différent selon la portée (voir
    /// HatredFreeTextPlaceholder), même mécanisme de saisie sinon.</summary>
    public bool ShowHatredFreeTextEntry => HatredScope is HatredTargetKind.SpecificWarrior or HatredTargetKind.SpecificWarband;

    public string HatredFreeTextPlaceholder => HatredScope == HatredTargetKind.SpecificWarband
        ? _loc["EndOfGameHatredBandNamePh"]
        : _loc["EndOfGameHatredIndividualNamePh"];

    /// <summary>Saisie libre du nom (individu/chef en portée 1-4, bande en portée 5) - se résout tout
    /// seul à la frappe (OnHatredTargetFreeTextInputChanged), même convention que le reste de ce wizard.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(SummaryText))]
    [NotifyPropertyChangedFor(nameof(HasHatredTarget))]
    private string hatredTargetFreeTextInput = string.Empty;

    partial void OnHatredTargetFreeTextInputChanged(string value)
    {
        HatredTargetDisplayName = value;
        HatredTargetFreeText = string.IsNullOrWhiteSpace(value) ? null : value;
        if (!string.IsNullOrWhiteSpace(value)) HatredRollError = null;
    }

    /// <summary>Portée "toutes les bandes de ce type" (6) : seule portée référençant un vrai catalogue
    /// (WarbandArchetype), donc le seul cas gardant un picker structuré (PickHatredWarbandArchetype).</summary>
    public bool ShowHatredArchetypePicker => HatredScope == HatredTargetKind.WarbandArchetype;

    partial void OnHatredSubRollChanged(string value)
    {
        // Un nouveau sous-jet invalide la cible précédemment résolue - même principe que
        // OnManualRollChanged pour les sous-jets Blessures multiples.
        HatredTargetWarbandArchetype = null;
        HatredTargetWarbandArchetypeId = null;
        HatredTargetFreeText = null;
        HatredTargetFreeTextInput = string.Empty;
        HatredTargetDisplayName = string.Empty;
        HatredRollError = null;
    }

    public int? HatredTargetWarbandArchetypeId { get; private set; }
    public string? HatredTargetFreeText { get; private set; }

    /// <summary>Nom résolu de la cible finale - vide tant qu'elle n'est pas résolue (à la frappe pour
    /// une portée en texte libre, via PickHatredWarbandArchetypeCommand pour la portée 6). Pas de préfixe
    /// "Haine :" ici (voir WarriorHatred.Name) - purement informatif pour ce wizard, le préfixe
    /// s'applique à l'affichage en chip une fois la partie enregistrée (WarbandDetailViewModel.
    /// BuildSpecialRuleChips's cousin, voir EndOfGamePageViewModel.Apply.ApplyWarriorOutcomesAsync).</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(SummaryText))]
    [NotifyPropertyChangedFor(nameof(HasHatredTarget))]
    private string hatredTargetDisplayName = string.Empty;

    public bool HasHatredTarget => HatredTargetDisplayName.Length > 0;

    /// <summary>Même principe que RollError/MultipleInjuryCountError, pour le sous-jet de Rancune -
    /// "jet requis" tant que HatredScope est null, "cible requise" si la portée 6 attend encore
    /// PickHatredWarbandArchetype (voir ValidateInjuryStep).</summary>
    [ObservableProperty]
    private string? hatredRollError;

    /// <summary>L'archétype de bande résolu (portée 6 uniquement) - conservé en plus de
    /// HatredTargetWarbandArchetypeId/HatredTargetDisplayName pour que la chip de confirmation
    /// (ChipView) puisse s'y lier directement, tap-to-detail et retrait compris, même langage que le
    /// reste de l'app plutôt qu'un label brut ("comme toujours une chip", retour utilisateur explicite).</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(SummaryText))]
    [NotifyPropertyChangedFor(nameof(HasHatredTarget))]
    private WarbandArchetype? hatredTargetWarbandArchetype;

    /// <summary>Appelée par EndOfGamePageViewModel.Injury.PickHatredWarbandArchetype une fois le dialog
    /// résolu (portée 6 uniquement - les autres se résolvent à la frappe, voir
    /// OnHatredTargetFreeTextInputChanged).</summary>
    public void SetHatredTarget(WarbandArchetype archetype)
    {
        HatredTargetWarbandArchetype = archetype;
        HatredTargetWarbandArchetypeId = archetype.Id;
        HatredTargetFreeText = null;
        HatredTargetDisplayName = archetype.Name;
        HatredRollError = null;
    }

    /// <summary>Croix de la chip (portée 6) - remet la portée à "non résolue" sans effacer le sous-jet,
    /// pour que le joueur puisse re-choisir un autre type de bande sans tout refaire.</summary>
    public void ClearHatredTargetWarbandArchetype()
    {
        HatredTargetWarbandArchetype = null;
        HatredTargetWarbandArchetypeId = null;
        HatredTargetDisplayName = string.Empty;
    }

    /// <summary>True dès que le jet principal (ManualRoll) donne "Blessure au bras" (23), "Jambe
    /// écrasée" (25) ou "Folie" (24, Héros uniquement) - les trois résultats dont la résolution finale
    /// dépend d'un sous-jet 1D6 (voir Core.Rules.SeriousInjuryEffectTable.RequiresBranchSubRoll). Le
    /// texte des deux branches est déjà visible dans InjuryResultText (résolu dès le jet principal) -
    /// ce sous-jet sert uniquement à déterminer laquelle s'applique réellement (un effet mécanisé pour
    /// 23/25, un rappel de règle - SpecialRule attachée à l'Injury - pour 24, voir
    /// Injury.SpecialRules).</summary>
    public bool ShowInjuryBranchSubRoll => Warrior.IsHero && int.TryParse(ManualRoll, out var roll) && SeriousInjuryEffectTable.RequiresBranchSubRoll(roll);

    /// <summary>Le score du 1D6 tiré pour cette branche - saisi à la main ou rempli par
    /// AutoRollInjuryBranch, même convention que ManualRoll/HatredSubRoll.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(SummaryText))]
    [NotifyPropertyChangedFor(nameof(InjuryBranchResultText))]
    [NotifyPropertyChangedFor(nameof(ResolvedInjuryText))]
    [NotifyPropertyChangedFor(nameof(InjuryBranchSpecialRules))]
    [NotifyPropertyChangedFor(nameof(HasInjuryBranchSpecialRules))]
    private string injuryBranchSubRoll = string.Empty;

    partial void OnInjuryBranchSubRollChanged(string value)
    {
        if (HasValidInjuryBranchSubRoll) InjuryBranchRollError = null;
        NotifyDecisionsChanged();
    }

    /// <summary>Texte propre à la branche réellement résolue (voir Core.Rules.SeriousInjuryTable.
    /// TryGetBranchTextKey) - "Blessure au bras : amputé"/"... : légère" plutôt que le texte du livre qui
    /// décrit les deux branches à la fois (déjà affiché au-dessus via InjuryResultText, comme contexte
    /// avant le sous-jet). Vide tant que le sous-jet n'est pas encore saisi/valide.</summary>
    public string InjuryBranchResultText =>
        int.TryParse(ManualRoll, out var roll) && int.TryParse(InjuryBranchSubRoll, out var subRoll) &&
        SeriousInjuryTable.TryGetBranchTextKey(roll, subRoll, out var key) ? _loc[key] : string.Empty;

    /// <summary>Le texte à utiliser partout où "le résultat de Blessure de ce guerrier" est affiché/
    /// enregistré (Récapitulatif, chip catalogue de repli, phrase d'Historique) - la branche résolue
    /// (23/25) une fois connue, sinon le texte général déjà résolu par le jet principal.</summary>
    public string ResolvedInjuryText => InjuryBranchResultText.Length > 0 ? InjuryBranchResultText : InjuryResultText;

    /// <summary>Règle(s) spéciale(s) que la branche résolue accorde de façon permanente (Folie 24 ->
    /// Stupidité/Frénésie, voir Injury.SpecialRules) - prévisualisée en direct dans le wizard via
    /// InjuryCatalogLookup, la même résolution par jet que WarbandDetailViewModel.EndOfGame.
    /// GetOrCreateInjuryAsync fera à l'enregistrement. Vide pour 23/25 (aucune SpecialRule attachée à
    /// ces branches) et tant que le sous-jet n'est pas encore saisi/valide.</summary>
    public IReadOnlyList<SpecialRule> InjuryBranchSpecialRules
    {
        get
        {
            if (!int.TryParse(ManualRoll, out var roll) || !int.TryParse(InjuryBranchSubRoll, out var subRoll))
                return Array.Empty<SpecialRule>();

            var category = Warrior.IsHero ? InjuryCategory.Hero : InjuryCategory.Henchman;
            return (IReadOnlyList<SpecialRule>?)InjuryCatalogLookup.Find(_injuryCatalog, category, roll, subRoll)?.SpecialRules ?? Array.Empty<SpecialRule>();
        }
    }

    public bool HasInjuryBranchSpecialRules => InjuryBranchSpecialRules.Count > 0;

    /// <summary>Nom court du résultat (catalogue Injury, ex. "Vendu aux Fosses") - même résolution par jet
    /// que l'enregistrement, pour l'étape Bilan des blessures ; repli sur le texte complet hors catalogue.</summary>
    public string InjuryShortName => int.TryParse(ManualRoll, out var roll)
        && InjuryCatalogLookup.Find(_injuryCatalog, Warrior.IsHero ? InjuryCategory.Hero : InjuryCategory.Henchman, roll,
            ShowInjuryBranchSubRoll && int.TryParse(InjuryBranchSubRoll, out var subRoll) ? subRoll : null) is { } injury
        ? injury.Name : ResolvedInjuryText;

    /// <summary>Résolu depuis ManualRoll+InjuryBranchSubRoll (voir Core.Rules.SeriousInjuryEffectTable.
    /// TryGetBranchSubRollOutcome) - null tant que le sous-jet n'est pas encore saisi/valide, ainsi que
    /// pour la branche grave (1) qui reste hors Palier 1 (aucun effet mécanisé, cf. la doc de la
    /// table). Consommé par EndOfGamePageViewModel.Apply.ApplyWarriorOutcomesAsync pour appliquer
    /// l'effet réel.</summary>
    public SeriousInjuryOutcome? InjuryBranchOutcome =>
        int.TryParse(ManualRoll, out var roll) && int.TryParse(InjuryBranchSubRoll, out var subRoll) &&
        SeriousInjuryEffectTable.TryGetBranchSubRollOutcome(roll, subRoll, out var outcome) ? outcome : null;

    /// <summary>True dès que le sous-jet est un 1D6 valide (1-6), y compris la branche 1 (grave) qui ne
    /// produit pas d'InjuryBranchOutcome (Palier 2, aucun effet mécanisé) - contrairement à
    /// InjuryBranchOutcome, sert uniquement à valider que le joueur a bien saisi un jet avant de
    /// continuer (ValidateInjuryStep).</summary>
    public bool HasValidInjuryBranchSubRoll => int.TryParse(InjuryBranchSubRoll, out var subRoll) && subRoll is >= 1 and <= 6;

    /// <summary>Même principe que RollError/HatredRollError, pour le sous-jet de branche.</summary>
    [ObservableProperty]
    private string? injuryBranchRollError;

    /// <summary>True dès que le jet principal (ManualRoll) donne "Blessure profonde" (35, Héros
    /// uniquement) - seul résultat Palier 1 dont l'effet (nombre de parties manquées) dépend d'un
    /// sous-jet 1D3 plutôt que d'être fixe. Auparavant tiré silencieusement par l'appli
    /// (SeriousInjuryEffectTable.RollD3()) sans que le joueur ne le voie ni ne le saisisse - retour
    /// utilisateur (2026-08-26) : "il nous faut le tirage du nombre de partie manquée (avec un
    /// indicateur du nombre d'indisponibilité)". Même idiome de saisie manuelle + bouton dé optionnel
    /// que ShowInjuryBranchSubRoll.</summary>
    public bool ShowDeepWoundSubRoll => Warrior.IsHero && int.TryParse(ManualRoll, out var roll) && roll == 35;

    /// <summary>Le score du 1D3 tiré (1 à 3) - saisi à la main ou rempli par AutoRollDeepWound, même
    /// convention que InjuryBranchSubRoll.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(SummaryText))]
    [NotifyPropertyChangedFor(nameof(DeepWoundConfirmationText))]
    private string deepWoundSubRoll = string.Empty;

    partial void OnDeepWoundSubRollChanged(string value)
    {
        if (HasValidDeepWoundSubRoll) DeepWoundRollError = null;
        NotifyDecisionsChanged();
    }

    /// <summary>True dès que le sous-jet est un 1D3 valide (1-3) - sert à la fois à valider avant de
    /// continuer (ValidateInjuryStep) et à résoudre le nombre réel de parties manquées appliqué à la
    /// sauvegarde (voir EndOfGamePageViewModel.Apply.ApplyWarriorOutcomesAsync).</summary>
    public bool HasValidDeepWoundSubRoll => int.TryParse(DeepWoundSubRoll, out var subRoll) && subRoll is >= 1 and <= 3;

    /// <summary>Confirmation affichée sous le sous-jet une fois valide, ex. "2 parties manquées" -
    /// l'indicateur demandé par l'utilisateur, distinct du texte de référence statique
    /// (InjuryResultText, qui ne mentionne que "1D3" en toutes lettres).</summary>
    public string DeepWoundConfirmationText =>
        HasValidDeepWoundSubRoll && int.TryParse(DeepWoundSubRoll, out var subRoll)
            ? string.Format(_loc["EndOfGameDeepWoundResultFormat"], subRoll)
            : string.Empty;

    /// <summary>Même principe que RollError/InjuryBranchRollError, pour le sous-jet de Blessure
    /// profonde.</summary>
    [ObservableProperty]
    private string? deepWoundRollError;

    /// <summary>True dès que le jet principal (ManualRoll) donne "Capturé" (61, Héros uniquement).
    /// Portée revue à la baisse (2026-08-27) : le livre décrit 5 issues nommées, mais toutes racontent
    /// une décision du CAPTEUR (une bande adverse) - l'appli ne modélise pas encore l'autre bande comme
    /// donnée structurée (voir la note mémoire sur un futur système en réseau/lobby). En attendant,
    /// seule la distinction qui affecte réellement CE guerrier compte : racheté contre rançon (revient,
    /// coût déduit de notre trésorerie) ou perdu (considéré mort, comme toute autre issue du livre -
    /// échangé/vendu/tué/sacrifié se valent toutes de notre point de vue, aucune ne nous revient).</summary>
    public bool ShowCapturedChoice => Warrior.IsHero && int.TryParse(ManualRoll, out var roll) && roll == 61;

    /// <summary>Partie connectée (v2, lot 4b) : le capteur est un vrai joueur, la rançon se négocie avec lui (null hors partie
    /// connectée). Revenu à la table, la saisie habituelle ci-dessous reprend.</summary>
    public ConnectedCaptureState? ConnectedCapture { get; set; }

    public bool ShowConnectedCapture => ShowCapturedChoice && ConnectedCapture is { IsManual: false };
    public bool ShowManualCapturedChoice => ShowCapturedChoice && ConnectedCapture is not { IsManual: false };

    internal void NotifyConnectedCaptureChanged()
    {
        OnPropertyChanged(nameof(ShowConnectedCapture));
        OnPropertyChanged(nameof(ShowManualCapturedChoice));
    }


    /// <summary>Coché si le joueur choisit de payer une rançon pour récupérer ce guerrier - décoché
    /// (par défaut) signifie "perdu" (voir Core.Rules... non, pas de table Core ici, la logique est
    /// trop simple pour le justifier : voir EndOfGamePageViewModel.Apply.ApplyWarriorOutcomesAsync).</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(SummaryText))]
    private bool isRansomed;

    partial void OnIsRansomedChanged(bool value)
    {
        if (!value) RansomAmount = string.Empty;
    }

    /// <summary>Montant de la rançon en CO, saisi par le joueur (négocié entre les deux joueurs à la
    /// table, aucune formule dans le livre) - déduit de Warband.Treasury à l'enregistrement.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(SummaryText))]
    private string ransomAmount = string.Empty;

    public bool HasValidRansomAmount => int.TryParse(RansomAmount, out var amount) && amount >= 0;

    partial void OnRansomAmountChanged(string value)
    {
        if (HasValidRansomAmount) CapturedChoiceError = null;
    }

    /// <summary>Même principe que RollError/InjuryBranchRollError, pour le montant de la rançon.</summary>
    [ObservableProperty]
    private string? capturedChoiceError;

    /// <summary>True dès que le jet principal (ManualRoll) donne "Vendu aux Fosses" (65, Héros
    /// uniquement) - combat de gladiateur contre un Gladiateur ("Pit Fighter", catalogue Franc-Tireur/
    /// HiredSword - voir Models.Library.HiredSword). Ce Gladiateur est un adversaire éphémère affiché
    /// pour comparaison de profil, jamais recruté dans notre bande (voir
    /// HiredSwordEditDialogViewModel/HiredSwordViewModel - aucun flux d'engagement réel dans cette
    /// passe). Comme pour Capturé, aucun moteur de combat : le joueur résout l'affrontement lui-même
    /// (à la table ou en tête) et coche simplement victoire/défaite ci-dessous.</summary>
    public bool ShowSoldToThePits => Warrior.IsHero && int.TryParse(ManualRoll, out var roll) && roll == 65;

    /// <summary>Profil du Gladiateur ("Pit Fighter", catalogue Franc-Tireur/HiredSword) résolu une seule
    /// fois à l'ouverture du wizard (voir WarbandDetailViewModel.EndOfGame.EndOfGame) et transmis à
    /// chaque ligne - null si cette entrée du catalogue n'a jamais été seedée (ne devrait pas arriver en
    /// pratique). Affiché en StatRowView à côté du profil de ce guerrier pour la comparaison de la
    /// fiche officielle.</summary>
    public HiredSword? PitFighterProfile { get; }

    /// <summary>Équipement de départ du Gladiateur, déjà résolu en vrais EquipmentItem (voir
    /// HiredSword.StartingEquipmentIds) - même résolution une seule fois à l'ouverture du wizard que
    /// PitFighterProfile.</summary>
    public IReadOnlyList<EquipmentItem> PitFighterEquipment { get; }

    /// <summary>Pilote l'affichage de la section Équipement de la "fiche perso" comparative de Vendu aux
    /// Fosses - même idiome que WarriorRow.HasEquipment côté roster.</summary>
    public bool HasEquipment => Warrior.Equipment.Count > 0;

    /// <summary>Idem pour Compétences - même idiome que WarriorRow.HasSkills.</summary>
    public bool HasSkills => Warrior.Skills.Count > 0;

    /// <summary>Idem côté carte du Gladiateur, pour son équipement de départ fixe (PitFighterEquipment).</summary>
    public bool HasPitFighterEquipment => PitFighterEquipment.Count > 0;

    /// <summary>Règles spéciales de CE guerrier (WarriorArchetype + bande + objet équipé, déjà fusionnées
    /// - voir WarriorRow.SpecialRules côté roster). Transmis tel quel par l'appelant (WarbandDetailViewModel.
    /// EndOfGame, activeWarriorRows.Select(...)) plutôt que recalculé ici : ce row n'a pas accès au
    /// catalogue Bibliothèque nécessaire à la fusion. 2026-09-04, retour utilisateur ("il faut rajouter
    /// dans les 2 cas les règles spéciales du combat") pour Vendu aux Fosses/Duel - jusque-là discarded au
    /// passage de WarriorRow à WarriorOutcomeRow. Pas de HasSpecialRules : bindé directement en
    /// ItemsSource de ChipListView, qui gère seule sa visibilité (ShowSection/HasItems internes) -
    /// contrairement à HasEquipment/HasSkills ci-dessus, nécessaires pour le FlexLayout manuel
    /// (icône par catégorie d'item, pas une seule icône fixe - voir CLAUDE.md § Icônes).</summary>
    public IReadOnlyList<SpecialRuleChip> SpecialRules { get; }

    /// <summary>Coché si le joueur gagne le combat de gladiateur (+50 CO, +2 PX, garde son équipement) -
    /// décoché (par défaut) signifie défaite (un sous-jet supplémentaire, voir SoldToPitsRerollRoll).</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(SummaryText))]
    private bool wonPitFight;

    partial void OnWonPitFightChanged(bool value)
    {
        if (value && SoldToPitsRerollRoll.Count > 0)
        {
            SoldToPitsRerollRoll.Clear();
            OnPropertyChanged(nameof(HasSoldToPitsRerollRoll));
        }
        else if (!value && ShowSoldToThePits && SoldToPitsRerollRoll.Count == 0)
        {
            PopulateSoldToPitsRerollRoll();
        }
    }

    /// <summary>Défaite du combat : un unique sous-jet D66 (relance sur la même table de Blessures
    /// Graves) - réutilise InjurySubRollEntry tel quel (même patron que MultipleInjuryRolls) plutôt qu'un
    /// nouveau type, il résout déjà un jet complet avec son propre IsDeath. Le livre dit de ne garder que
    /// 11-35 ("reroll keeping only 11-35") - une consigne purement indicative (Label d'aide dans le XAML),
    /// jamais validée : aucun jet n'est bloqué ailleurs dans l'appli, celui-ci ne fait pas exception.
    /// Collection à un seul élément (plutôt qu'un champ nu) pour réutiliser le même DataTemplate/les mêmes
    /// commandes AutoRoll que MultipleInjuryRolls/FigureInjuryRolls dans le XAML.</summary>
    public ObservableCollection<InjurySubRollEntry> SoldToPitsRerollRoll { get; } = new();
    public bool HasSoldToPitsRerollRoll => SoldToPitsRerollRoll.Count > 0;

    private void PopulateSoldToPitsRerollRoll()
    {
        var entry = new InjurySubRollEntry(_loc, 1, 1, isHero: true, labelKey: InjurySubRollEntry.PitFightRerollLabelKey, injuryCatalog: _injuryCatalog);
        entry.PropertyChanged += (_, _) =>
        {
            OnPropertyChanged(nameof(SummaryText));
            NotifyDeathStateChanged();
        };
        SoldToPitsRerollRoll.Add(entry);
        OnPropertyChanged(nameof(HasSoldToPitsRerollRoll));
    }

    /// <summary>Un jet D6 par figurine hors de combat dans un groupe d'Hommes de main (OutOfActionCount)
    /// - sans objet pour un Héros, qui utilise ManualRoll/InjuryResultText ci-dessus à la place (une
    /// seule figurine, un seul jet). Peuplée/resynchronisée par SyncFigureInjuryRolls à chaque
    /// changement d'OutOfActionCount.</summary>
    public ObservableCollection<InjurySubRollEntry> FigureInjuryRolls { get; } = new();

    /// <summary>Relances proposées sur le jet de Blessure grave (Increvable) - construites une fois à l'entrée de
    /// l'étape par EndOfGamePageViewModel.Effects.cs.</summary>
    public ObservableCollection<EffectActionRow> InjuryEffectActions { get; } = new();
    public bool HasInjuryEffectActions => InjuryEffectActions.Count > 0;
    public bool HasPreparedInjuryEffects { get; set; }
    public void NotifyInjuryEffectsChanged() => OnPropertyChanged(nameof(HasInjuryEffectActions));

    /// <summary>Plus de saisie manuelle : uniquement modifié par ApplyInjuryRoll, qui synchronise dans
    /// les deux sens (Mort pour un résultat de mort sans équivoque, Actif sinon - y compris quand le
    /// jet est effacé/changé après coup, voir sa doc), ou remis à l'état d'origine par
    /// OnIsOutOfActionChanged.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(SummaryText))]
    [NotifyPropertyChangedFor(nameof(IsDead))]
    [NotifyPropertyChangedFor(nameof(IsDeadFromInjuries))]
    [NotifyPropertyChangedFor(nameof(IsDeadBeforeDuel))]
    [NotifyPropertyChangedFor(nameof(ShowsInExperienceStep))]
    private string selectedStatusLabel = string.Empty;

    public WarriorStatus Status => _statusByLabel.GetValueOrDefault(SelectedStatusLabel, Warrior.Status);

    /// <summary>Mort à l'issue de CETTE bataille, tel que Terminer l'appliquera - pas seulement la Mort du
    /// jet principal (Status) : aussi un sous-jet "Blessures multiples" mortel, Capturé non racheté, un
    /// combat de gladiateur perdu dont la relance est mortelle (InjurySubRollEntry.EndsInDeath), et pour un
    /// groupe d'Hommes de main, toutes ses figurines mortes sur leur D6. Bug corrigé le 2026-09-28 (retour
    /// utilisateur) : ces morts-là n'étaient constatées qu'à Terminer, le guerrier restait donc éligible à
    /// l'XP, au renvoi, au recrutement... pendant tout le wizard.
    ///
    /// Depuis le 2026-11-04 (retour utilisateur - roster d'après-bataille unique, voir
    /// EndOfGamePageViewModel.Roster.cs) : aussi les deux morts décidées APRÈS l'étape Blessure, Héros
    /// dévoré dans la Fosse (IsKilledByExploration) et chef de bande vaincu en duel par Ulli &amp; Marquand
    /// (IsKilledInDuel) - jusque-là constatées seulement à Terminer, le guerrier restait renvoyable,
    /// rééquipable, vendable... Une étape PLACÉE AVANT la cause de la mort lit IsDeadFromInjuries (ou
    /// IsDeadBeforeDuel) plutôt que IsDead : sa présence dans Steps ne doit pas changer après coup (StepIndex
    /// est un simple entier, une étape antérieure qui disparaît décalerait l'étape courante).</summary>
    public bool IsDead => IsDeadFromInjuries || IsKilledByExploration || IsKilledInDuel;

    /// <summary>Mort décidée à l'étape Blessure seule (jet principal, sous-jets, Capturé, Fosses aux
    /// gladiateurs, figurines d'un groupe) - voir IsDead pour la mort tous motifs confondus.</summary>
    public bool IsDeadFromInjuries => Status == WarriorStatus.Dead
        || (Warrior.IsHero && (MainRollEndsInDeath || MultipleInjuryRolls.Any(s => s.EndsInDeath)))
        || (!Warrior.IsHero && WarriorOutcomeRules.IsGroupWipedOut(HeadCount, FigureDeathCount));

    /// <summary>Mort avant l'étape Une Poignée d'Or/Duel : Blessures puis Exploration.</summary>
    public bool IsDeadBeforeDuel => IsDeadFromInjuries || IsKilledByExploration;

    /// <summary>Héros envoyé dans la Fosse et dévoré (Exploration, voir EndOfGamePageViewModel.
    /// PitDevouredHero) - posé/retiré en direct par EndOfGamePageViewModel.SyncPostInjuryDeaths.</summary>
    [ObservableProperty]
    private bool isKilledByExploration;

    /// <summary>Chef de bande vaincu en duel par Ulli &amp; Marquand (EndOfGamePageViewModel.WantsDuel sans
    /// WonDuel) - posé/retiré en direct par EndOfGamePageViewModel.SyncPostInjuryDeaths.</summary>
    [ObservableProperty]
    private bool isKilledInDuel;

    partial void OnIsKilledByExplorationChanged(bool value) => NotifyDeathStateChanged();

    /// <summary>Héros qui a raté le test d'Endurance du Puits (Exploration) : Malade à Terminer
    /// (ApplySicknessLifecycleAsync) - posé/retiré par EndOfGamePageViewModel.SyncPostInjuryDeaths, pour le récap.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(SummaryText))]
    private bool isSickenedByExploration;

    /// <summary>Héros pouvant chercher un objet rare : ni Hors de combat cette bataille (livre), ni dévoré
    /// dans la Fosse à l'Exploration, qui précède les Objets rares.</summary>
    public bool CanSearchRareItems => !IsOutOfAction && !IsKilledByExploration;

    partial void OnIsKilledInDuelChanged(bool value) => NotifyDeathStateChanged();

    /// <summary>Capturé non racheté ou défaite aux Fosses avec relance mortelle, sur le jet principal - même
    /// conditions que ApplyWarriorOutcomesAsync. La Mort pure du jet principal passe, elle, par Status.</summary>
    private bool MainRollEndsInDeath =>
        (ShowCapturedChoice && !(IsRansomed && int.TryParse(RansomAmount, out _)))
        || (ShowSoldToThePits && !WonPitFight && SoldToPitsRerollRoll.FirstOrDefault()?.EndsInDeath == true);

    /// <summary>Le Héros perd-il tout son équipement cette bataille (Dépouillé 36, ou combat de gladiateur
    /// perdu puis survécu - jet principal ou sous-jet "Blessures multiples"), tel que Terminer
    /// l'appliquera. Connu dès l'étape Blessure, comme IsDead : la Vente et Réallouer ne proposent plus son
    /// équipement d'origine, et ce qu'on lui réalloue ensuite (un objet racheté) lui reste bien (retour
    /// utilisateur 2026-11-02 - l'arbalète rachetée disparaissait à Terminer).</summary>
    public bool LosesAllEquipment => Warrior.IsHero && !IsDead
        && ((!string.IsNullOrWhiteSpace(InjuryResultText) && int.TryParse(ManualRoll, out var roll)
                && SeriousInjuryEffectTable.TryGetOutcome(roll, out var outcome) && outcome.Kind == SeriousInjuryEffectKind.LoseAllEquipment)
            || (ShowSoldToThePits && !WonPitFight && SoldToPitsRerollRoll.FirstOrDefault() is { } reroll && !string.IsNullOrWhiteSpace(reroll.InjuryResultText))
            || MultipleInjuryRolls.Any(s => s.LosesAllEquipment));

    /// <summary>Or gagné ou payé par les Blessures de ce guerrier tel que Terminer l'appliquera
    /// (ApplyWarriorOutcomesAsync) : rançon d'un Capturé (61), combat de gladiateur gagné (+50 CO) ou
    /// perdu puis racheté sur sa relance, sur le jet principal comme sur chaque sous-jet. Jusqu'ici absent
    /// du solde du wizard, qui affichait donc une trésorerie différente de celle écrite à Terminer.</summary>
    public int TreasuryDelta =>
        (ShowCapturedChoice && IsRansomed && int.TryParse(RansomAmount, out var ransom) ? -ransom : 0)
        + (!ShowSoldToThePits ? 0
            : WonPitFight ? InjurySubRollEntry.PitFightWinGold
            : SoldToPitsRerollRoll.FirstOrDefault() is { } reroll && !string.IsNullOrWhiteSpace(reroll.InjuryResultText) ? reroll.RansomTreasuryDelta : 0)
        + MultipleInjuryRolls.Sum(s => s.TreasuryDelta);

    /// <summary>Figurines d'un groupe d'Hommes de main mortes sur leur D6 de Blessure cette bataille.</summary>
    public int FigureDeathCount => FigureInjuryRolls.Count(f => f.IsDeath);

    /// <summary>Effectif encore vivant après les Blessures de cette bataille - base de tout ce qui compte
    /// les figurines au-delà de l'étape Blessure (renvoi, recrutement, vente de pierres magiques, Valeur de
    /// Bande). HeadCount, lui, reste l'effectif d'AVANT la bataille (celui qui a pu être mis hors de
    /// combat).</summary>
    public int SurvivingHeadCount => IsDead ? 0 : HeadCount - FigureDeathCount;

    /// <summary>DismissCount ramené à l'effectif survivant - un renvoi saisi puis rendu caduc par un retour
    /// à l'étape Blessure (le guerrier meurt finalement) ne renvoie ni figurine ni équipement fantôme.</summary>
    public int EffectiveDismissCount => Math.Min(DismissCount, SurvivingHeadCount);

    private void NotifyDeathStateChanged()
    {
        NotifyDecisionsChanged();
        OnPropertyChanged(nameof(IsDead));
        OnPropertyChanged(nameof(IsDeadFromInjuries));
        OnPropertyChanged(nameof(IsDeadBeforeDuel));
        OnPropertyChanged(nameof(CanSearchRareItems));
        OnPropertyChanged(nameof(SummaryText));
        OnPropertyChanged(nameof(LosesAllEquipment));
        OnPropertyChanged(nameof(ShowsInExperienceStep));
        OnPropertyChanged(nameof(CanBeDismissed));
        OnPropertyChanged(nameof(FigureDeathCount));
        OnPropertyChanged(nameof(SurvivingHeadCount));
        OnPropertyChanged(nameof(EffectiveDismissCount));
        OnPropertyChanged(nameof(DismissLabel));
        OnPropertyChanged(nameof(IsFullyDismissed));
        OnPropertyChanged(nameof(HasMilestone));
        OnPropertyChanged(nameof(HasExplorationMilestone));
    }

    /// <summary>XP accordée par un résultat "Survie Miraculeuse contre Toute Attente" (66, Héros
    /// uniquement - voir Core.Rules.SeriousInjuryEffectTable.GainExperience) - jusqu'ici appliquée
    /// directement à Warrior.Experience à l'enregistrement (WarbandDetailViewModel.EndOfGame.
    /// ApplySeriousInjuryEffectAsync) sans jamais être reflétée ici, donc invisible pour MilestoneCount/
    /// AdvanceRolls : un guerrier franchissant un palier grâce à ce seul bonus n'obtenait jamais son jet
    /// de Progression (retour utilisateur 2026-09-04 - "si avec ce px on atteint un advance... on a pas
    /// de sélection de skill"). Compte le jet principal ET chaque sous-jet "Blessures multiples" tombant
    /// sur 66 - peut cumuler plusieurs +1 si plusieurs sous-jets tombent sur ce résultat, même principe
    /// cumulatif que le reste de la table (voir ApplySeriousInjuryEffectAsync.GainExperience).</summary>
    public int SeriousInjuryBonusExperience
    {
        get
        {
            var count = 0;
            if (int.TryParse(ManualRoll, out var roll) && roll == 66) count++;
            foreach (var sub in MultipleInjuryRolls)
                if (int.TryParse(sub.ManualRoll, out var subRoll) && subRoll == 66) count++;
            return count;
        }
    }

    /// <summary>Nombre de cases à bord épais franchies par les PX gagnés cette partie (voir
    /// ExperienceMilestones) - peut dépasser 1 si le guerrier cumule assez de PX pour sauter
    /// plusieurs paliers d'un coup, d'où AdvanceRolls plutôt qu'un jet unique. Inclut
    /// SeriousInjuryBonusExperience depuis le 2026-09-04 (voir sa doc) en plus d'ExperienceGained.</summary>
    public int MilestoneCount => WarriorOutcomeRules.MilestonesCrossed(Warrior.IsHero, Warrior.Experience,
        ExperienceGained + SeriousInjuryBonusExperience);
    public bool HasMilestone => GainsExperience && !IsDeadFromInjuries && MilestoneCount > 0;

    /// <summary>Paliers franchis UNIQUEMENT par l'XP accordée en Exploration (ExplorationBonusExperience),
    /// comptés à partir du point où l'étape Progression normale s'est déjà arrêtée (Warrior.Experience +
    /// ExperienceGained + SeriousInjuryBonusExperience) plutôt que depuis Warrior.Experience directement -
    /// évite de recompter/refaire jeter un palier déjà traité par MilestoneCount ci-dessus. Nécessaire
    /// parce que l'Exploration (chapitre "Revenus") a lieu APRÈS la Progression dans la séquence
    /// officielle du livre (voir la doc de classe d'EndOfGamePageViewModel) : un palier uniquement
    /// atteint grâce à cet XP-là ne peut être détecté qu'une fois l'Exploration résolue, jamais pendant la
    /// Progression elle-même. Réutilise exactement la même mécanique (ExperienceMilestones,
    /// AdvanceRollEntry, HeroAdvanceTable/HenchmanAdvanceTable) via une deuxième carte Progression
    /// insérée après l'étape Exploration - voir EndOfGamePageViewModel.Steps/
    /// WizardStep.IsExplorationAdvance.</summary>
    public int ExplorationMilestoneCount => WarriorOutcomeRules.ExplorationMilestonesCrossed(Warrior.IsHero,
        Warrior.Experience + ExperienceGained + SeriousInjuryBonusExperience, ExplorationBonusExperience);

    public bool HasExplorationMilestone => GainsExperience && !IsDeadBeforeDuel && ExplorationMilestoneCount > 0;

    /// <summary>Héros et Hommes de main utilisent deux tables de Blessures Graves totalement
    /// différentes (D66 vs D6, voir SeriousInjuryTable/HenchmanInjuryTable) - ce placeholder garde la
    /// distinction visible sur l'étape Blessure de chaque guerrier (ArchetypeName, affiché à côté,
    /// n'en dit rien explicitement).</summary>
    public string RollPlaceholder => _loc[Warrior.IsHero ? "EndOfGameRollPh" : "EndOfGameHenchmanRollPh"];

    /// <summary>Ligne d'un Héros promu pendant cette Fin de partie (voir EndOfGamePageViewModel.Promotion) : son
    /// XP de bataille et sa promotion sont déjà annoncées sur la ligne du groupe, la sienne ne montre que ce que
    /// l'Exploration lui apporte.</summary>
    public bool IsPromotedHero { get; init; }

    /// <summary>Décisions de cette ligne dans le brouillon, à enregistrer dans la session : statut et effectif après les
    /// Blessures, puis XP de la bataille (bonus de Survie miraculeuse compris). Un guerrier mort garde son XP saisie : le
    /// brouillon l'ignore tant qu'il est mort, elle revient s'il ne l'est plus.</summary>
    public IReadOnlyList<IDraftContributor> Contributors { get; }

    /// <summary>Publie la ligne dans le brouillon : ses contributeurs, et chaque saisie qui change l'issue du guerrier
    /// prévient la session.</summary>
    public void RegisterIn(EndOfGameSession session)
    {
        foreach (var contributor in Contributors) session.Register(contributor);
        DecisionsChanged += (_, _) => session.NotifyDecisionsChanged();
    }

    /// <summary>Une saisie a changé l'issue du guerrier (statut, effectif, XP).</summary>
    public event EventHandler? DecisionsChanged;

    private void NotifyDecisionsChanged() => DecisionsChanged?.Invoke(this, EventArgs.Empty);

    private WarriorDraft AfterInjuries(WarriorDraft warrior) =>
        IsDeadFromInjuries
            ? warrior with { Status = WarriorStatus.Dead }
            : warrior with { Status = StatusAfterInjuryEffects(), HeadCount = HeadCount - FigureDeathCount };

    /// <summary>Statut d'un guerrier qui survit à ses Blessures, comme ApplyWarriorOutcomesAsync : Malade ou Retraité
    /// par chaque effet de la table, dans l'ordre des jets (jet principal, relance d'un combat de gladiateur perdu,
    /// sous-jets « Blessures multiples » et leur relance), le dernier l'emportant. Le second œil perdu, déjà borgne ou
    /// dans la même partie, force la retraite.</summary>
    private WarriorStatus StatusAfterInjuryEffects()
    {
        var status = Status;
        var blinded = Warrior.Injuries.Any(i => InjuryCatalogLookup.RollRangeMatches(i.Item.RollRange, BlindedInOneEyeRoll));

        void Apply(SeriousInjuryOutcome? outcome, string manualRoll)
        {
            status = outcome?.Kind switch
            {
                SeriousInjuryEffectKind.MissNextGame or SeriousInjuryEffectKind.MissGamesRollD3 => WarriorStatus.Sick,
                SeriousInjuryEffectKind.ForcedRetirement => WarriorStatus.Retired,
                _ => status,
            };
            if (int.TryParse(manualRoll, out var roll) && roll == BlindedInOneEyeRoll) blinded = true;
        }

        // Relance du jet principal : l'écriture lit le seul jet, sans sous-jet de branche ; celle d'un sous-jet, l'effet
        // complet (InjurySubRollEntry.EffectOutcome).
        void ApplyPitFightReroll(bool shown, bool won, IEnumerable<InjurySubRollEntry> reroll, bool withBranch)
        {
            if (!shown || won) return;
            if (reroll.FirstOrDefault() is not { } entry) return;
            Apply(withBranch ? entry.EffectOutcome(blinded) : RollOutcome(entry.InjuryResultText, entry.ManualRoll, blinded), entry.ManualRoll);
        }

        if (!string.IsNullOrWhiteSpace(InjuryResultText))
            Apply(ShowInjuryBranchSubRoll ? InjuryBranchOutcome : RollOutcome(InjuryResultText, ManualRoll, blinded), ManualRoll);
        ApplyPitFightReroll(ShowSoldToThePits, WonPitFight, SoldToPitsRerollRoll, withBranch: false);
        foreach (var sub in MultipleInjuryRolls)
        {
            Apply(sub.EffectOutcome(blinded), sub.ManualRoll);
            ApplyPitFightReroll(sub.ShowSoldToThePits, sub.WonPitFight, sub.SoldToPitsRerollRoll, withBranch: true);
        }
        return status;
    }

    private static SeriousInjuryOutcome? RollOutcome(string resultText, string manualRoll, bool alreadyBlindedInOneEye) =>
        !string.IsNullOrWhiteSpace(resultText) && int.TryParse(manualRoll, out var roll)
        && SeriousInjuryEffectTable.TryGetOutcome(roll, alreadyBlindedInOneEye, out var outcome) ? outcome : null;

    private const int BlindedInOneEyeRoll = 31;

    private WarriorDraft AfterExperience(WarriorDraft warrior) =>
        warrior with { Experience = warrior.Experience + (IsDead ? 0 : ExperienceGained) + SeriousInjuryBonusExperience };

    /// <summary>Le récap est une vue mise en cache : relu à chaque arrivée sur l'étape.</summary>
    public void NotifySummaryChanged() => OnPropertyChanged(nameof(SummaryText));

    /// <summary>Ligne affichée à l'étape Récapitulatif - ne liste que ce qui a réellement changé.</summary>
    public string SummaryText
    {
        get
        {
            var parts = new List<string>();
            // Un mort de cette bataille ne gagne ni XP ni Progression (voir ApplyWarriorOutcomesAsync) - ne
            // pas les annoncer dans le récap.
            if (ExperienceGained != 0 && !IsDead && !IsPromotedHero) parts.Add($"+{ExperienceGained} PX");
            if (ExplorationBonusExperience > 0 && !IsDead)
                parts.Add(string.Format(_loc["EndOfGameRecapExplorationExperienceFormat"], ExplorationBonusExperience));
            if (Status != Warrior.Status) parts.Add(SelectedStatusLabel);
            else if (IsKilledByExploration || IsKilledInDuel) parts.Add(_loc["EndOfGameDeadLabel"]);
            else if (IsSickenedByExploration) parts.Add(_loc["WarriorStatusSick"]);
            // Résultats de table : leur titre seulement (le texte complet est une phrase, illisible dans une liste),
            // sans répéter le statut déjà annoncé (« Mort, Mort. Le guerrier est perdu… », recette du 2026-11-28).
            var injuries = new List<string>();
            if (!string.IsNullOrWhiteSpace(InjuryResultText)) injuries.Add(ResolvedInjuryText);
            injuries.AddRange(MultipleInjuryRolls.Select(sub => sub.InjuryResultText).Where(t => !string.IsNullOrWhiteSpace(t)));
            injuries.AddRange(FigureInjuryRolls.Select(figure => figure.InjuryResultText).Where(t => !string.IsNullOrWhiteSpace(t)));
            foreach (var title in injuries.Select(HistoryText.Title))
                if (!parts.Contains(title, StringComparer.CurrentCultureIgnoreCase)) parts.Add(title);
            if (HasHatredTarget) parts.Add(string.Format(_loc["WarriorsHatredChipFormat"], HatredTargetDisplayName));
            foreach (var advance in IsDead ? [] : IsPromotedHero ? ExplorationAdvanceRolls : AdvanceRolls.Concat(ExplorationAdvanceRolls))
            {
                // Promotion : le nom du nouveau Héros et le résultat de son jet, puis celui du reste du groupe -
                // plutôt que la description complète de la table (récap illisible, recette du 2026-11-11).
                if (advance.IsPromotionResult && advance.PromotedWarriorPreview is { } promoted)
                {
                    var heroResult = advance.NestedHeroRoll?.ShortSummary;
                    parts.Add(string.IsNullOrWhiteSpace(heroResult)
                        ? string.Format(_loc["EndOfGameRecapPromotionFormat"], promoted.Name)
                        : string.Format(_loc["EndOfGameRecapPromotionWithResultFormat"], promoted.Name, heroResult));
                    if (advance.NestedHenchmanRoll?.ShortSummary is { Length: > 0 } remainder) parts.Add(remainder);
                    continue;
                }
                if (advance.ShortSummary is { Length: > 0 } summary) parts.Add(summary);
            }

            return parts.Count > 0
                ? $"{Name} : {string.Join(", ", parts)}"
                : string.Format(_loc["EndOfGameNoChange"], Name);
        }
    }

    /// <summary>Contexte de promotion de la Fin de partie (voir PromotionContext), transmis à chaque
    /// AdvanceRollEntry créé par ce row.</summary>
    private readonly PromotionContext? _promotion;

    /// <summary>Catalogue Injury complet (SpecialRules déjà résolues, voir LibraryService.
    /// GetInjuriesAsync), chargé une seule fois à l'ouverture du wizard - permet à
    /// InjuryBranchSpecialRules de prévisualiser la même résolution que GetOrCreateInjuryAsync fera à
    /// l'enregistrement (WarbandDetailViewModel.EndOfGame), sans attendre la sauvegarde pour afficher
    /// la chip de règle (demande explicite de l'utilisateur 2026-08-25 : "il faut mettre le chip plutôt
    /// que du texte").</summary>
    private readonly IReadOnlyList<Injury> _injuryCatalog;

    public WarriorOutcomeRow(ILocalizer loc, Warrior warrior, string archetypeName, bool gainsExperience, IEnumerable<MagicSchool>? magicSchools = null,
        PromotionContext? promotion = null, IReadOnlyList<Injury>? injuryCatalog = null, HiredSword? pitFighterProfile = null,
        IReadOnlyList<EquipmentItem>? pitFighterEquipment = null, IEnumerable<SpecialRuleChip>? specialRules = null)
    {
        _loc = loc;
        Warrior = warrior;
        HeadCount = warrior.HeadCount;
        OriginalEquipmentIds = warrior.Equipment.Select(we => we.Id).ToList();
        OriginalEquipmentQuantities = warrior.Equipment.ToDictionary(we => we.Id, we => we.Quantity);
        ArchetypeName = archetypeName;
        GainsExperience = gainsExperience;
        _promotion = promotion;
        _injuryCatalog = injuryCatalog ?? new List<Injury>();
        MagicSchools = magicSchools?.ToList() ?? new List<MagicSchool>();
        PitFighterProfile = pitFighterProfile;
        PitFighterEquipment = pitFighterEquipment ?? new List<EquipmentItem>();
        SpecialRules = specialRules?.ToList() ?? new List<SpecialRuleChip>();
        Contributors =
        [
            new DelegateDraftContributor(DraftStage.AfterInjuries, draft => draft.UpdateWarrior(warrior.Id, AfterInjuries)),
            new DelegateDraftContributor(DraftStage.AfterExperience, draft => draft.UpdateWarrior(warrior.Id, AfterExperience)),
        ];

        foreach (var status in new[] { WarriorStatus.Active, WarriorStatus.Dead })
            _statusByLabel[_loc[$"WarriorStatus{status}"]] = status;

        selectedStatusLabel = _statusByLabel.First(kv => kv.Value == warrior.Status).Key;

        // Saisies de CETTE ligne qui peuvent changer l'issue (voir IsDead) - les sous-jets remontent les
        // leurs via leur propre abonnement (PopulateMultipleInjuryRolls/SyncFigureInjuryRolls/
        // PopulateSoldToPitsRerollRoll).
        PropertyChanged += (_, e) =>
        {
            if (e.PropertyName is nameof(SelectedStatusLabel) or nameof(ManualRoll) or nameof(IsRansomed) or nameof(RansomAmount)
                or nameof(WonPitFight) or nameof(HasMultipleInjuryRolls) or nameof(HasSoldToPitsRerollRoll))
                NotifyDeathStateChanged();
        };
    }

    /// <summary>Appelé après un jet de Blessure Grave - synchronise le Statut sur le résultat sans
    /// équivoque de Mort (Héros : 11-15 sur la table D66 ; Homme de main : 1-2 sur la table D6,
    /// mécaniques totalement différentes), DANS LES DEUX SENS : repasse à Actif si le jet est ensuite
    /// changé/effacé vers un résultat qui n'est plus la Mort - bug corrigé le 2026-08-25 (le marquage
    /// Mort restait affiché après avoir retiré/changé le jet, cette méthode ne faisait auparavant que
    /// poser Mort, jamais l'inverse). Le reste (rétablissements, blessures permanentes, "Blessures
    /// multiples"...) ne touche pas le Statut - ces résultats ne sont jamais IsDeath.</summary>
    public void ApplyInjuryRoll(int roll)
    {
        var status = WarriorOutcomeRules.StatusAfterRoll(Warrior.IsHero, roll);
        SelectedStatusLabel = _statusByLabel.First(kv => kv.Value == status).Key;
    }

    /// <summary>(Re)peuple MultipleInjuryRolls avec exactement <paramref name="count"/> sous-jets (le
    /// résultat du 1D6 tiré pour savoir combien en faire, cf. règle "Blessures multiples") - remplace
    /// entièrement les entrées précédentes, un nouveau tirage du 1D6 recommence à zéro plutôt que de
    /// s'ajouter aux sous-jets déjà saisis. N'écrit pas MultipleInjuryCountRoll lui-même : appelée
    /// depuis OnMultipleInjuryCountRollChanged, qui réagit déjà à ce champ.</summary>
    private void PopulateMultipleInjuryRolls(int count)
    {
        MultipleInjuryRolls.Clear();
        for (var i = 1; i <= count; i++)
        {
            var entry = new InjurySubRollEntry(_loc, i, count, isHero: true, labelKey: "EndOfGameMultipleInjuryLabel", injuryCatalog: _injuryCatalog);
            entry.PropertyChanged += (_, _) =>
            {
                OnPropertyChanged(nameof(SummaryText));
                // 2026-09-04 : un sous-jet peut lui-même tomber sur 66 (Survie Miraculeuse, voir
                // SeriousInjuryBonusExperience) - resynchronise AdvanceRolls/ExplorationAdvanceRolls ici
                // aussi, pas seulement sur le jet principal (WarriorOutcomeRow.OnManualRollChanged).
                OnPropertyChanged(nameof(SeriousInjuryBonusExperience));
                SyncAdvanceRolls();
                SyncExplorationAdvanceRolls();
                NotifyDeathStateChanged();
            };
            MultipleInjuryRolls.Add(entry);
        }

        OnPropertyChanged(nameof(HasMultipleInjuryRolls));
        SyncAdvanceRolls();
        SyncExplorationAdvanceRolls();
    }

    /// <summary>Ajuste FigureInjuryRolls pour qu'il compte exactement un jet D6 par figurine hors de
    /// combat (OutOfActionCount), en préservant les jets déjà faits quand le nombre ne diminue pas -
    /// même principe que SyncAdvanceRolls/PopulateMultipleInjuryRolls, mais additif comme SyncAdvanceRolls
    /// (pas de reset complet) puisque le joueur peut ajuster le stepper dans un sens ou dans l'autre
    /// avant de lancer les dés. Total est mis à jour sur les entrées déjà là (label "Figurine i/N") au
    /// lieu d'être figé à leur création, contrairement à AdvanceRollEntry/InjurySubRollEntry des
    /// Blessures multiples dont le total ne varie jamais après coup.</summary>
    private void SyncFigureInjuryRolls()
    {
        while (FigureInjuryRolls.Count < OutOfActionCount)
        {
            var entry = new InjurySubRollEntry(_loc, FigureInjuryRolls.Count + 1, OutOfActionCount, isHero: false, labelKey: "EndOfGameFigureLabel");
            entry.PropertyChanged += (_, _) =>
            {
                OnPropertyChanged(nameof(SummaryText));
                NotifyDeathStateChanged();
            };
            FigureInjuryRolls.Add(entry);
        }
        while (FigureInjuryRolls.Count > OutOfActionCount)
            FigureInjuryRolls.RemoveAt(FigureInjuryRolls.Count - 1);

        foreach (var entry in FigureInjuryRolls)
            entry.UpdateTotal(OutOfActionCount);
        NotifyDeathStateChanged();
    }

    /// <summary>Ajuste AdvanceRolls pour qu'il compte exactement un AdvanceRollEntry par palier
    /// franchi (MilestoneCount), en préservant les jets déjà faits quand le nombre ne diminue pas -
    /// appelé à chaque frappe dans le champ PX de l'étape Expérience (OnExperienceGainedChanged).</summary>
    private void SyncAdvanceRolls()
    {
        while (AdvanceRolls.Count < MilestoneCount)
        {
            // IsHero || IsHiredSword : un Franc-Tireur reste IsHero=false (bonne table de Blessure D6,
            // bon espacement de paliers Homme de main) mais progresse sur la table Héros ("roll on the
            // Heroes Advancement table as opposed to Henchmen") - le seul endroit où ces deux notions se
            // découplent, voir Warrior.IsHiredSword.
            var entry = new AdvanceRollEntry(_loc, AdvanceRolls.Count + 1, Warrior.IsHero || Warrior.IsHiredSword, Warrior, AdvanceRolls, IsSpellcaster, _promotion)
            {
                // Nouveau chef qui apprend la magie : sort au choix à sa toute première progression (1.6).
                OffersSuccessorSpell = Warrior.HasPendingSuccessorSpell && Warrior.IsHero && AdvanceRolls.Count == 0
            };
            entry.PropertyChanged += (_, _) => OnPropertyChanged(nameof(SummaryText));
            AdvanceRolls.Add(entry);
        }
        while (AdvanceRolls.Count > MilestoneCount)
            AdvanceRolls.RemoveAt(AdvanceRolls.Count - 1);
    }

    /// <summary>Même principe que SyncAdvanceRolls, pour ExplorationAdvanceRolls/ExplorationMilestoneCount
    /// - appelée à chaque changement de DistributedExplorationExperience/LeaderExplorationExperience (le
    /// total d'XP Exploration) ou d'ExperienceGained (son point de départ, voir ExplorationMilestoneCount).</summary>
    private void SyncExplorationAdvanceRolls()
    {
        while (ExplorationAdvanceRolls.Count < ExplorationMilestoneCount)
        {
            var entry = new AdvanceRollEntry(_loc, ExplorationAdvanceRolls.Count + 1, Warrior.IsHero || Warrior.IsHiredSword, Warrior, ExplorationAdvanceRolls, IsSpellcaster, _promotion)
            {
                OffersSuccessorSpell = Warrior.HasPendingSuccessorSpell && Warrior.IsHero && AdvanceRolls.Count == 0 && ExplorationAdvanceRolls.Count == 0
            };
            entry.PropertyChanged += (_, _) => OnPropertyChanged(nameof(SummaryText));
            ExplorationAdvanceRolls.Add(entry);
        }
        while (ExplorationAdvanceRolls.Count > ExplorationMilestoneCount)
            ExplorationAdvanceRolls.RemoveAt(ExplorationAdvanceRolls.Count - 1);
    }
}
