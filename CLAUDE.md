# Mordheim Ledger — Notes de contexte pour Claude

Application MAUI (.NET 10) de suivi de bandes et de campagnes Mordheim. Contexte produit et
avancement détaillé : [ROADMAP.md](ROADMAP.md). Ce fichier est là pour reprendre le fil d'une
machine/session à l'autre (l'utilisateur développe depuis plusieurs PC).

## Izanagi

- Spec, qui fait foi : `docs/specs/2026-12-02-mordheim-ledger-design.md`. Plans par jalon : `docs/plans/`.
- Vérifier avant de pousser ou de rendre une tâche : `scripts/check.sh`. Le hook `.githooks/pre-push` lance `scripts/check.sh --host` (activation, une fois par clone : `git config core.hooksPath .githooks`).
- Relecture : `docs/CODING_STANDARDS.md` pour tous les langages, et `docs/standards/<langage>.md` pour chaque langage.
- Jalons : `/izanagi:milestone`, réglé par `.izanagi/config.env`.
- Si aucun skill `izanagi:*` n'est disponible dans la session, dis-le dès ton premier message et donne les commandes d'installation : `/plugin marketplace add Alextradus/izanagi`, puis `/plugin install izanagi@izanagi`.
- Dans ce projet, les skills `izanagi:*` priment sur tout autre skill de même rôle (cadrage, plan, TDD, revue, diagnostic). Ne lance pas à leur place un skill d'un autre plugin.
- Issues : GitHub Issues (`gh`), voir `docs/agents/issue-tracker.md` ; libellés de tri : `docs/agents/triage-labels.md` ; vocabulaire du domaine : `CONTEXT.md` à la racine, voir `docs/agents/domain.md`.

## Architecture

Reprend délibérément les patterns du projet sœur **DmTools** (`D:\Dev\DmTools` sur cette machine —
le chemin peut différer sur les autres PC de l'utilisateur, même auteur, appli MAUI mature) plutôt
que de réinventer :

- `MordheimLedgerApp.Core` (net10.0, **sans dépendance MAUI**) : `Models/` (modèles purs),
  `Data/` (`Entities/` SQLite + `AppDatabase.cs` + `EntityMapping.cs`), `Services/` (CRUD),
  `Rules/` (décisions de règles pures - voir § Règles dans Core ci-dessous)
- `MordheimLedgerApp.Presentation` (net10.0, **sans dépendance MAUI**) : l'assistant de Fin de partie (`EndOfGame/`), les textes
  (`Strings/AppStrings*.resx`, lus par `ILocalizer`) et ce que ces écrans partagent avec la fiche de bande (`Warbands/`, `Components/`)
- `MordheimLedgerApp` (tête MAUI) : `Features/<Domaine>/` (Page + Page.xaml.cs + ViewModel),
  `Components/Dialogs/` (Confirm/Prompt/ActionSheet réutilisables, portés de DmTools),
  `Services/` (LocalizationService/ThemeService/LoadingService), `BaseViewModel`,
  `Resources/Styles/` (Colors/Sizes/Styles = design tokens)
- `MordheimLedgerApp.Tests` (xUnit) : tests de mapping Entity↔Modèle + tests d'intégration des
  services sur une base SQLite temporaire (voir `DataServiceTests.cs`) + tests de règles pures sur
  `Core.Rules` (`RulesTests.cs`, aucune base de données)

**Règles dans Core (branche `feature/rules-to-core`, 2026-08-15)** : suite à l'audit de fidélité aux
mécaniques (§ ci-dessous n'existe que dans l'historique de conversation, pas ce fichier - retenir la
conclusion), une partie du code de règles vivait dans la tête MAUI (`MordheimLedgerApp/Services/`,
`Features/Warbands/CreateEdit/`) plutôt que dans Core, donc hors de portée de
`MordheimLedgerApp.Tests`, qui ne référence que Core et (depuis) Presentation. Déplacé vers `MordheimLedgerApp.Core/Rules/` :
`WeaponLimits`, `ExperienceMilestones`, `SeriousInjuryTable`, `HenchmanInjuryTable`,
`HeroAdvanceTable`, `HenchmanAdvanceTable`, et une nouvelle `RecruitmentRules` (extraite de la
logique jusque-là inline dans `WarbandEditDialogViewModel.IncrementWarrior`/`UpdateRecruitability`/
`ValidateWarriorsStep` - MaxCount/MaxWarriors/trésorerie/MinWarriors/MinCount). Les 4 tables de jets
(D66 Blessures Graves Héros, D6 Blessures Hommes de main, 2D6 Progression Héros/Hommes de main)
résolvaient jusque-là le texte affiché directement via `LocalizationService.Instance[...]` — c'est
précisément pourquoi elles vivaient dans la tête MAUI (Core doit rester sans dépendance de
localisation). Scindé : Core garde le jet de dés + la classification pure (`IsDeath`/`IsSkill`/
validité du jet) et expose une **clé de ressource** (`TryGetTextKey`, ex. `"InjurySerious34"`) plutôt
que le texte résolu ; la Fin de partie (`Presentation/EndOfGame/`, lignes de guerrier et de jet) résout cette clé via
`ILocalizer`. Effet de bord positif : ce découpage rend explicite, pour n'importe
quelle règle du livre, si elle est déjà appliquée (testée dans `RulesTests.cs`) ou seulement décrite
en texte libre pour le joueur.

Deuxième passe la même session : la formule de prix des matériaux (Gromril/Ithilmar, multiplicateur
sur le coût de base) et l'éligibilité de la première dague gratuite étaient dupliquées telles quelles
dans 4-5 endroits (`EquipmentPick.Cost`, `MaterialChoice`, `WarbandEditDialogViewModel.AddEquipment`,
`WarriorEditDialogViewModel.AddEquipment`) - consolidées dans `Core.Rules.EquipmentPricing`
(`IsFreeDaggerEligible`/`CalculateCost`). `RecruitmentRules.CalculateRemainingTreasury` couvre la
formule de trésorerie restante (StartingTreasury - dépenses, sauf en mode Bande existante où c'est la
saisie libre `TreasuryOverride` qui prime).

**`Core/Rules/` est désormais le point d'entrée pour toute nouvelle règle du livre** (ex. compléter le
wizard Fin de Partie avec de nouvelles mécaniques) plutôt que de la coder inline dans un ViewModel -
décision explicite de l'utilisateur, pas juste un refactor ponctuel.

MVVM via **CommunityToolkit.Mvvm** (`[ObservableProperty]`, `[RelayCommand]`, `ObservableObject`)
partout, y compris dans les ViewModels de dialogues. Navigation Shell classique avec routes
enregistrées dans `AppShell.xaml.cs` et paramètres passés en query string (`[QueryProperty]`).

**Équipement de départ au choix des Francs-Tireurs (branche `fix/ogre-equipement`, ticket Support #3, 2026-12-18)** :
`HiredSword.StartingEquipmentIds` = équipement toujours fourni, `StartingEquipmentChoices` = lots complets au choix (Ogre :
Armure légère + deux Gourdins/Épées/Haches mélangés ou une Arme à deux mains, Gourdins en premier ; Tueur de Trolls : deux
Haches ou une Arme à deux mains). Pas de table en plus : `HiredSwordEquipmentEntity.ChoiceIndex` (null = fixe, k = lot k),
déclarée comme `GroupColumn` de la jointure dans `OfficialContentSchema` - la synchro, l'empreinte (suffixe `@k`) et le format
d'échange (`<clé>@k`) recopient le groupe et gardent les doublons. Règle : `Core/Rules/HiredSwordLoadouts` (fixe + lot, choix
absent ou hors bornes = premier lot) ; les trois engagements (assistant, Fin de partie, Exploration) passent par elle, l'assistant par
`BaseViewModel.ChooseHiredSwordLoadoutAsync`, les deux autres par `IEndOfGameDialogs.ChooseHiredSwordLoadoutAsync` (liste d'action, ✕ = pas engagé, rien demandé sans lots), lot affiché et
modifiable par `Components/HiredSwordLoadout/HiredSwordLoadoutView`. `RecruitHiredSwordAsync` groupe les doublons en une
ligne « x2 » comme les Dramatis Personae (deux Épées en donnaient une). Lots éditables dans le Codex ; dans le récap, une puce par lot (« Épée + Hache », maquette du 2026-12-18), qui ouvre la fiche de l'objet ou, pour un lot mélangé, une fiche à un onglet par objet (`EquipmentLotDetailDialog`, contenu partagé avec la fiche d'objet par `EquipmentItemDetailView`).
Les Francs-Tireurs déjà engagés gardent leur équipement.

## Séparation Library vs Campagne

C'est la distinction structurante du modèle de données, demandée explicitement par l'utilisateur :

- **`Models/Library/`** (+ `Data/Entities/Library/`) : le contenu **éditable** — `WarbandArchetype`,
  `WarriorArchetype`, `EquipmentItem`. Chacun porte un `ContentSource` (`Official` / `Modified` /
  `Custom`) affiché comme badge dans l'UI. Éditer une ligne `Official` la bascule en `Modified`
  (jamais de retour silencieux à `Official`) — logique centralisée dans `LibraryService`.
- **`Models/`** (racine) : les **instances jouées** — `Campaign`, `Warband`, `Warrior`,
  `WarriorEquipment`. Recruter un guerrier (`WarriorArchetype.ToWarrior(name)` dans
  `EntityMapping.cs`) copie les stats/coût de l'archétype à cet instant précis ; le `Warrior`
  évolue ensuite indépendamment (XP, blessures) — modifier l'archétype après coup n'affecte pas
  les guerriers déjà recrutés.

**Rangement vérifié (2026-08-15)** : les 12 tables de jointure entre deux concepts Library (ex.
`WarbandArchetypeSkillEntity`, `EquipmentItemSpecialRuleEntity`) vivaient à la racine de
`Data/Entities/` au lieu de `Data/Entities/Library/`, malgré la règle ci-dessus — repéré lors d'un
audit d'architecture puis déplacé (`git mv` + namespace `MordheimLedgerApp.Core.Data.Entities.Library`).
Aucune de ces 12 ne référence de `Warband`/`Warrior` joué, seulement des paires d'archétypes/catalogue.

## Terminologie

Le code utilise les **termes anglais officiels** du jeu (Warband, Warrior, Hero/Henchman, Hired
Sword, Wyrdstone, Trading Post, etc.) même si les échanges avec l'utilisateur sont en français —
conformité avec le matériel officiel plutôt que traduction.

## Style / UI

Même esprit visuel et mêmes interactions que **DmTools** (déjà repris : `BaseViewModel`,
dialogues, `LocalizationService`/`ThemeService`/`LoadingService`, tokens `Resources/Styles/*`).
Pour tout ce qui touche à l'UI/au style (layouts, structure des composants, tailles `OnIdiom`
Windows/Android), reprendre DmTools tel quel plutôt que trimmer ou réinventer — voir l'écran
Settings (`Features/Settings/`) qui reprend la disposition de DmTools intégralement, y compris le
sélecteur de palette (`Components/PalettePicker/`, `ThemeService.AppPalette`) même s'il n'expose
qu'une seule entrée pour l'instant (grim/cendre + vert wyrdstone en accent) — d'autres palettes
pourront s'ajouter plus tard sans retoucher l'écran.

**Icônes** : polices Font Awesome 7 (Solid/Regular/Brands, `Resources/Fonts/`) + RPG Awesome
(`rpgawesome-webfont.ttf`) portées depuis DmTools telles quelles, avec leurs classes de glyphes
générées (`Resources/Icons/{Solid,Regular,Brand,Rpg}Font.cs`, ne pas éditer à la main — regénérer
via IconFont2Code si la police change). Aucune icône gothique/Mordheim-thématique disponible en
police toute faite : RPG Awesome (armes, crânes, dés...) est le meilleur compromis trouvé. Boutons
icône via `Components/FaIconButton/FaIconButtonView` (`GhostIconButtonStyle` = fond transparent,
style implicite = fond accent plein) et `Components/IconTextButton/IconTextButton` (icône + texte
en une seule zone tappable), portés tels quels depuis DmTools.

**Passe cohérence icônes (2026-08-15)** : audit de toutes les icônes de l'app (`SolidFont`/`RpgFont`)
demandé par l'utilisateur, qui a repéré des glyphes utilisés dans le mauvais contexte. Règle
dégagée : **un glyphe = un concept dans toute l'app**, jamais deux sens différents pour le même
glyphe même dans des écrans éloignés. Mordheim se déroule dans le Vieux Monde (Warhammer Fantasy,
pas 40k) : proscrire tout glyphe RPG Awesome à connotation moderne/militaire (ex. `RaAmmoBag`,
écarté au profit de `RaArrowCluster` pour la catégorie Munitions - repéré visuellement comme "sacoche
de chargeur" plutôt que carquois).
- `EquipmentCategoryIconConverter` (puces objet) et `EquipmentItemRow.CategoryIcon`/`CategoryIconFont`
  (tuiles Place du Marché) utilisaient deux mappings différents pour le même `EquipmentCategory` -
  désormais alignés : Armure = `RaVest`, Munitions = `RaArrowCluster`, Divers = `RaPotion`.
- `SolidFont.Shield` n'est plus utilisé nulle part : remplacé par `SolidFont.Users` partout où il
  servait à autre chose que "Bandes" à proprement parler (chips "réservé à ces bandes" dans les
  dialogs Équipement/Animal/Mutation/Compétence, chip "listes d'équipement" et tuile par défaut de
  `WarbandArchetypeView`) - `Users` couvre maintenant tout ce qui touche à la notion de bande.
- Domaine magie : `RaBurningBook` = Sorts uniquement (chips + tuile par défaut de `SpellView`) ;
  `RaCrystalBall` = École de magie (tuile `MagicSchoolView` + chip dans `WarbandArchetypeEditDialog`/
  `DetailDialog`, y compris le bouton "gérer les écoles de magie" en en-tête de `SpellView` - son
  action cible les écoles, pas les sorts). `RaBook` réservé à la catégorie de compétence Érudition ;
  l'onglet Codex garde `SolidFont.BookOpen` (testé avec `RaBook` puis revert, pas de double emploi).
- `SkillCategoryIconConverter` (Combat/Tir/Érudition/Force/Vitesse/Spécial) n'était câblé que sur les
  puces (fiche guerrier, dialogs de recrutement) - la grille de tuiles Compétences du Codex
  (`SkillView.xaml`) affichait un glyphe `Brain` fixe pour toutes les catégories. Corrigé pour utiliser
  le même converter partout ; `SolidFont.Brain` n'est plus utilisé.
- **Bug de fond trouvé en cours de route** : `Components/LibraryItemImage/LibraryItemImageView`
  (icône par défaut des tuiles Codex quand pas d'image) rendait son glyphe via `<Image><FontImageSource>`
  plutôt qu'un `<Label>`. `FontImageSource` rastérise le glyphe dans un bitmap **carré** de taille fixe
  et rogne l'encre qui dépasse ce carré - invisible pour les glyphes compacts, visible pour ceux dont
  l'empreinte est naturellement plus large qu'haute (`RaFootprint`, `RaMuscleUp` repérés coupés à
  l'écran). Remplacé par un `<Label>` (même mécanisme que les icônes de puce ailleurs dans l'app, qui
  n'ont jamais eu ce problème) - corrige les 10 usages de `LibraryItemImageView` d'un coup, pas
  seulement Compétences.

**Accueil et visites guidées (branche `feature/onboarding-tours`, 2026-10-21)** : repris de Resonance
(DmTools, PR #36) tel quel. Carrousel d'accueil à 5 diapos (`Features/Onboarding/`), bande d'exemple
proposée à la fin (`Core/Services/SampleWarband.cs` : Reiklanders recrutés et équipés via les ids
officiels, + `Services/SampleWarbandService.cs` côté appli), visites « projecteur » par écran
(`Services/AppTourService.cs`, plugin intégré en source dans `ThirdParty/PluginMauiOnboarding/`, voir son
README pour les écarts avec l'original) : liste des bandes, fiche de bande, Codex (section Bandes) et
assistant de création (une visite par étape Général/Guerriers/Équipement). Cibles posées en XAML via
`OnboardingTargetBehavior` + clés `AppTourService.XxxKey`. Depuis la 2.0 : diapo « Jouer à plusieurs » et visite de la salle d'attente d'une partie connectée (hôte : QR/code, joueurs, Commencer ; invité : sans le QR). Section « Découvrir » des Paramètres pour
recharger l'exemple, revoir les visites ou l'accueil.

**Photo de la figurine (branche `feature/warrior-photo`, 1.3, 2026-10-26)** : `Warrior.PhotoPath` ne garde
qu'un chemin **relatif** (`warrior-photos/<guid>.jpg`) ; le fichier vit dans `FileSystem.AppDataDirectory`, géré par
`Core/Services/WarriorPhotoStore` (sans dépendance MAUI, racine passée au constructeur) et exposé côté appli par
`Services/WarriorPhotos` (MediaPicker, redimensionné à 1280 px + redressé EXIF). Suppression du fichier centralisée dans
`WarbandService.DeleteWarriorAsync` (toutes les suppressions de guerrier y passent) + réinitialisation de la base ;
dans `WarriorEditDialog`, la photo suit Enregistrer/Annuler (`WarriorEditDialogViewModel.FinalizePhoto`). Non reprise
par `CloneAsPromotedHero`. **Windows : choix de fichier uniquement, pas de webcam** (décision de l'utilisateur,
`WarriorPhotos.IsCaptureSupported` forcé à false, aucune capacité `webcam` dans le manifest). Miniature carrée + silhouette quand pas de photo (maquette `mockups/warrior-photo.html`).

**Branches d'Exploration au choix (branche `feature/exploration-branch-choice`, 2026-10-24)** : les
restrictions de règles de base (recrutement, progression, pickers) restent strictes, décision explicite de
l'utilisateur ; seule l'Exploration est assouplie. Traînard/Prisonniers/Sanctuaire/Cimetière proposent
toutes leurs branches (boutons radio), celle de la bande pré-cochée (`ExplorationOutcomeResolver.
ResolveWarbandOutcome`) ; en choisir une autre affiche un message ambre sous la liste (`AppWarning`, token
fixe par mode dans `ThemeService.Apply`), jamais un dialog ni un blocage, et pas de puce par branche
(retenu sur maquette `mockups/exploration-branches.html`, hors dépôt). Les choix de Héros (Fosse, Puits,
XP répartie, bénédiction) restent réservés aux Héros, voulu.

**Effets de compétences (branche `claude/kind-goldberg-wgnvyq`, 2026-11-05, socle Core seulement)** : conception
validée sur maquettes (canevas « Effets de compétences » sur claude.ai). Principe : **l'app détecte et propose, le joueur
décide** - bonus permanent pré-coché/décochable, usage unique derrière un bouton « Utiliser » (réutilisé ailleurs = déplacé,
avec un message ambre qui dit où il était), modificateur libre sur chaque jet, prérequis/hors règles en ambre, jamais
bloquant ; messages factuels et sobres (pas de « c'est votre choix »). `Skill.Effects` (`Models/Library/SkillEffect.cs` :
Moment/Kind/Value/Targets/Condition/ConditionTargets/Frequency/MinimumPrice/Note), stocké en JSON dans
`SkillEntity.EffectsJson` (`Data/SkillEffectJson.cs`) plutôt qu'en table enfant : la synchro du contenu officiel le recopie
et l'empreinte comme une colonne simple, sans toucher `OfficialContentSchema` (références par OfficialId/nom d'enum, jamais
par Id local). Déclaré dans les JSON de seed (`"effects"` d'une entrée de compétence). Règles : `Rules/RuleEffectResolver`
(effets d'un moment pour des `EffectSubject`, compétences + colonnes `Grants*` des objets portés via un adaptateur - les
`Grants*` ne sont **pas** migrées, décision de l'utilisateur), `SkillPrerequisites`, `EquipmentEligibility` (qui peut équiper
quoi : liste d'équipement + compétences qui ouvrent une catégorie), `OncePerPostBattleLedger`, `EffectValues`. Tests :
règles pures dans `RulesTests.cs`, seed dans `DataServiceTests.cs`. Règles tranchées par l'utilisateur : Expert en Armes
n'ouvre que le tir (la poudre noire est une catégorie distincte, modifiable dans le Codex) ; Chercheur de Ressources vaut
même hors de combat, pas si le Héros est tué (condition `NotDead`, FAQ). Les effets d'objets magiques/règles spéciales
suivront le même modèle plus tard (migration des `Grants*` à ce moment-là). Pas de fusion Achat/Réallouer (décidé). Fait depuis : section « Effets » du Codex (popup d'un effet,
`Core/Rules/EffectHandling`), groupe « Ouvert par … » et prérequis ambre dans les sélecteurs, wizard Fin de partie
(groupes d'étapes de Presentation, vues dans `Features/Warbands/EndOfGame/Effects/`) : bonus d'Objets rares cochables +
modificateur libre, Marchandage sur tout achat (objet rare, Achat, équipement de recrue ; réduction rendue à Terminer,
`HaggleSavings`), dés en plus / relance / ajustement d'Exploration, relance de Blessure grave. Les lignes se reconstruisent
si l'état hors de combat/tué change en revenant en arrière. Case à cocher plutôt qu'interrupteur pour les bonus (contrôle du
reste du wizard). Achat pour la Réserve : ligne « qui peut l'équiper » sur chaque tuile d'arme/armure (Tous / Sauf … /
noms, ⚡ si ouverte par une compétence, « Personne » grisé mais achetable - `EquipmentEligibility.CarriersOf`, paramètre
`carriers` du sélecteur) ; Réallouer : message ambre « hors de la liste d'équipement » sous le Héros (pas de bordure
ambre par puce, `ChipListView` ne la gère pas). Pas fait : filtre « Équipable par la bande » et section « Peut
l'équiper » du récap d'objet (maquettes, non demandés). Écran des conflits de synchro : colonne `EffectsJson` libellée « Effets », valeurs résumées comme dans le Codex (`ContentConflictsDialogViewModel.ValueText`).

**Formulaires en pages (branche `feature/form-pages`, 2026-11-10)** : revient sur le choix d'août (éditions en dialogs) - décision de l'utilisateur sur le canevas « Refonte dialogs et Fin de partie » (claude.ai) : tout formulaire de création/modification devient une page Shell plein écran, les dialogs (centrés) ne gardent que questions, choix et consultations. Gabarit `Components/FormPage/` : `FormPageLayout` (en-tête ✕/titre/sous-titre/étape + barre de progression, zone fixe `TopContent` pour des onglets, contenu seul à défiler, pied à 2 boutons ; `Content` assigné explicitement dans son XAML, sinon son `[ContentProperty(Body)]` imbrique la grille dans elle-même - boucle de mise en page, appli figée), `FormContent<T>` (pendant de `DialogContent`), `FormPage` + `FormNavigator` (`ShowFormAsync`, même contrat que `ShowDialogAsync`, le ViewModel reste un `DialogViewModel` : Annuler/✕/retour Android ne confirment que s'il y a des modifications). Barre d'onglets laissée visible (décision). Convertis : création/modification de bande (`WarbandEditForm`) et guerrier (`WarriorEditForm`), puis les 15 éditions du Codex (branche `feature/codex-form-pages`, `XxxEditForm`, ViewModels toujours nommés `XxxEditDialogViewModel` ; l'assistant de type de bande a ses propriétés d'en-tête/pied comme `WarbandEditDialogViewModel`). Maquettes : pied Précédent/Suivant, abandon par ✕. La Fin de partie utilise le même gabarit (branche `feature/eog-containers`, 2026-11-11) : contenu de chaque étape en cartes (`SectionCardBorderStyle`), mais **pas** de « Étape n/N » ni de barre de progression (le total varie, retiré à la demande de l'utilisateur le 2026-09-22).

**Dialogs restants (branche `feature/dialogs-refresh`, 2026-11-11)** : placement commun posé par `DialogPage` (centrés verticalement partout - sur mobile dans la zone au-dessus de la barre d'onglets du Shell, `DialogSizing.BottomBarInset` = hauteur de la fenêtre - hauteur de la page Shell visible, `Shell.Height` valant -1 sur Android ; plafond de défilement à 70 % de cette zone -, plus de `Margin 0,80` Android ni de `WidthRequest` par dialog ; largeur `DialogSizing.CardWidth` = écran - 32, plafonnée à 480/560 Windows), zone défilante à 70 % de l'écran, titre (et pied de boutons) hors de la zone défilante (`Grid Auto,*,Auto`). `ActionSheetDialog` : ✕ dans le titre au lieu d'un bouton Annuler, liste plafonnée par `DialogSizing.MaxListHeight` (plus de 320 px fixes). Confirmations : libellés d'action (Supprimer/Annuler, Abandonner/Continuer) et bouton rouge (`ConfirmAsync(..., destructive: true)`, `ConfirmDeleteAsync`). Rechargement seulement après une écriture : `IWarbandService.DataVersion` (= `AppDatabase.DataVersion`), `IsUpToDate` sur `WarbandListViewModel`/`WarbandDetailViewModel` - consultation, formulaire annulé ou aller-retour d'onglet ne relisent plus rien. Voile des dialogs = jeton `AppScrim` (ThemeService.Apply, noir 45 % clair / 70 % sombre, vérifié sur les 2 palettes) : ne pas revenir à `AppSurfaceTranslucent`, beige en clair, qui délavait le fond au lieu de l'assombrir.

**Promotion d'un Homme de main (branches `feature/promotion-fixes` + `feature/group-equipment-cost`, 2026-11-11)** : règles et FAQ fournies par l'utilisateur (« The lad's got talent »). Le promu garde l'XP de la partie (clone recopié à l'enregistrement) et part avec une copie de l'équipement du groupe ; listes proposées = celles des Héros de la bande, liste spéciale comprise (`PromotionContext`) ; le plafond de 6 Héros compte les promotions déjà obtenues dans la même Fin de partie ; le promu est Héros dès l'étape Expérience : il ajoute un dé d'Exploration et fait sa recherche d'objet rare (`AdvanceStepsViewModel.Promotion`). Désignable aussi pour un effet d'Exploration qui vise « un de vos Héros » (branche `feature/promoted-hero-exploration`) : Héros envoyé de la Fosse, test du Puits, XP répartie - pas l'Arme bénie (vise une ligne d'équipement déjà en base). Le groupe Progression tient une ligne par promu (`PromotedHeroRows`, reconstruite si l'aperçu change, `AllOutcomeRows` = `WarriorRows` + promus) ; l'Exploration étant enregistrée avant la promotion, son XP répartie passe par `PromoteHenchmanAsync(..., explorationExperience)` et ses paliers d'Exploration sont appliqués juste après, Malade/Mort ensuite par `PostBattleSequenceService.ApplySicknessAsync`. Le récap a une ligne par promu (XP d'Exploration, progressions) et annonce le Puits raté (« Indisponible »). Équipement d'un groupe d'Hommes de main : prix × effectif dans tous les formulaires (sauf mode libre), « Équiper » depuis l'inventaire exige un exemplaire identique par modèle (`IWarbandService.EquipWarbandItemToWarriorAsync`, tests dans `WarbandMutationTests`).

**Réallouer aux Hommes de main (branche `fix/reallouer-hommes-de-main`, 2026-12-29)** : retour d'un joueur. Les groupes déjà dans la bande
sont des porteurs de l'étape Réallouer (`ReallocationCarrier.IsGroup`), un exemplaire par figurine sans rien demander ; un groupe qui donne à
un Héros met le reste dans la réserve. Leurs déplacements vivent dans une copie (`TradingStepsViewModel.ReallocatedEquipmentOf`), posée sur la
fiche à Terminer seulement : le renvoi d'une figurine, la promotion et le prix d'un renfort relisent `Warrior.Equipment` d'avant. **Afficher
l'équipement d'un groupe après cette étape = passer par cette copie.** N'y figurent pas : les groupes recrutés dans la même Fin de partie, qui se
servent déjà dans la réserve, et ceux qui ont la règle « pas d'équipement » (rats, Zombies), sauf s'ils en portent.
Tout ce qui n'est ni arme ni armure est réservé aux Héros (mordheimer.net), sauf si la liste du groupe le cite : même message ambre « hors de la liste »,
`EquipmentEligibility.IsReservedForHeroes`.

**Enregistrement de la Fin de partie vers Core (branche `feature/eog-core-tests`, 2026-11-11)** : les 1 600 lignes d'écriture vivaient dans la page de l'appli MAUI, hors de portée de `MordheimLedgerApp.Tests` - d'où les bugs de la promotion trouvés seulement en recette. Méthode retenue, morceau par morceau : chaque règle d'écriture passe dans un service Core qui reçoit des décisions déjà prises (aucun jet, aucune phrase d'Historique - le wizard garde l'UI, les jets et `Loc`), et chaque morceau arrive avec ses tests d'intégration sur base temporaire. Fait : `Core/Services/AdvancementService` (progression, promotion d'un Homme de main ; `AdvancementServiceTests`, vérifiés en sabotant les correctifs), `Core/Services/ExplorationRewardService` (or, pierres, rappels, Catacombes, XP du chef/répartie, Zombies offerts, prisonnier équipé, arme bénie, Franc-Tireur offert - le wizard remplit `ExplorationRewards` ; `ExplorationRewardServiceTests`). Les `Dispose` des tests attendent la fin du seed avant de supprimer la base (sinon « fichier utilisé » aléatoire). `Core/Services/PostBattleTradingService` (écart de la réserve, prix des objets rares, recrutement des personnages spéciaux payés en or/pierre/objet, paire Ulli et Marquand ; `PostBattleTradingServiceTests`). `Core/Services/RosterChangeService` (recrutement, renforts, renvois, ventes d'équipement porté, réallocation ; `RosterChangeServiceTests`) - l'extraction a révélé deux bugs, corrigés : un nouveau groupe recruté en Fin de partie recevait « Épée x3 » (quantité = effectif au lieu de par modèle) et un groupe renforcé gagnait une ligne d'équipement en plus. Les groupes déjà recrutés avant le correctif gardent leurs quantités (pas de réparation automatique : impossible de distinguer d'un vrai x2). `Core/Services/InjuryService` (catalogue des blessures, effets Palier 1 cumulés, Rancune, capture/rançon, combats de gladiateur, morts par figurine, suppression d'un groupe vide ; `InjuryServiceTests`) - `InjuryCatalogLookup` déplacé dans `Core/Rules` ; corrigé au passage : un jet hors table recréait une blessure du même nom à chaque fois. `Core/Services/PostBattleSequenceService` (branche `feature/eog-core-rest`) : captifs (rançon, vente, Zombie, sacrifice), vente de pierre magique, récompenses de scénario, soldes payées/refusées/prépayées, embauche d'un Franc-Tireur, départ des vagabonds (+ délai), paiement et duel de la paire, maladie/Puits/Fosse ; `PostBattleSequenceServiceTests` - corrigés au passage : deux captifs tués sans groupe de Zombies créaient deux groupes d'un Zombie, et un captif tué pouvait rejoindre un groupe de Zombies anéanti dans la même partie. Toutes les écritures de la Fin de partie passent désormais par un service Core testé (le wizard garde UI, jets et Historique) ; la saisie de la paire (« Où est l'Argent ? » : céder du matériel ou duel, objets pris du plus cher au moins cher) est dans `Core/Rules/PairDebtRules` depuis le 2026-11-14, la réserve qui en résulte étant écrite par `PostBattleTradingService.ApplyReserveAsync`.

**Formulaires de correction (branche `feature/correction-forms`, 2026-11-14)** : décision de l'utilisateur, maquette
« Fiche guerrier : modifier ou corriger » (claude.ai). Principe : **création = assistant avec les coûts, entre deux parties =
Fin de partie, tout le reste = corrections qui ne touchent jamais à l'or**. Le crayon de la carte guerrier ouvre
`WarriorQuickEditForm` (photo + nom + ligne « Corriger la fiche ») ; la correction complète est `WarriorEditForm` (même
`WarriorEditDialogViewModel`, enchaînée par `WarbandDetailViewModel.OpenWarriorEditDialogAsync` via `WantsCorrection`), avec
un bandeau ambre : aucun débit, aucun remboursement (retrait d'un guerrier compris), sorts au choix libre, pas de budget
dans le sélecteur (`availableGold: null`). Le formulaire de bande d'une bande déjà créée impose le mode libre (case masquée,
trésorerie et pierre en saisie libre, même bandeau). `RefundRules` et tout le calcul de remboursement ont été supprimés avec ;
les coûts ne vivent plus que dans l'assistant de création et la Fin de partie.

**Accessibilité (branche `feature/dialog-accessibility`, 2026-11-14)** : recette UI Automation sous Windows (le contenu des
dialogs était déjà exposé depuis la refonte des dialogs). Boutons icône (`FaIconButtonView`) : nom accessible via
`SemanticProperties.Description` = `AccessibleName` > `Tooltip` > nom par défaut du glyphe (`DefaultAccessibleName`, clés
`A11y*` ; un nouveau glyphe sans nom par défaut doit porter un `Tooltip`) ; ✕ des puces « Retirer <nom> ». **Contrôles
tapables (`IconTextButton`, `TabToggleButton`, ligne « Corriger la fiche ») = mise en page `InputTransparent` + `Button`
transparent par-dessus** qui porte action et nom (un geste sur une mise en page n'est actionnable ni au clavier ni par
Narrateur/TalkBack) ; **jamais de geste (PointerGestureRecognizer compris) sur ce Button : sous Android il avale le clic** - le
survol va sur la grille parente. Bouton Jouer de la liste des bandes = vrai `Button`. Limites connues : la page sous un dialog
reste lisible par Narrateur (MAUI n'applique pas `ExcludedWithChildren` sous WinUI, essayé) ; la sélection d'une ligne de
liste (corps de ligne) reste un geste.

**Duos de Dramatis Personae (branche `feature/dp-partner-codex`, 2026-11-14)** : le jumelage (Ulli et Marquand) est une donnée,
pas du code dédié - `PairedWithDramatisPersonaId` (lien symétrique), `IsHiddenFromSearchPicker` (moitié masquée, recrutée avec
l'autre), `PairDescription` (portée par la moitié principale). Désormais éditable dans le Codex (champ « Partenaire (duo) » et
« Description du duo ») : `LibraryService.SyncDramatisPersonaPartnerAsync` garde le lien symétrique et défait les anciens liens ;
celui qui choisit un nouveau partenaire devient la moitié principale, ré-enregistrer sans changer de partenaire ne touche pas aux
rôles (tests `DramatisPersonaPartner_*`). Indépendant : corruption/rétention/« Où est l'Argent ? »/duel se déclenchent sur la
règle spéciale « Une Poignée d'Or » (n'importe quel Dramatis Persona qui la porte, seul ou en duo). Plusieurs à la fois : l'étape
« Une Poignée d'Or » a une carte par personnage ou duo (`FistfulOfCrownsEntry`, groupes par `Core/Rules/FistfulOfCrownsRules`) - sans
multijoueur, l'appli propose la corruption de tous ceux que la bande n'a pas (à terme, le lobby saura qui est chez l'adversaire) ;
les paiements se règlent dans l'ordre des cartes (`PairDebtRules.SettleInOrder` : or tant qu'il y en a, sinon saisie dans ce qui
reste de la réserve, sinon duel), un duel par carte impayée, le premier perdu tue le meneur. Seul l'or réellement payé sort du
solde du wizard (une dette réglée par saisie/duel bloquait à tort les étapes suivantes).

**Nouveautés après une mise à jour (branche `feature/whats-new`, 1.5, 2026-11-13)** : dialog `Components/Dialogs/WhatsNewDialog`
affiché une fois par version (majeure.mineure) sur la liste des bandes, après le message de synchro du contenu ; jamais à la
première installation (`OnboardingViewModel.FinishAsync` marque la version vue), ni en mode E2E. Le texte est la section
`<h2>majeure.mineure</h2>` du changelog du site (`Website/changelog.html` + `en/changelog.html`, embarqués comme MauiAsset
`changelog/fr.html`/`en.html`) - la même que `PlayPublisher.cs` envoie en notes Google Play : **écrire la section de la version dans
les deux changelogs avant chaque release**, sinon rien ne s'affiche. Extraction et règle d'affichage dans `Core/Services/WhatsNew`
(`WhatsNewTests`), préférence `whats_new_seen` dans `Services/WhatsNewService`. À relire depuis Paramètres › Découvrir.

**« Nous écrire » (branche `claude/laughing-bardeen-bmfz3a`, 2026-11-27)** : remplace le Google Form de Paramètres (maquette
`mockups/report-issue.html`). Message sans compte : `Features/Feedback/FeedbackForm` (FormPage) → `Services/FeedbackService`
→ relais Cloudflare Worker → ticket dans le dépôt **privé** `Narfedome/Support`, commun à Mordheim Ledger et Resonance
(`app:mordheim`/`app:resonance`). Le relais (`relay/`, TypeScript) et le tri IA (`anthropics/claude-code-action`) vivent
dans ce dépôt Support, pas ici. Core : `Models/Feedback/FeedbackReport`, `Rules/FeedbackRules` (limites
alignées sur le Worker), `Services/FeedbackClient` + `FeedbackOutbox` (file hors connexion vidée au lancement par
`WarbandListViewModel`) ; tests `FeedbackTests.cs`. Type « Traduction à revoir » à part : le français vient surtout d'une
traduction automatique de mordheimer.net. **Aucune adresse e-mail demandée** (décision de l'utilisateur : envoyer des
e-mails exigeait de vérifier un domaine chez Resend, retiré) : le joueur voit la correction dans les nouveautés. Suivi :
étiquette `corrigé` posée à la main, puis le tag `v*` déclenche `.github/workflows/notify-release.yml` → `POST /released`
(`livré:X.Y.Z`, ticket fermé). Relais déployé par copier-coller dans le tableau de bord Cloudflare
(`relay/dashboard/worker.js` du dépôt Support, généré par `npm run build:dashboard`). Tant que `FeedbackService.Endpoint` est nul, Paramètres ouvre encore le Google Form. Pas fait : copie de
la bande jointe (attend l'export de la v2). Politique de confidentialité du site mise à jour (FR/EN).

**Règles du livre de base restantes (branche `claude/nifty-hopper-dn1cdr`, 1.6, 2026-11-26)** : maquettes et récap des
décisions sur le canevas « Chef, Expérience et Scénario » (claude.ai). Core : `Rules/UnderdogExperience` (table de
l'outsider, multijoueur du Town Cryer 5 : la bande la plus faible contre celle juste au-dessus), `Rules/ExperiencePrefill`
(survie, chef vainqueur, outsider), `Rules/LeaderSuccessionRules` (Commandement > XP > D6, successeur imposé, bande qui
s'effondre, avertissement au recrutement d'un chef), `Services/LeaderSuccessionService` (succession, chef racheté, archivage ;
`LeaderSuccessionServiceTests`). Réglages du Codex plutôt que du code par bande : `WarriorArchetype.IsDesignatedSuccessor`
(Nécromancien), `CanBeRehiredAfterDeath` (Vampire), `WarbandArchetype.SuccessorLearnsMagic` (Sœurs, Possédés, Kermesse) ;
le successeur porte `Warrior.CastsAsSuccessor`/`HasPendingSuccessorSpell` (sort au choix à sa première progression).
Appli : valeurs adverses au début de partie (`Warband.OpponentRatings`, partagées avec l'aide des Dramatis Personae), nom du
scénario en saisie libre (Historique), XP pré-remplie avec une ligne d'astuce (jamais imposée), étape « Nouveau chef » juste
avant le recrutement (`RecruitmentStepsViewModel.LeaderSuccession`), message ambre au recrutement d'un chef, bandes archivées
(onglet « Archivées », fiche en lecture seule, désarchivables - `Warband.IsArchived`). Corrigé au passage : la copie faite
avant l'édition d'un type de guerrier/de bande dans le Codex perdait `IsLeader`/`MinCount`/`MinWarriors` ; la case « Chef »
du Codex pilote désormais `IsLeader`. **Vérifier l'UI sans Windows** : un projet jetable `net10.0` qui inclut les `.cs`/
`.xaml` de l'appli (`MauiXaml` avec `Link="%(RecursiveDir)..."`, sans `UseMaui`) compile l'appli entière sous Linux ;
`dotnet build -c Release -p:MauiXamlInflator=XamlC` y signale les liaisons introuvables (XC0045). Ne remplace pas une
recette sur appareil.
Suite (2026-11-27) : **sort tiré en double** = difficulté -1, cumulable (`WarriorSpell.DifficultyReduction`, puce « (−1) »,
`Rules/SpellRules.Learn`, `Services/SpellLearningService`, utilisé par `AdvancementService`) ; le dialog de tirage accepte le
doublon en Fin de partie (`allowDuplicate`), pas au recrutement. **Grimoire** (Tome of Magic, livre + FAQ) : étape « Grimoire »
quand un Grimoire est acquis pendant la Fin de partie (`TradingStepsViewModel.TomeOfMagic`, `Rules/TomeOfMagicRules`) - un
lanceur gagne un sort (sa liste ou Magie Mineure), sinon un Héros avec Savoir Arcanique apprend la Magie Mineure
(`Warrior.ExtraMagicSchoolId`) et tire son premier sort, sinon effet perdu ; effet unique à l'acquisition, message ambre
« déjà utilisé » quand un Grimoire est donné ensuite (inventaire, Réallouer, correction). Interdit aux Chasseurs de
Sorcières et Sœurs de Sigmar (`restrictedToWarbandIds`).

**Races par type et objets à usage unique (branche `feature/consumables`, 1.6, 2026-11-27)** : canevas « Objets à usage
unique » (claude.ai). Race ≠ type ≠ classe ≠ profil racial (maximums seulement, pas fusionnable avec la race) :
`WarriorArchetype`/`HiredSword`/`DramatisPersona.RaceId` (null = race de la bande, `Rules/RaceRules.EffectiveRaceId`),
choisi dans le Codex via `Components/RaceChoice` ; races et profils raciaux ont leur section « Races » du Codex, juste après Bandes (`Races/RaceSectionView`, onglets Races / Profils raciaux, listes à plat) - les deux icônes « gérer » de la section Bandes et leurs pages à part (`RaceListPage`/`RacialProfileListPage`) sont supprimées ; supprimer une race vide ses références (`LibraryService.
DeleteRaceAsync`, usage par `GetRaceUsageAsync`). Objets : `EquipmentItem.SingleUse` (`Models/Library/SingleUse.cs`, JSON
`SingleUseJson` comme les effets de compétences : moment, cible Guerrier/Arme/Bande, bonus de la partie avec dés, table de
conséquences) et `NoEffectOnRaceIds` (CSV, déclaré dans `OfficialContentSchema`). Partie en cours : `GameItemUse`
(table `GameItemUseEntity`, enfant de la bande et du guerrier), écrit au début de partie et consommé en dernier à Terminer
par `Core/Services/SingleUseService` (sur les guerriers que le wizard tient en mémoire, sinon un enregistrement ultérieur
écraserait « I +1 ») ; les objets pris dans la réserve sont retirés de l'instantané de réserve du wizard dès le chargement
(`SingleUseReserve`), sinon la réécriture de la réserve les ressusciterait. `Warrior.AddictedToEquipmentItemId`
(retirable dans « Corriger la fiche ») et `GainedSpecialRuleIds` (Stupidité des Champignons, ajoutée aux puces de règles).
Les valeurs de la partie s'affichent en bleu `AppGameModifier` (bleu de sélection, `ThemeService.Apply`, plus sombre en
clair ; `StatRowView.GameModifiers`) : pas l'accent, trop proche du vert « a progressé » dans la palette wyrdstone.
Habits de soie : `EquipmentItem.LostAfterOutOfActionOn`/`LostAfterOutOfActionLeaderOnly` (1D6 ≤ 3 si le chef a été mis hors
de combat), carte dans la même étape de Fin de partie. Le reroll de Déroute n'est pas géré (déroute écartée).
**Dramatis Personae hors du périmètre de l'équipement** (décision de l'utilisateur, recette du 2026-11-28) : ils n'utilisent
que leur propre équipement - jamais utilisateurs d'un Grimoire (`TomeOfMagicRules.Users`), ni porteurs dans Réallouer,
« Équiper » de l'inventaire ou la ligne « qui peut l'équiper » de l'Achat.
Tout est éditable dans l'onglet Règles du formulaire d'objet (`StatModifierEditRow`/`AfterBattleEditRow`, aperçu et messages
ambre via `SingleUseRules.FirstOverlap`/`IsOutsideDice`, jamais bloquants) ; une règle gagnée est gardée par id officiel, ou
`AfterBattleOutcome.SpecialRuleLocalId` pour une règle créée dans le Codex. Textes partagés (récap, conflits de synchro, Fin de
partie) : `Services/SingleUseText`.
**Mentions honorables** (canevas « Hors course et Codex », écran 7) : un seul groupe de la fiche pour les morts et les départs,
cartes quasi complètes en lecture seule, pastille de cause en haut à droite et bordure de sa couleur (Mort = `AppDanger`,
Parti = `AppWarning`, Renvoyé = `AppGameModifier`, Perdu = `AppTextMuted` ; `Rules/HonorableMentionRules`, cause dans
`Warrior.OutReason`, le statut Mort/Retraité reste la vérité des règles). Les départs ne sont plus supprimés de la base :
`Services/WarriorDepartureService.RetireAsync` (renvoi, dépendant sans dose, solde refusée, vagabond reparti, Dramatis Persona
qui n'est pas venu) retire l'équipement réel de la bande et n'en garde que le rappel (`Warrior.EquipmentAtDeparture`) ; un
groupe d'Hommes de main anéanti reste aussi, Mort, avec son dernier effectif (`InjuryService.RemoveDeadFigures`). Les
guerriers supprimés avant la 1.6 ne reviennent pas.

**Format d'échange (v2 lot 0, branche `feature/exchange-format`, 2026-11-15)** : socle du partage par fichier, du QR et du
lobby (voir ROADMAP.md § V2), Core seulement, pas d'UI. `Core/Exchange/` : `ExchangePackage` (JSON : lignes du catalogue +
bandes jouées, photos à côté), `ExchangeService` (`ExportWarbandsAsync`/`ExportCatalogAsync` → `PreviewAsync` → `ImportAsync`
avec `ImportDecisions`), `ExchangeArchive` (.zip `.mordheim` = `package.json` + `photos/` ; texte compact `MLX1:` zlib+base64url
pour le QR). Décisions de l'utilisateur : archive .zip ; contenu officiel référencé **et** embarqué en secours (créé s'il
manque chez le destinataire ; option `EmbedOfficialContent: false` pour le QR) ; identité partagée. Une ligne du catalogue y
est désignée par sa clé, jamais par son Id : `o:<OfficialId>` (Officiel/Modifié) ou `s:<GUID>` (Personnalisé). Le GUID d'une
entrée Personnalisée ou d'une bande vit dans **`ShareIdentityEntity`** (table, Id local, GUID), attribué au premier export et
gardé par qui importe - **pas** dans une colonne des entités : les `SaveXxxAsync` réécrivent la ligne entière depuis le
modèle et l'effaçaient (essayé, deux tests l'ont montré). Import : Officiel présent = version locale ; Modifié/Personnalisé
identique = réutilisé, différent = conflit (garder la sienne par défaut, `TakeIncoming`) ; bande déjà présente = nouvelle
copie par défaut ou `Replace` ; référence introuvable = import refusé (`MissingReferences`), tout en une transaction.
Parcours générique : catalogue par `OfficialContentSchema` (d'où `AppDatabase.ContentSnapshot` passé `internal`), parties
jouées par `Exchange/PlayedDataSchema` - **toute nouvelle table rattachée à une bande/un guerrier ou colonne de référence
au catalogue s'y déclare** (garde-fou `ExchangeServiceTests.PlayedSchema_CoversEveryIdColumn`). `ImagePath` du catalogue et
`CampaignId` ne voyagent pas. La sauvegarde complète (lot 1) n'utilise pas ce format : copie de la base + photos (décision).

**Sauvegarde et restauration (v2 lot 1, branche `feature/backup-restore`, 2026-11-15)** : carte « Sauvegarde » des Paramètres.
`Core/Services/BackupService` : archive `.mordheimbackup` = `manifest.json` (version de l'appli, date, nombre de bandes, réglages
`app_lang`/`app_theme`/`app_palette` - pas les repères accueil/nouveautés/visites, propres à l'appareil) + `database.db3`
(`AppDatabase.CopyToAsync`, `VACUUM INTO`) + `warrior-photos/`. Restauration **en place, connexion ouverte** :
`AppDatabase.RestoreFromAsync` copie la base par l'API de sauvegarde SQLite (`SQLiteConnection.Backup`) puis rejoue la préparation
du lancement (tables, synchro officielle si l'empreinte diffère, réparations) ; les écrans se rechargent via `DataVersion`, le
message demande quand même un redémarrage (réglages, écrans ouverts), comme la réinitialisation. Avant chaque restauration, copie
de secours des données remplacées (`restore-undo.mordheimbackup` dans les données de l'appli, une seule), que « Annuler » remet
en place puis supprime. Sauvegarde d'une version plus récente de l'appli refusée. Export par « Enregistrer sous… » (`FileSaver`) :
sous Android il écrit le fichier mais renvoie « Unable to resolve absolute path » pour Téléchargements - compté comme réussi.
Sauvegarde Google d'Android (déjà active, `allowBackup`) : `Platforms/Android/Resources/xml/backup_rules.xml` +
`data_extraction_rules.xml` excluent les photos (plafond de 25 Mo, au-delà Google ne sauvegarde plus rien) et la copie de
secours ; le transfert d'appareil à appareil garde les photos. Vérifié avec le transport local (`bmgr`).

**Partage par fichier (v2 lot 2, branche `feature/share-file`, 2026-11-15)** : choix de l'utilisateur - partager depuis la fiche de
bande (en-tête) et la barre de chaque section du Codex (`BaseViewModel.ShareCatalogEntryAsync`), par la feuille de partage du
système (`Services/ExchangeFiles.ShareAsync`, fichier `.mordheim` dans le cache) ; recevoir par le bouton Importer de la liste des
bandes, « Ouvrir avec »/« Partager vers » sous Android (filtres d'Intent VIEW/SEND sur `application/octet-stream`, les applis ne
connaissent pas l'extension) et double-clic sous Windows (association dans `Package.appxmanifest`, appli installée seulement).
Écran d'import = maquette « Importer un fichier reçu », variante A (`Features/Exchange/ImportPreviewForm`, page plein écran) :
une carte par bande (déjà présente : Remplacer pré-coché / Ajouter une copie), une pour les nouveautés du Codex, une par conflit
(Reçue / La vôtre par champ, Garder la mienne pré-coché) ; libellés de champs partagés avec « Versions à départager »
(`ContentFieldText`). Fichier sans rien de nouveau : simple message, pas d'écran vide. Constats de recette Android, corrigés :
**`MainActivity` en `LaunchMode.SingleTask`** (en SingleTop, l'appli qui envoie lançait une seconde activité = seconde fenêtre
MAUI sur la même base, et `Shell.Current` levait une exception) ; un fichier reçu ramène à la liste **sauf** si un formulaire ou
un dialog est ouvert (jamais fermer une Fin de partie en cours), et l'écran d'import ne s'ouvre qu'une fois la liste affichée
(sinon plantage de Shell) ; les sections du Codex autres que Bandes, chargées une seule fois, se rechargent après un import qui
touche le Codex (`CatalogImportedMessage`). Windows : instance unique (`AppInstance.FindOrRegisterForKey` dans `App.xaml.cs`,
un second lancement confie son fichier à la première instance et s'arrête).

**QR codes (v2 lot 3, branche `feature/qr-code`, 2026-11-15)** : bibliothèque ZXing.Net.Maui.Controls (`UseBarcodeReader`). Le
bouton Partager (fiche, Codex) propose « Fichier / QR code » (`BaseViewModel.ShareAsync`) ; le bouton Importer de la liste propose
« Choisir un fichier / Scanner un QR code » sous Android, fichier seul sous Windows (pas de webcam, décision 1.3 : le `.mordheim`
y tient lieu de QR). Décisions de l'utilisateur (« bande et Codex mais séparés », « les deux ») : le QR d'une bande ne contient
**que la bande** (`ExchangeExportOptions.QrWarband`, `IncludeReferencedCatalog: false`) - ses entrées Personnalisées/Modifiées se
partagent par leur propre QR, sinon l'import le dit (`ImportMissingCustom`) ; le QR d'une entrée du Codex
(`ExchangeExportOptions.QrCatalog`) désigne l'officiel par son id ; au-delà de `ExchangeQrCodes.CharactersPerCode` (1 200) le
texte est **découpé en plusieurs QR** (`MLQ1:<lot>:<n°>/<total>:…`, au plus 10, sinon « partagez le fichier »), lus dans
n'importe quel ordre (`ExchangeQrCodes.Collector`). Après le scan, même écran d'import que pour un fichier (décision). Dialog
`Features/Exchange/QrCodeDialog` (QR noir sur blanc quel que soit le thème, Précédent/Suivant), page `QrScanForm` (caméra,
« QR 1/3 lu », repli « Choisir un fichier »). Recette Android : QR affichés puis décodés depuis les captures par ZXing
(réassemblage dans le désordre vérifié) ; la page de scan et la demande d'accès à la caméra fonctionnent, mais le scan réel n'a
pas pu être fait sur l'émulateur (caméra virtuelle, QR hors champ).

**Partie connectée (v2 lot 4a, branche `feature/lobby`, 2026-11-15)** : maquette « Partie connectée » (claude.ai), variantes **1A**
(« Lancer la partie » de la fiche demande Partie seule / Partie connectée ; rejoindre = bouton Wi-Fi de la liste des bandes) et
**3A** (onglet « Adversaires » de la fiche pendant la partie). Réseau local seulement, sans serveur (décision ; en 4G seule les
téléphones ne se joignent pas, la parade est le point d'accès d'un téléphone, expliquée par l'appli). `Core/Lobby/` :
`LobbyHost` (TCP, jusqu'à 4 joueurs, code exigé, diffuse l'état complet à chaque changement), `LobbyClient`, `LobbyProtocol`
(JSON précédé de sa longueur, version de protocole), `LobbyDiscovery` (annonce UDP par seconde sur le port 47821 ; Android
exige un verrou multicast, `Services/NetworkLocks`), `LobbyAddress` (QR `MLL1:<ip>:<port>:<code>`, code de 6 caractères sans
ambiguïté, réseaux privés seulement). Rejoindre : parties trouvées sur le réseau, QR (Android), ou « Saisir le code », qui accepte
aussi l'adresse complète (Wi-Fi qui bloque la diffusion). Chaque joueur envoie le paquet d'échange de sa bande (sans photos) ;
les bandes adverses **ne vont jamais dans la base du joueur** (décision) : `OpponentRosterLoader` les importe dans une base
temporaire par adversaire (copie de la seed.db3) et les relit avec les services habituels, `Features/Lobby/OpponentWarbandPage`
les affiche en lecture seule ; effacées en quittant. `Services/LobbySession` (singleton) tient la partie ; les fiches l'écoutent par
`WeakReferenceMessenger` (`LobbyChangedMessage`/`LobbyEndedMessage`), pas par événement, pour ne pas garder les anciennes fiches
en mémoire. Lancement : l'hôte « Commencer » → chacun passe par « Avant la partie » (l'invité est amené sur sa fiche,
`TakePendingStart`). La partie connectée se termine quand la Fin de partie de la bande est faite (`LocalGameStarted` : avant
« Avant la partie » validé, un rechargement de fiche n'est pas une fin - défaut trouvé en recette), par « Quitter la partie »,
ou quand l'hôte la ferme (message chez les invités) ; depuis la reprise des coupures, voir le paragraphe « résiliente ». Recette Android avec un second joueur simulé sur le PC (programme de test
sur Core.Lobby, l'émulateur étant isolé : redirection `adb forward`) ; découverte UDP et Windows non testés.

**Fin de partie connectée (v2 lot 4b, branche `feature/connected-eog`, 2026-11-16)** : maquette « Fin de partie connectée »,
variante **A** (captif négocié dans la ligne du jet 61). Messages entre joueurs relayés par l'hôte (`LobbyEvent`,
`ILobbyConnection.SendEventAsync`/`EventReceived`, à un joueur ou à tous). Captifs : `Core/Lobby/CaptureLedger` (un registre par
appareil, mêmes messages des deux côtés, expéditeur vérifié ; `CaptureLedgerTests`) - le propriétaire déclare son Héros capturé
(61 confirmé + capteur choisi, auto s'il n'y a qu'un adversaire), le capteur propose une rançon depuis Prisonniers ennemis, le
propriétaire paie ou refuse sous le jet 61, le capteur choisit ensuite le sort (sans la rançon, `CapturedEnemyEntry(allowRansom:
false)`) ; Suivant bloqué tant que rien n'est tranché, « Décider à la table » repasse à la saisie habituelle des deux côtés (un
joueur qui part = ses échanges en cours passent à la table). Sous-jets (Blessures multiples) restent en saisie manuelle.
Résultat : le premier vainqueur choisi est proposé à tous (`LobbySession.GameResult`), modifiable, jamais écrasé une fois touché.
« Une Poignée d'Or » ne propose la corruption que des personnages qu'un adversaire aligne (`OpponentRosterFacts`, lu dans son
paquet sans l'importer, par clé officielle - une entrée Personnalisée n'est pas reconnue), « chez Marc ». Aide des Dramatis
Personae : valeur de bande adverse pré-remplie (la plus haute). Les groupes Résultat, Blessures et Mercenaires voient la partie
par `IConnectedGame` (`LobbyConnectedGame` dans l'appli) ; rien ne change hors partie connectée. Recette Android avec le joueur PC piloté par fichier de
commandes (résultat reçu/envoyé, rançon payée, refusée puis vendu, à la table, Poignée d'Or ciblée, Historique et trésorerie),
puis à 3 joueurs (deux joueurs PC : choix du capteur, changement de capteur retiré chez l'ancien) avec une bande importée
portant Bertha (aide pré-remplie à 368, jet 3+) ; Windows rejoint aussi la partie du joueur PC (résultat, rançon payée des deux
côtés). « Annuler la partie » (⊘ de la fiche à côté de « Fin de partie », `WarbandDetailViewModel.CancelGame`) lève
`GameInProgress` sans rien enregistrer et quitte la partie connectée : avant lui, une bande lancée puis abandonnée restait
« en partie » jusqu'à une Fin de partie complète, et n'était plus proposée pour rejoindre une partie connectée.

**Partie connectée résiliente (jalon `jalon/partie-resiliente`, 2026-12-27)** : décisions 1 à 20 de la spec. Protocole
version 3, chiffré (`LobbyCipher`, `LobbyLink`) : une 2.0 et cette version ne jouent pas ensemble. **Coupure** : signal de
présence (`LobbyTimings`, 45 s de silence = déconnecté), l'invité retente seul, l'hôte garde sa place sans limite de temps, y
compris en salle d'attente ; les messages non reçus attendent dans `LobbyOutbox` (numérotés, accusés). Un départ est définitif et
confirmé par l'hôte avant la fermeture (un message suivi d'une fermeture de connexion se perd sinon). **Appli tuée** :
`LobbyRejoinTicket` en préférences + registre des captifs (`CaptureLedgerStore`) → « Reprendre » dans la liste des bandes
(`LobbyResume` : ne dépend pas de « en partie » ; l'hôte dit au retour s'il a commencé, `Point` = salle d'attente, « Avant la
partie » ou partie). Le ticket est oublié à la Fin de partie enregistrée, au départ, à un refus, ou quand la base est remplacée
(Paramètres) ; hôte injoignable = gardé (« Réessayer » / « Continuer sans la partie connectée »). **Hôte qui finit d'abord** : la partie reste ouverte tant qu'un invité y est (`LobbyPresence.HostClosesByItself`).
**Échanges** : `Services/ExchangePromptHost` ouvre `ExchangePromptDialog` par-dessus l'étape en cours, un à la fois par ordre
d'arrivée, « Plus tard » laisse une puce. Android : service au premier plan `ConnectedGameService` (notification ; déclaration
Google Play faite par l'utilisateur). Règles testées dans `Tests/Lobby/`.
**Recette à deux appareils (2026-12-28, téléphone + PC)** : l'hôte peut revenir avec une autre adresse → `LobbyHostFinder` écoute ses
annonces pendant une coupure ou une reprise ; connexion ouverte **depuis l'adresse du réseau de l'hôte** (`LobbyAddress.LocalAddressFor`),
sinon Windows passe par un VPN actif et s'y tient ; hôte qui refuse la connexion 30 s sans s'annoncer = partie fermée (appareil éteint ou
pare-feu muet : « Reconnexion… » reste, puis au bout de 2 min « Continuer sans » dans le bandeau, `LobbyPresence.HostUnanswered`) ; vainqueurs déclarés gardés avec le ticket (`GameResultBoard`). Hôte en veille : vérifié 6 min.
**Finitions (branche `fix/partie-connectee-finitions`, 2026-12-28)** : une fin de partie décidée par l'hôte est gardée par `LobbySession`
jusqu'à ce que la fiche la dise (`TakeCloseNotice`). Hôte qui réinitialise ou restaure ses données : champ à part `HostDataReplaced`,
jamais une nouvelle valeur envoyée de `LobbyCloseReason`, illisible pour une version installée. Un départ s'annonce en arrière-plan
au-delà de 0,5 s. Échange passé à la table après son étape : rappelé à Terminer. Bandeau de présence figé pendant une visite guidée.

**Ennemis hors de combat (branche `feature/compteur-hors-de-combat`, 2026-12-27)** : maquette « Compteur d'ennemis hors de
combat » (claude.ai), version **B** : pendant une partie, l'en-tête de la carte d'un Héros montre − ☠ n + **à la place du
crayon**. `Core/Rules/EnemiesOutOfActionRules` dit qui a un compteur (Héros actif qui gagne de l'XP) ; +1 chacun dans
`ExperiencePrefill`. `Warrior.EnemiesOutOfAction` n'est remis à zéro qu'au début de partie : hors partie, ne pas le lire
directement. Créé seulement s'il s'affiche (`WarriorRow.EnemiesCounter`, liste de zéro ou un élément).
Présenté par une visite d'une étape à la première partie lancée (`WarbandDetailViewModel.GameStarted`).

**Rappel « Soutenir le projet » (branche `feature/support-reminder`, 2026-11-20)** : décision de l'utilisateur (le
multijoueur reste gratuit, pas de fonction payante : contenu Games Workshop). Petite fenêtre `SupportReminderDialog` sur la
fiche juste après une Fin de partie enregistrée, la 3e d'abord ; « Plus tard » (ou ✕) redemande 10 Fins de partie plus loin,
« Offrir un café » (lien Buy Me a Coffee, `SupportReminderService.SupportUri`, aussi celui de la carte des Paramètres) ou
« Ne plus demander » l'arrêtent. Règle dans `Core/Services/SupportReminder` (`SupportReminderTests`), état en préférences
(`support_games`/`support_next`/`support_stopped`, propre à l'appareil, hors sauvegarde), jamais en mode E2E.

**v2 rebasée sur la 1.6 (branche `v2`, 2026-12-02)** : croisements traités au rebase - le format d'échange transporte les
colonnes 1.6 d'un guerrier (`AddictedToEquipmentItemId`, `ExtraMagicSchoolId`, `GainedSpecialRuleIds` en liste de références,
`PlayedTable.ListReferences`), mais pas les objets pris pour la partie en cours (`PlayedDataSchema.NotTransported` :
`GameItemUseEntity`) ; en partie connectée, les valeurs des bandes adverses pré-remplissent les champs « Adversaires » du
début de partie (outsider et aide des Dramatis Personae, `LobbySession.OpponentRatings`) ; un Dramatis Persona mort ou
parti (Mention honorable) n'est plus proposé pour « Une Poignée d'Or » (`OpponentRosterFacts`) ; « Rejoindre une partie »
ne propose pas les bandes archivées ; « Annuler la partie » vide les objets pris pour la partie. Corrigé à la recette : « Revoir
l'accueil » (Paramètres) s'affiche en modale par-dessus le Shell - remplacer la page de la fenêtre puis y remettre le même
`AppShell` faisait planter l'ouverture d'une bande sous Android (`ShellItemRendererBase.CreateFragmentForPage`).

**Clean Code / SOLID (plan `CLEAN_CODE_PLAN.md` de la branche `claude/loving-euler-0e1avt`, appliqué le 2026-12-02 sur
`v2`)** : lot 1 - les 10 services Core de la Fin de partie ont leur interface (`IInjuryService`, `IAdvancementService`…),
sont enregistrés dans `MauiProgram` et arrivent dans l'assistant de Fin de partie par un objet paramètre `PostBattleServices`
(`InjuryService` reçoit la langue par appel) ; lot 2 - `ILibraryReader`/`ILibraryWriter` (`ILibraryService` = les deux),
les écrans qui ne font que lire reçoivent `ILibraryReader` ; lot 3 - `Func<OnboardingPage>` injecté dans les Paramètres, les
autres localisateurs (`BaseViewModel.Loading`, partage du Codex, `WarbandEditForm`) commentés comme exceptions ; lot 4 -
`AppDatabase` découpé en `partial` (`.Schema`, `.Repairs`, `.Seed`) - phase B (seeder à part) non faite, code sans test
direct ; lot 5 - `WarbandEditDialogViewModel` découpé en `partial` par étape (`.General`, `.Recruitment`, `.Outfit`,
`.Names`, `.Recap`) plutôt qu'en classes d'étape, pour ne pas toucher au XAML ; lot 6 - la trésorerie de la Fin de partie
est une règle Core testée (`Rules/PostBattleTreasury`, `PostBattleTreasuryTests`, mutée par Stryker), et la Fin de partie est découpée en
ViewModels d'étape (lot 6 terminé, 2026-12-25 ; spec, « Fin de partie en ViewModels d'étape »).

**Fin de partie, où est quoi** (`MordheimLedgerApp.Presentation/EndOfGame/`) : `EndOfGameWizardViewModel` mène d'une étape à
l'autre (`WizardSteps`) et enregistre à Terminer ; `EndOfGameLoader` lit la bande et le Codex ; `EndOfGameRoster` tient les
guerriers pour les groupes ; `Steps/` a un groupe par sujet (Result, Injury, Advance, Exploration, Trading, Mercenary,
Recruitment, Recap + `StepsViewModel`). `EndOfGameSession.Draft(stade)` recalcule la bande projetée (le **brouillon**) depuis les
décisions des groupes (`IDraftContributor`), jamais gardée en champ. La page `EndOfGamePage` ne fait que se lier à l'assistant,
ses dialogs passent par `IEndOfGameDialogs`. **Règle : une étape = son groupe dans Presentation (décisions, contribution au
brouillon, `SaveStep`), jamais dans la page.** Tests : groupes dans `Tests/Presentation`, base = brouillon final dans
`EndOfGameSaveTests*` (dont deux parties complètes jouées par l'assistant, Historique compris), mutation avec
`stryker-presentation.json`.

**Tests de mutation (Stryker.NET 5.1, 2026-11-11)** : `MordheimLedgerApp.Tests/stryker-config.json` mute les 5 services de la Fin de partie + `InjuryCatalogLookup` (95,38 %, les survivants restants sont équivalents). Local : `dotnet tool install -g dotnet-stryker` puis `dotnet stryker` depuis `MordheimLedgerApp.Tests` (~30 min ; `--since:master` pour les seuls fichiers modifiés), rapport dans `StrykerOutput/` (ignoré par git). CI : job « Mutation (Stryker) » de `.github/workflows/ci.yml` sur chaque PR, après les tests, en `--since` sur la branche cible, résumé markdown dans la page du check + rapport HTML en artefact ; casse sous 80 %. Presentation a son job, « Mutation (Presentation, …) » (`stryker-presentation.json`), en trois parts : guerriers, commerce, reste ; un motif ajouté au `mutate` de ce fichier s'ajoute aussi à la part « reste ». `coverage-analysis: off` (la capture de couverture rate l'async : faux « NoCoverage »). Les fichiers de requêtes sqlite-net (`AppDatabase*.cs`, `LibraryService`, `WarbandService`, `TranslationResolver`) portent `// Stryker disable all` : un mutant dans un arbre d'expression fait échouer le seed (« Cannot compile: Conditional ») et donne des scores faux. Service ajouté au mutate = l'ajouter aussi au `test-case-filter`.

**Tests de bout en bout (branche `feature/e2e-tests`, 2026-11-12)** : `MordheimLedgerApp.UITests` (xUnit + Appium.WebDriver, pilote UiAutomator2), en local seulement (choix de l'utilisateur, pas dans la CI) et ignorés sans `MORDHEIM_E2E=1` - mode d'emploi dans son `README.md`. Chaque test part d'une installation neuve (données effacées) avec les visites guidées coupées par l'extra d'Intent `mordheim_e2e` (`Services/E2EMode`, lu dans `MainActivity`). Repérage par `AutomationId` (exposé par MAUI comme identifiant de ressource Android, indépendant de la langue) : boutons du gabarit de formulaire, accueil, liste, assistant, ✓ des sélecteurs du Codex, lancement de partie, Historique, dés d'Exploration, et `AutoRollButton` sur les 39 boutons de dé. **L'APK doit embarquer ses assemblies** (`-p:EmbedAssembliesIntoApk=true`) : en Debug, le Fast Deployment les range dans les données de l'appli, que chaque test efface (crash « No assemblies found »). Scénarios : création d'une bande, partie complète sur la bande d'exemple (~2 min).

**Constats de recette (branche `feature/recette-fixes`, 2026-11-11)** : un groupe d'Hommes de main ne reçoit plus de puce de blessure (`InjuryService.RemoveDeadFigures` : la table D6 ne laisse rien de durable) ; le sélecteur de compétences d'une progression exclut celles déjà acquises ou choisies sur un autre jet (`SkillViewModel.ExcludedSkillIds`) ; réserve : un apport fusionne avec une ligne identique déjà en réserve (`PostBattleTradingService.ApplyReserveAsync`) ; Historique : phrases terminées par un point (`Core/Rules/HistoryText`), date dans la langue de l'appli (`LocalizedDateConverter`, `LocalizationService.Culture` - un `StringFormat` de binding suit la culture de l'appareil) ; tuile d'équipement « 3 × 5 CO » pour un groupe (`EquipmentItemRow.UnitCount`) ; valeur projetée du récap avec les guerriers Indisponibles ; « Choix requis » (`EndOfGameChoiceRequired`) pour les choix sans dé. Les anciennes puces « Perdu » des groupes déjà joués ne sont pas nettoyées.

**Perf de navigation (branche `feature/navigation-perf`, 2026-11-03)** : mesuré sur Android (Release), la fiche de
bande passait ~4,9 s à construire des vues jamais affichées. Règles retenues : un composant ne crée pas ses éléments
optionnels tant qu'ils ne servent pas (`LazyIconButton` pour les boutons ⇄/✕/« + » des puces, image de fond de
`FaIconButtonView`, `StatRowView` construit en code sa seule variante lecture **ou** édition) ; les lectures + mapping
du catalogue d'un écran passent par `Task.Run` (`WarbandDetailViewModel.LoadRosterAsync`,
`EndOfGameLoader.LoadAsync`), seules les affectations restent sur le thread UI ; l'instantané
JSON des dialogs (`DialogSnapshot`) est préchauffé au démarrage ; un écran rappelé à chaque retour ne relit que si
`ILibraryService.DataVersion` a changé (section Bandes du Codex).

**Navigation** : pages Shell séparées (`Shell.GoToAsync`) pour la navigation entre écrans — pas
d'accordéon façon `CampaignPage` de DmTools pour `WarbandListPage` (essayé le 2026-08-04 avec un
système de favoris à 2 groupes "Favoris"/"My Warbands", finalement abandonné le même jour : pas assez
de valeur pour la complexité ajoutée). La liste reste plate (`ObservableCollection<WarbandRow>`, pas
de groupes/imbrication), mais garde le style "Chapitre" (`SessionTemplate`) de DmTools plutôt que
celui de "Scène" pour chaque ligne : pas de card bordée, simple trait de séparation
(`ChapterDividerStyle`), padding `AppChapterRowPadding`, titre en italique — seule la zone "Jouer" en
bout de ligne (largeur fixe façon `Launch` de `SceneTemplate`) est reprise du niveau Scène, aux côtés
du split sélection (corps de ligne) / ouverture (zone "Jouer") de `SceneTemplate`. Comme
`CategoryListPage` de DmTools, les
pages "détail" poussées via une route masquent la barre de navigation native
(`Shell.NavBarIsVisible="False"` + `Shell.BackButtonBehavior IsVisible="False"`) et affichent leur
propre en-tête via le composant `Components/DetailPageHeader/DetailPageHeaderView` (Title +
BackCommand) — le rendu natif de la barre/flèche retour diverge trop entre plateformes (surtout
Windows) pour rester cohérent avec le reste du thème.

**Roster de `WarbandDetailPage`** : conçu d'après une vraie feuille de bande papier ("Feuille de
Bande Mordheim v3.4" + fiches Héros/Hommes de main originales 1999, fournies par l'utilisateur) plutôt
que deviné :
- Guerriers groupés Héros/Hommes de main (dépliable/repliable, `HeroesExpanded`/`HenchmenExpanded`),
  le nom du rôle (`WarriorRow.RoleName`, résolu depuis `WarriorArchetype.Name`) affiché à la place
  d'un simple badge "Hero"/"Henchman".
- Pas de coût en or affiché sur la carte guerrier : absent de la fiche officielle (qui ne le montre
  qu'au recrutement et dans le calcul de Valeur de Bande), retiré pour coller à l'original.
- `Components/ExperienceTrack/ExperienceTrackView` : piste de cases à cocher fixe (comme sur papier —
  toutes les cases sont dessinées d'avance, remplies ou non), avec des cases-paliers à bordure dorée
  plus épaisse — **purement un repère visuel copié de la fiche, pas une règle que l'app interprète**.
  L'espacement n'est pas régulier : Héros = paliers d'écart 1/2/3 (×4 chacun) puis 4/5/6 (×3 chacun)
  → 90 cases ; Hommes de main = écart qui augmente de 1 à chaque palier (2, 5, 9, 14, 20...). Voir le
  code (`HeroMilestones`/`HenchmanMilestones`) pour la formule exacte.
- `WarriorArchetype.StartingExperience` : XP de départ d'un type de guerrier (ex. un Capitaine
  Chasseur de Sorcières démarre à 20 XP, déjà reflété dans son profil) — copié sur le `Warrior` par
  `ToWarrior()` au recrutement, à renseigner par archétype (0 par défaut, correct pour la plupart des
  types génériques).

**Refonte carte guerrier (2026-08-16)** : trois correctifs sur `WarbandDetailPage`.
- `StatRowView` en lecture seule affiche maintenant une vraie grille tabulaire (filet horizontal sous
  les abréviations + filets verticaux entre colonnes, valeurs en gras) — comparé à 3 pistes visuelles,
  celle-ci retenue. Le mode édition (Entry) n'est pas concerné.
- Puces de la carte guerrier (Règles spéciales/Blessures/Sorts/Mutations/Monture) migrées vers le
  composant partagé `ChipListView` (déjà utilisé côté Bibliothèque, header+FlexLayout+chip en un seul
  tag) au lieu d'un `FlexLayout`+`DataTemplate`+`Border` dupliqué à la main par section. Équipement et
  Compétences (icône par item - catégorie d'équipement/de compétence) restent dans un `FlexLayout`
  manuel **mais réutilisent `ChipView`** (la puce elle-même, sans le header/`FlexLayout` que
  `ChipListView` embarque) à l'intérieur : `IconGlyph="{Binding Item.Category, Converter=
  {StaticResource EquipmentCategoryIconConverter}}"` fonctionne tel quel car le contexte du
  `DataTemplate` est déjà l'item porté (`WarriorEquipment`/`WarriorSkill`) - même motif exact que
  `WarbandEditDialogViewModel`'s Equipment step (`EquipmentPick`/`ChipView` avec le même converter). Pas
  besoin d'étendre `ChipListView` avec un converter dynamique - fausse piste explorée puis abandonnée,
  `ChipListView.IconGlyph` reste un simple glyphe fixe pour toute la liste, adapté aux 5 autres puces
  (une seule icône par notion) mais pas à Équipement/Compétences. A nécessité d'ajouter un passe-plat
  `Name` sur `WarriorInjury`/`WarriorSpell`/`WarriorMutation`/`WarriorSkill` (`=> Item.Name`) et
  `WarriorEquipment` (`=> NameDisplay`) - `ChipView` lie son Label directement sur `Name`.
  `ChipListView`/`ChipItemView` ont chacun gagné un `HeaderFontSize` bindable (défauts 14/12 -
  comportement inchangé pour les ~15 usages existants côté Bibliothèque qui ne le précisent pas) et
  `ChipListView` un `HeaderTextColor` (défaut null, appliqué seulement si renseigné via un
  `DataTrigger`) pour que les headers de la carte guerrier soient homogènes entre eux (10/AppTextMuted
  partout, y compris Équipement/Compétences qui gardaient déjà ce style en dur).
- Tap sur une puce de la carte guerrier ouvre le même dialog récap en lecture seule complet que la
  Bibliothèque/le recrutement (`XxxDetailDialog`/`XxxDetailDialogViewModel` par type - Équipement/
  Compétence/Sort/Mutation/Blessure/Règle spéciale/Monture), pas le popup générique `ChipDetailDialog`
  (Nom+Description seuls, gardé pour son usage d'origine côté Bibliothèque). Précédent direct :
  `WarriorEditDialogViewModel.ShowEquipmentDetail`. Répète volontairement la même logique de
  résolution des restrictions (bandes/guerriers autorisés) déjà dupliquée 2-3 fois ailleurs
  (WarriorEditDialogViewModel/WarbandEditDialogViewModel/les `XxxViewModel.ShowDetails` de la
  Bibliothèque) plutôt que de la centraliser - pas demandé, hors périmètre de cette passe.
- **Bug trouvé en branchant ces dialogs** : `WarbandService.GetWarriorsAsync` résolvait chaque
  EquipmentItem/Skill/Mutation/Animal porté par un guerrier via un simple `FindAsync` + `ToModel
  (translations)` minimal - `SpecialRules`/`RestrictedToWarbandArchetypeIds`/
  `RestrictedToWarriorArchetypeIds` restaient donc vides pour tout guerrier déjà recruté (invisible
  jusqu'à ce que ces dialogs récap se mettent à les afficher). Corrigé en injectant `ILibraryService`
  dans `WarbandService` et en réutilisant ses méthodes déjà pleinement résolues
  (`GetEquipmentItemsAsync`/`GetSkillsAsync`/`GetMutationsAsync`/`GetAnimalsAsync`, chargées une fois
  par appel à `GetWarriorsAsync` plutôt qu'un `FindAsync` par ligne portée). Test de non-régression :
  `WarbandMutationTests.RecruitedWarrior_CarriedEquipment_HasSpecialRulesResolved`.
- `ExperienceTrackView` sur mobile : le nombre de cases par ligne (30 pour un Héros, comme sur la
  feuille imprimée en 3 lignes) reste fixe à dessein — ne pas le recalculer depuis la largeur
  disponible (essayé puis annulé, ça casse la mise en page "3 lignes" voulue). Cases de taille fixe
  (10px, 12px sur Desktop). **Dessinée par une seule `GraphicsView`** (`ExperienceTrackDrawable`,
  2026-09-24) plutôt qu'un `Border` natif par case : 90 `Border` par Héros, reconstruits 3 fois par
  carte, étaient le premier coût d'ouverture d'une fiche de bande - ne pas revenir à une vue par case.

**Tuiles du Codex + dialogs récap en lecture seule** (branche `feature/codex-tile-recap-ui`, 2 commits,
pas encore mergée sur `master`) : passe de polish sur les 8 onglets Codex (Bandes, Trading Post,
Compétences, Règles Spéciales, Mutations, Montures, Sorts, Blessures) + 3 grilles de tuiles annexes
(`EquipmentListView`, `WarriorArchetypeView`, `WarriorArchetypeSelectorView` — mêmes styles partagés,
mais sans bouton info/dialog récap, hors périmètre des 8 types catalogués).
- Tuiles carrées à taille fixe (130×130, `CodexTileFrameStyle` — `ResponsiveGridSpanBehavior` est posé
  tel quel par fichier, sans `TileWidth` explicite, et retombe donc sur son défaut de classe (140) pour
  le calcul du nombre de colonnes ; **pas** centralisé en constante malgré la tentation, décision
  explicite après essai : cf. règles de collaboration ci-dessous), nom enroulé sur 3 lignes
  (`CodexTileNameLabelStyle`) plutôt que tronqué à 1 (`TruncatedLabelStyle`, toujours utilisé tel quel par
  `WarbandListPage` et `MagicSchoolView` — liste à plat, pas une grille de tuiles, hors périmètre).
  Icône+nom(+ligne secondaire) centrés en groupe compact (`VerticalStackLayout`) plutôt qu'en lignes de
  `Grid` élastiques — l'ancienne disposition en lignes laissait l'icône flotter loin du nom. Icône à
  taille fixe (26px tuiles simples, 20px si ligne secondaire) au lieu de `Padding` élastique qui la
  laissait gonfler pour remplir la tuile.
- Icône de tuile par `EquipmentCategory` pour la Place du Marché (`EquipmentItemRow.CategoryIcon`/
  `CategoryIconFont`) plutôt qu'un glyphe "Coins" unique pour tout le catalogue, peu pertinent pour une
  arme/armure.
- Ligne d'info secondaire (`CodexTileSecondaryLabelStyle`) : Trading Post affiche coût+rareté, Sorts
  affiche jet+difficulté — abréviations en toutes lettres (`LibGoldCrownsAbbr` = "CO"/"GC",
  `LibRollAbbr` = "Jet"/"Roll", `LibDifficultyAbbr` = "Diff.") plutôt qu'une icône, trop peu distinguable
  à la taille d'une tuile (testé puis abandonné).
- Bouton info (cercle fantôme, coin haut-droit) sur les 8 types catalogués, ouvrant un nouveau dialog
  récap en lecture seule par type (`Features/Library/*/CreateEdit/XxxDetailDialog.xaml(.cs)` +
  `XxxDetailDialogViewModel.cs`) qui reprend le layout de son dialog Edit mais en `Label` plutôt
  qu'`Entry`/`Editor`/`Picker` ("plus mignon" que des champs désactivés) — sans l'icône du dialog Edit
  (retirée sur demande explicite, readonly uniquement). Base commune `Components/Dialogs/
  ReadOnlyDialogViewModel.cs` (mirror de `ConfirmDialogViewModel`, juste un bouton Fermer).
- Chips (règles spéciales/écoles de magie/restrictions bande-guerrier) à l'intérieur de ces dialogs
  récap : tapotables, ouvrent un mini-popup partagé (`Components/Dialogs/ChipDetailDialog.xaml` +
  `ChipDetailDialogViewModel`) affichant juste Nom+Description de l'élément taponné — un seul dialog
  générique réutilisé par tous les types de chip plutôt qu'un par type.

En-têtes de groupe (les 8 onglets catalogués) resserrés via un style partagé
(`CodexGroupHeaderStyle` dans `Resources/Styles/Styles.xaml`) : taille réduite (`AppFontSizeBase` au
lieu d'`AppFontSizeSectionTitle`, repris par erreur du titre de page) et marge réduite, plus marges
resserrées sur le picker de section (`LibraryPage`) et le picker de catégorie de chaque onglet.
**Limite connue (WinUI)** : `CollectionView IsGrouped="True"` délègue le rendu du `GroupHeaderTemplate`
à un conteneur natif dont le padding/chrome autour du header n'est pas contrôlable depuis le `Label`
qu'on y place — `Margin`/`HeightRequest`/`VerticalTextAlignment` sur le Label n'ont aucun effet sur la
hauteur totale du header (testé et confirmé sans effet le 2026-08-07).

**Essayé puis abandonné** : un contrôle maison, `Components/CodexGroupedGrid/CodexGroupedGridView` (+
`ICodexGroup`, header inline + tuiles en `FlexLayout Wrap`, header épinglé au scroll via
`ScrollView.Scrolled`), avait été construit pour contourner la limite WinUI ci-dessus et généralisé aux
8 onglets Codex. **Revert complet vers le `CollectionView` natif** décidé par l'utilisateur : le contrôle
maison faisait perdre la flexibilité (sélection, virtualisation, comportements) qu'offre `CollectionView`
prête à l'emploi, pour un gain qui ne concernait que l'espacement du tout premier header de groupe. La
marge du tout premier header (`IsFirst` sur chaque `XxxGroup` + `DataTrigger` sur `CodexGroupHeaderStyle`)
reste donc sans effet visible (annulée par le padding natif non maîtrisable, cf. limite ci-dessus) -
`IsFirst` est toujours positionné correctement côté code, juste sans effet visuel avec `CollectionView`.

En attente/reporté (pas dans cette passe) :
- Espacement du premier header de groupe (`IsFirst`) — reporté, pas de solution retenue pour l'instant
  avec `CollectionView` natif.
- Regroupement de la liste à plat de Règles Spéciales (77 entrées, pas de groupe) — pas encore tranché.
- Icônes par objet (URIs du site FR de Mordheim) — encore en évaluation par l'utilisateur.

## Sources de contenu officiel (voir ROADMAP.md § Sources)

- Livre des Règles PDF fourni par l'utilisateur — **trop volumineux** pour l'outil Read (>100 Mo,
  y compris en ciblant des pages)
- Grande Librairie de Mordheim (FR, sites.google.com) — contenu principal en images sur le site,
  mais des PDF par bande plus réduits existent et sont probablement lisibles directement
- Broheim.net (EN) — terminologie officielle + règles core découpées en 3 parties plus petites
- Mordheimer.net (EN) — catalogue de bandes le plus complet, jusqu'à Grand Army 2a ; **seule source de
  référence retenue** pour vérifier/compléter les données (décision explicite de l'utilisateur -
  BSData/mordheim, utilisé ponctuellement comme piste de vérification croisée lors du 2e lot d'import,
  est abandonné, y compris pour la classification par Grade des bandes).

**Important** : les stats saisies à l'origine pour Reiklander Mercenaries (aujourd'hui dans
`Reiklanders.json` + `Data/SeedData/Equipment.json`, `OfficialContentSeed.cs` a été retiré, voir plus
bas) venaient de la mémoire générale du modèle, pas d'une extraction fiable d'une des sources
ci-dessus. À vérifier contre le livre de règles et corriger via l'UI (le flux Official → Modified
existe précisément pour ça) si un chiffre est faux.

**Import bande par bande (2e lot, terminé)** : l'utilisateur a fourni 13 fichiers texte (extraits FR
bruts GW/GLM, mise en page dégradée par l'extraction PDF→texte — colonnes de tableaux mélangées,
accents cassés sur certains fichiers) pour Kermesse du Chaos, Chasseurs de Trésors Nains, Culte des
Possédés, Horde Orque, Pillards Hommes-Bêtes, Répurgateurs, Skavens (Clan Eshin — confirmé par
l'équipement signature griffes de combat/lames suintantes/Magie du Rat Cornu, pas Pestilens), Sœurs de
Sigmar, Kislévites, Mercenaires Averlanders/Ostlanders/Morts-Vivants et Mercenaires Marienburgers/
Middenheimers/Reiklanders (un seul fichier pour les 3 variantes — même roster de base, règles
spéciales et trésorerie de départ différentes par ville). Les 13 bandes sont maintenant toutes
intégrées (15 bandes au total avec Reiklander + les 2 pilotes du premier lot). Méthode : croiser ces
textes avec mordheimer.net (EN) pour combler les trous de mise en page/vérifier les chiffres/compléter
les tables de sorts absentes du texte FR fourni (Prières de Sigmar pour Répurgateurs/Sœurs de Sigmar,
Magie du Rat Cornu pour Skavens — sections "Magie" vides à l'extraction) avant d'écrire chaque JSON,
bande par bande, comme pour le premier lot. Tout jeteur de sorts, quelle que soit la bande, réutilise
la même règle spéciale générique « Wizard »/« Sorcier » plutôt qu'une règle dédiée par bande —
l'affiliation à une école de magie passe uniquement par `WarbandSeedData.MagicSchools`/
`WarriorSeedData.IsSpellcaster` (voir ROADMAP.md § V1 pour le détail bande par bande et les limites
connues).

**Fait** : Reiklander a migré vers le pipeline JSON (`Reiklanders.json`). Les 3 variantes Mercenaires
(Reiklander/Middenheim/Marienburg) partagent un même roster de base (Capitaine/Champion/Jeune Loup/
Guerrier/Tireur/Bretteur, cf. mordheimer.net) mais divergent sur les règles spéciales : Reiklander a
"Discipline Militaire" (12ps au lieu de Chef 6ps, confirmé texte exact sur mordheimer.net) sur son
Capitaine + le bonus +1 CT des Tireurs cuit directement dans leur profil ; Middenheim démarre Capitaine/
Champion à Force 4 ; Marienburg démarre à 600 CO + a la règle "Négociants Fortunés" (bonus objets rares
+ budget recrutement).

**Fait (données communes centralisées)** : `Data/SeedData/SpecialRules.json`/`Equipment.json`/
`Mutations.json`/`Skills.json`/`MagicSchools.json` — un fichier par catalogue vraiment partagé (au lieu
d'un fichier "Common" fourre-tout), seedés en premier dans `AppDatabase.SeedOfficialContentAsync` avant
les 15 fichiers de bande. `OfficialContentSeed.cs` (l'ancien pool d'équipement commun écrit à la main,
`CoreEquipment`/`CoreEquipmentFr` par position de tableau) est **retiré**, entièrement absorbé par
`Equipment.json`. Un fichier de bande ne déclare plus que ce qui lui est vraiment propre ; pour une
règle/mutation/école commune (ex. "Leader"), il porte juste un stub `{name: {en, fr}}` **sans
description** — nécessaire pour que la ligne de jointure par guerrier/bande (`WarriorArchetype
SpecialRuleEntity` etc.) se crée quand même, la description venant du fichier commun via le cache
find-or-create déjà existant (`FindOrCreateSpecialRuleAsync`/`FindOrCreateMutationAsync`/
`FindOrCreateMagicSchoolAsync`, inchangés). **Attention si un futur import ajoute une règle/mutation/
école qu'on pense déjà commune** : vérifier si son nom anglais existe déjà dans `SpecialRules.json`/
`Mutations.json`/`MagicSchools.json` avant de la redéclarer en toutes lettres dans le fichier de bande —
sinon ça marche quand même (le texte du fichier de bande est juste silencieusement ignoré au profit du
fichier commun s'il seed après), mais autant utiliser le stub directement. `Equipment.json` n'a **pas**
de mécanisme de dédup à l'exécution (contrairement aux 3 autres) : c'est un fichier unique écrit à la
main sans doublon interne, et les fichiers de bande ne déclarent plus aucun des noms qu'il contient — ce
refactor a d'ailleurs corrigé 3 vrais doublons à coût différent qui existaient avant lui (Arc court,
Fléau, Livre Saint, chacun réparti sur 2-3 bandes avec des prix contradictoires) en les fusionnant en une
seule entrée, prix vérifié contre mordheimer.net. `Skills.json` seede pour la première fois les ~34
compétences core du livre (Combat/Tir/Érudition/Force/Vitesse) — l'onglet Compétences du Codex était vide
jusque-là ; les tableaux de compétences spéciales par bande restent en texte libre dans une
`SpecialRule`, pas de vraies entrées `Skill` (décision explicite, restriction par héros à traiter plus
tard).

**Fait (vérification croisée post-import)** : les 15 bandes ont été vérifiées une seconde fois contre
BSData/mordheim (dépôt GitHub communautaire au format BattleScribe, `.cat` par bande + `data.cat`
partagé) en croisant chaque divergence trouvée contre mordheimer.net pour trancher (seule source de
confiance retenue, sur demande explicite de l'utilisateur — BSData sert de piste à vérifier, pas de
vérité). Sur 14 signalements, seuls 4 étaient de vraies erreurs (corrigées : règle du Capitaine
Reiklander, rareté du Long Fusil du Hochland, tableau de compétences du Tueur de Troll nain, exclusion
Personæ Dramatis des Rancuniers) ; le reste était soit déjà correct (BSData incomplet/silencieux sur
l'objet, ex. Sanglier de guerre/Arme Obsidienne absents de leur dépôt), soit une confusion de leur part.

**Fait (suite)** : Kermesse du Chaos et Culte des Possédés intégrées. Mutation a reçu le même
mécanisme de restriction par bande qu'Équipement/Compétence/Monture
(`RestrictedToWarbandArchetypeIds` + `WarbandArchetypeMutationEntity`), utilisé pour la première fois
sur les Bénédictions de Nurgle de Kermesse (exclusives aux Impurs) en contraste avec le pool de
Mutations génériques du Culte des Possédés (non-restreint, partagé avec les Pillards Hommes-Bêtes à
venir). Les deux bandes ont chacune leur propre `MagicSchool` distincte (Rituels de Nurgle vs Rituels
du Chaos) bien que thématiquement proches — confirmé sur mordheimer.net, ne pas les fusionner. La
Roulotte de la Peste de Kermesse (véhicule à 4 profils combinés) reste hors périmètre V1. Horde Orque
intégrée ensuite (1re bande à peupler `Mounts` dans son JSON — Sanglier de guerre, restreint à cette
bande, avec ses propres SpecialRules "Charge Furieuse"/"Peau Épaisse" — **retiré depuis, voir la note
sur la fusion Animal/Equipment plus bas : c'est du contenu Blazing Saddles 1b, pas le roster core d'Orc
Mob**). Cette bande a aussi fait apparaître un cas non couvert par le modèle : le Mouvement des Squigs
des cavernes n'est pas une
caractéristique fixe (2D6ps à chaque déplacement, comme sur la fiche officielle et mordheimer.net) alors
que `WarriorArchetype.Movement`/`Warrior.Movement` sont des `int`. Décision avec l'utilisateur (plutôt que
d'improviser un 0 ou une moyenne) : ajout de `MovementOverride` (`string?`, nullable) sur `WarriorArchetype`
et `Warrior` + `MovementDisplay` (= `MovementOverride ?? Movement.ToString()`), copié à la volée
(`ToWarrior`) et affiché partout où le Mouvement apparaît (fiche guerrier, dialogs d'édition) — `Movement`
reste un `int` de repli, `MovementOverride` prend le dessus dès qu'il est renseigné. À réutiliser si
Skavens ou une autre bande à venir présente le même genre de caractéristique non-fixe.

**Limite connue (Équipement)** : pas de dédup find-or-create par nom pour `EquipmentItem` (contrairement
à SpecialRule/Mutation/MagicSchool) — donc impossible d'étendre la restriction d'un objet déjà seedé
par une autre bande dans un JSON importé plus tard. L'Arme Obsidienne et l'Armure du Chaos du Culte
des Possédés (censées être partagées par 6 bandes selon le livre de règles, dont les Pillards
Hommes-Bêtes) sont pour l'instant restreintes à la seule bande Culte des Possédés en attendant un vrai
mécanisme de partage multi-bandes pour l'Équipement — à généraliser si/quand ça bloque un futur import
(probablement aux Pillards Hommes-Bêtes). **Toujours vrai après le refactor ci-dessous** : le nouveau
mécanisme `RestrictedToWarbandNames` ne couvre que les 3 catalogues **communs** (Equipment.json/
Skills.json/Mutations.json), pas un objet déclaré dans le fichier propre à une bande (comme l'Arme
Obsidienne, déclarée dans `CultOfThePossessed.json`) — la même résolution différée pourrait s'étendre à
ce cas si besoin, pas fait faute de cas d'usage réel pour l'instant.

**Fait (branche `feature/detail-dialog-service`, 2026-08-16) — restrictions multi-bandes génériques +
fusion Animal dans Equipment** : en complétant les restrictions des montures (Cheval/Destrier réservés
aux bandes humaines, Chien de guerre à toutes sauf les Skavens), une première passe avait dupliqué
l'entrée dans chaque fichier de bande concerné (8 copies de Cheval/Destrier, 14 de Chien de guerre) car
`RestrictedToThisWarband: bool` ne sait exprimer qu'une seule bande par entrée — décision reprise après
coup par l'utilisateur ("on a de la duplication de partout, c'est pas bon") en faveur d'un vrai
mécanisme. Deux volets :
1. **Restriction multi-bandes dans l'import JSON** : nouveau champ optionnel `RestrictedToWarbandNames`
   (liste de noms de fichier, ex. `["Reiklanders", "Kislevites"]`) sur `EquipmentSeedData`/
   `SkillSeedData`/`MutationSeedData` (`WarbandSeedData.cs`), à côté de `RestrictedToThisWarband` qui
   reste pertinent pour une entrée propre à une seule bande. Comme les 6 catalogues communs seedent
   avant les 15 fichiers de bande (`AppDatabase.SeedOfficialContentAsync`), aucune `WarbandArchetypeId`
   n'existe encore au moment de lire ce champ — résolution différée via `_warbandArchetypeIdsByFileStem`
   (peuplé dans `SeedWarbandFromJsonAsync`) + `_pendingSharedRestrictions`
   (`PendingSharedRestriction`/`SharedRestrictionKind`), résolus en une passe finale après le dernier
   `SeedWarbandFromJsonAsync("Kislevites.json")`.
2. **Animal devient une catégorie d'`EquipmentItem`** (`EquipmentCategory.Animal`), sur demande explicite
   de l'utilisateur ("les animaux sont considérés comme équipement dans les règles ... on devrait faire
   en sorte que ce soit un héritier des équipements") : `Animal.cs`/`AnimalEntity.cs`/
   `WarbandArchetypeAnimalEntity.cs`/`AnimalSpecialRuleEntity.cs`/`AnimalSeedData`/`Animals.json`
   supprimés entièrement, `EquipmentItem`/`EquipmentItemEntity` gagnent les 9 champs de profil (nullable,
   seulement renseignés pour la catégorie Animal). `Warrior.Animal` est retypé `EquipmentItem?` (toujours
   un champ 0..1, pas une table de jointure). Toute l'UI dédiée (`Features/Library/Animals/*`,
   `AnimalPickerService`/`AnimalPickerNavigationService`, l'onglet Codex "Montures") est supprimée : les
   montures apparaissent désormais comme une catégorie filtrable dans l'onglet Trading Post existant.
   `IEquipmentPickerService.PickEquipmentAsync` gagne un paramètre optionnel `lockedCategory` (verrouille
   le picker sur une catégorie et désactive son bouton de changement) réutilisé par
   `WarriorEditDialogViewModel.SelectAnimal` pour ouvrir le même picker d'équipement que le reste,
   pré-filtré sur Animaux, plutôt qu'un picker dédié. Cheval/Destrier (8 bandes humaines) et Chien de
   guerre (toutes sauf Skavens, 14 bandes) rejoignent `Equipment.json` avec `restrictedToWarbandNames`.
   **Le Sanglier de guerre est retiré entièrement** plutôt que migré : vérifié sur mordheimer.net, c'est
   du contenu *Blazing Saddles* (Mordheim Annual 2002, Grade **1b**), pas le roster core d'Orc Mob
   (Grade **1a**, Town Cryer #6) — repéré par l'utilisateur, confirmé par la fiche mordheimer.net de
   l'objet ("WAR BOAR — Blazing Saddles (1b)") qui liste bien Cheval/Destrier/Chien de guerre comme
   `core`. Pas d'équivalent pour l'instant : aucune bande importée ne contient de contenu Blazing
   Saddles, donc rien à réintroduire ailleurs tant qu'un import futur ne l'exige pas explicitement.
   **Petit bug corrigé au passage** : `EquipmentItemViewModel.Edit()` recopiait l'`EquipmentItem`
   sélectionné dans une copie défensive sans les 9 champs de profil (Mouvement/CC/CT/F/E/PV/I/A/Cd) —
   la catégorie Animal ouvrait donc `EquipmentItemEditDialog` avec un profil vide alors que l'objet en
   base avait bien ses stats. Corrigé en complétant l'initialiseur de la copie.

**Fait (2026-08-16, même session) — helper d'édition Inclure/Exclure pour les restrictions par bande** :
signalé par l'utilisateur juste après le refactor ci-dessus - éditer une restriction "quasi-universelle"
(Chien de guerre : toutes les bandes sauf Skavens) dans `EquipmentItemEditDialog` affichait une douzaine
de chips à la fois, dialog ingérable. Priorité donnée explicitement à l'UI plutôt qu'au JSON ("pour moi
c'est surtout l'ui... ça fait une longueur ingérable dans le dialogue") - `RestrictedToWarbandNames`
(JSON, voir ci-dessus) reste une simple liste d'inclusion, inchangée.
- Nouveau `Components/WarbandRestrictionEditor.cs` : petit `ObservableObject` réutilisable (au sens
  propre du mot "helper" employé par l'utilisateur) qui factorise le bloc "chips + picker de bandes +
  Add/Remove" jusque-là dupliqué à l'identique dans `EquipmentItemEditDialogViewModel`/
  `SkillEditDialogViewModel`/`MutationEditDialogViewModel`. Ajoute un mode **Exclure**, purement une
  commodité d'édition/affichage - aucun changement de modèle/schéma, `RestrictedToWarbandArchetypeIds`
  reste une simple liste d'inclusion.
  **Révisé dans la foulée** (l'utilisateur a signalé juste après : en repassant "toutes sauf X" à zéro
  exclusion il fallait que ça revienne à "commun à toutes" — corrigé une première fois par calcul du
  complément, puis l'utilisateur a demandé plus simple : *"dans une liste ou dans une autre il faut
  laisser la liste vide et elle doit n'être alimentée que par l'utilisateur quand on appuie sur le +...
  l'excluse ou la restriction en soit c'est 2 listes, si un élément est dans l'une, elle n'est pas dans
  l'autre et inversement"* — confirmé via `AskUserQuestion` : **jamais de recalcul automatique**, ni à
  l'ouverture ni au bascule). Design : **deux listes littérales indépendantes** `_included`/`_excluded`,
  jamais dérivées l'une de l'autre par complément *pendant l'édition*. `_included` est initialisée
  depuis `RestrictedToWarbandArchetypeIds` (données réelles) ; basculer de mode en cours d'édition
  n'alimente/ne recalcule jamais rien, chaque liste ne grandit que via le "+". Les deux restent
  mutuellement exclusives (ajouter une bande à la liste active la retire de l'autre) mais rien ne les
  garde synchronisées au-delà. `SelectedIds` calcule le complément contre `AllWarbandArchetypes`
  **seulement en mode Exclure et seulement au moment de lire la valeur à persister** (jamais pour
  l'affichage des chips) - une liste exclue vide se persiste bien comme liste vide ("commun à toutes"),
  pas comme "toutes les bandes listées explicitement".
  **Revenu dessus une 3e fois** (l'utilisateur, en reprenant le contrôle : *"si on exclue un bande et
  qu'on réouvre l'edit, on a toute les bande en restrinct pour"* - conséquence directe de "jamais de
  recalcul même à l'ouverture" : rouvrir Chien de guerre montrait ses 14 bandes en mode Inclure).
  Distinction retenue après confirmation `AskUserQuestion` : le risque initial (bug du 2026-08-16)
  venait de recalculer le complément à **chaque bascule pendant l'édition**, y compris depuis un item
  vraiment non-restreint (0 incluse) où "le complément" n'a aucun sens (ça note "tout exclu"). Calculer
  le complément **une seule fois, à la construction du dialog**, à partir des données déjà sauvegardées,
  n'a pas ce problème (lecture fidèle de l'existant, rien à corrompre) - seulement si la restriction est
  **réellement partielle** (`_included.Count` strictement entre 0 et le total de bandes). Dans ce cas
  précis, `_excluded` est peuplée une fois par complément et le mode de départ choisi pour afficher le
  moins de chips possible (`_included.Count > total/2` ⇒ Exclure) ; un item non-restreint (0 incluse) ou
  explicitement listé en entier démarre toujours en mode Inclure, `_excluded` vide - pas de changement
  là. Toucher ensuite au bouton bascule (`IconTextButton`, glyphe `RightLeft`) en cours d'édition ne
  recalcule toujours rien, comme avant.
- `SkillEditDialogViewModel` est le seul cas à deux niveaux (restriction bande + restriction guerrier
  narrowée aux bandes restreintes) - `WarbandRestrictionEditor.Changed` (event) notifie quand l'ensemble
  inclus change (peu importe si via le mode Inclure ou Exclure) pour purger les guerriers dont la bande
  n'est plus incluse, et le picker de guerriers (`AddRestrictedWarriorCommand`) narrowe toujours sur
  `WarbandRestriction.SelectedIds` (l'ensemble inclus réel), jamais sur les chips affichés qui peuvent
  être les bandes exclues.
- Nouvelles clés resx : `LibRestrictedToAllExceptPh`/`LibRestrictionSwitchToExcludePh`/
  `LibRestrictionSwitchToIncludePh` (fr/en).
- **Extension aux dialogs récap en lecture seule : retirée puis réintroduite dans la même session.**
  Première passe : `Components/WarbandRestrictionDisplay.cs` (contrepartie statique de l'éditeur, sans
  picker) calculait le complément pour `EquipmentItemDetailDialogViewModel`/`SkillDetailDialogViewModel`/
  `MutationDetailDialogViewModel`. Retirée entièrement quand le design de l'éditeur est passé aux deux
  listes jamais recalculées (ci-dessus) - par excès de prudence, en assimilant à tort la règle de
  l'éditeur ("jamais de recalcul, pour ne pas corrompre une sauvegarde") à la lecture seule, qui n'a
  pourtant aucun chemin de sauvegarde à corrompre. L'utilisateur a fait remarquer la conséquence
  concrète : exclure une seule bande (ex. Skavens) affiche ensuite "Réservé à" 14 bandes dans le
  readonly - exactement le mur de chips que toute cette fonctionnalité visait à éviter. Confirmé via
  `AskUserQuestion` : le calcul du complément est **sûr en lecture seule** (recalculé à chaque ouverture
  depuis les données réelles, jamais persisté) contrairement à l'éditeur (où togglé sans y toucher puis
  sauvegarder écrirait la mauvaise chose). `WarbandRestrictionDisplay.cs` réintroduit tel quel, reconnecté
  aux 3 `XxxDetailDialogViewModel` + aux 3 méthodes de `DetailDialogService` (qui gardent désormais la
  liste complète des bandes récupérée pour `restrictedWarbands`, au lieu de la jeter après le filtre).
  **Bug distinct corrigé juste avant, dans `WarbandRestrictionEditor.SelectedIds`** (éditeur, pas la
  recap) : en mode Exclure avec `_excluded` vide (bascule en Exclure puis sauvegarde sans rien exclure),
  `Where(...All(...))` sur une liste vide est vacuously vrai pour toute bande, donc ça persistait le
  catalogue entier explicitement au lieu d'une liste vide ("commun à toutes"). `_excluded.Count == 0` est
  maintenant spécial-cassé vers la liste vide, cohérent avec ce que `HeaderText` affichait déjà. Signalé
  par l'utilisateur en deux temps : d'abord ce cas à zéro exclusion (corrigé), puis séparément le cas à
  une exclusion réelle (Chien de guerre en montre bien 14 en readonly, correct côté données - c'est le
  retrait de `WarbandRestrictionDisplay` qui en faisait un mur de chips, résolu par sa réintroduction
  ci-dessus).
- **Contrôle unique** (suite à la remarque de l'utilisateur "on ne le ferait pas en control unique...
  pour centraliser la gestion") : le bloc `ChipListView` + `IconTextButton` de bascule, jusque-là
  dupliqué à l'identique dans les 3 dialogs d'édition, est remplacé par `Components/WarbandRestriction/
  WarbandRestrictionEditorView.xaml(.cs)` (une seule `BindableProperty Editor`, type
  `WarbandRestrictionEditor`) - chaque dialog se réduit à
  `<components:WarbandRestrictionEditorView Editor="{Binding WarbandRestriction}"/>`.

**Version du contenu officiel (branche `feature/official-content-sync`, 2026-09-28)** : chaque entrée des
JSON de seed porte un `id` stable (slug, ex. `equipment.axe`, `warrior.undead.zombie`) recopié en
`OfficialId` en base ; les références entre fichiers et le code (`Core/Data/OfficialIds.cs`) passent par
ces ids, plus par les noms. **Pas de numéro de version à tenir** : l'identité du contenu officiel est
l'empreinte SHA-256 de tous les JSON (`Core/Data/SeedContent.cs`, fins de ligne normalisées), stockée en
base (`ContentMetaEntity`) - un numéro manuel (`ContentVersion.json` + garde-fou de build `DBSEED01`) a
existé brièvement puis a été remplacé par cette comparaison d'empreintes, sur demande de l'utilisateur
(automatiser plutôt que penser à incrémenter). La synchro elle-même (`AppDatabase.SyncOfficialContentAsync`,
fusion par `OfficialId` depuis la `seed.db3`) s'appuie sur la carte `Core/Data/OfficialContentSchema.cs`
(tables du catalogue, colonnes de référence, propriétaire de chaque table de jointure) : **toute nouvelle
table ou colonne de référence du catalogue doit y être ajoutée**, sinon ses id seraient recopiés tels
quels depuis la seed au lieu d'être traduits vers les id locaux.
Elle tourne au lancement dès que l'empreinte en base diffère de celle des JSON embarqués (+ bouton « Synchroniser » des
Paramètres) ; une entrée Modifiée dont l'officiel a changé attend le choix du joueur (dialog « Versions à
départager », `Features/Settings/ContentConflicts/`). **Elle a remplacé les anciens `Backfill*` du
catalogue** (race des bandes, profil racial, nouveaux objets, Dramatis Personae...) : pour faire arriver
une correction du contenu officiel sur les bases installées, modifier le JSON suffit - ne plus écrire de
`Backfill*` pour ça. Limite : un changement du seul code C# du seed (sans JSON modifié) ne change pas
l'empreinte, donc ne déclenche rien - le bouton « Synchroniser » couvre ce cas. Seules restent les réparations des
parties jouées (`RepairPlayedDataAsync`, guerriers déjà recrutés), que la synchro ne touche jamais.

**Source du contenu (branche `claude/source-contenu-7b2592`, 2026-12-18, ticket Support #4)** : chaque entrée du catalogue
(11 types, pas les Races ni les Profils raciaux) porte `Publication` (texte, en anglais comme mordheimer.net) et `Grade`
(`PublicationGrade?`, ex-`WarbandGrade` renommé ; la bande garde son `Grade` non nullable et n'ajoute que `Publication`),
via l'interface `Models/Library/IPublished`. Seed : `"publication"`/`"grade"` dans les JSON ; une entrée sans les siens hérite
de son propriétaire (guerrier → bande, sort → école, objet propre à une bande → bande - `PublishedSeedData`,
`AppDatabase.Seed` `Publish`/`InheritPublication`). Relevé fait sur mordheimer.net (Armurerie objet par objet, pages par grade
des Francs-Tireurs/Dramatis Personae) ; les bandes du livre de base restent Core (décision, même si mordheimer classe le Culte
en 1a). **Exception** : les 6 mutations hors livre de base (Corps cristallin, Morsure venimeuse, Brute épaisse, Queue
préhensile, Peau écailleuse, Ailes) = « Corrupted Characters, Mutiny in Marienburg » 2a, source donnée par l'utilisateur,
absente de mordheimer.net. Les préfixes « Source: … » des descriptions de Francs-Tireurs sont passés dans le champ. Synchro :
le hash d'une ligne ignore les colonnes de source nulles (anciennes empreintes valides) et une entrée Modifiée dont seule la
source officielle a changé la reçoit sans conflit (`ContentSync.TakePublicationAsync`). Colonnes simples : rien à déclarer dans
`OfficialContentSchema`/`PlayedDataSchema`, le format d'échange les transporte. UI : `Components/PublicationChoice` (liste
des publications connues `ILibraryReader.GetPublicationsAsync` + « Autre… » + grade) dans les 11 formulaires du Codex,
`PublicationLabel` (« Source : X · 1a », `Rules/PublicationText`) en bas des 10 dialogs récap.

mordheimer.net bloque WebFetch direct (403) — passer par le Browser pane (`preview_start` +
`get_page_text`) fonctionne.

## Règles de collaboration

- **Ne jamais committer sans relecture explicite de l'utilisateur** — toujours demander avant,
  même quand tout compile et que les tests passent.
- **Messages de commit courts et précis** — une seule phrase suffit généralement (sujet + portée),
  pas de corps explicatif multi-paragraphes. Le detail vit dans le code/les tests, pas le message.
- Pas de moteur de règles / calculateur de combat en V1 : les règles spéciales restent du texte
  libre (`Description`/`Notes`), appliqué manuellement par le joueur. Voir ROADMAP.md § V3.
- Build de référence pour valider une modification : `dotnet build MordheimLedgerApp.csproj -f
  net10.0-windows10.0.19041.0` (le seul target testable sur cette machine Windows) +
  `dotnet test MordheimLedgerApp.Tests`.
- **Depuis la passe tuiles du Codex : dev par branche de fonctionnalité** (`feature/<nom>`), plus
  directement sur `master` — la base est maintenant stable, à protéger.
- **v2 = branche longue `v2`** (créée le 2026-11-15) : chaque lot v2 part de `v2` et sa PR cible `v2` (`--base v2`),
  où elle est fusionnée (protégée par les 3 mêmes vérifs que master, auto-merge permis) ; **rien de la v2 ne va sur
  `master`** tant que l'utilisateur ne l'a pas demandé, donc jamais d'auto-merge vers master pour la v2. `master` reste la version publiée (correctifs 1.5.x, auto-merge comme
  avant) ; remettre `v2` à jour depuis `master` quand il avance.
- La taille des tuiles du Codex (`ResponsiveGridSpanBehavior.TileWidth`, calcul du span de colonnes) a
  été temporairement centralisée en constante C# (`DefaultTileWidth`) référencée par XAML via
  `x:Static`, puis explicitement annulée par l'utilisateur ("on retourne en arrière") en faveur du
  défaut de classe posé tel quel par fichier — **ne pas retenter cette centralisation sans redemander**,
  la décision était volontaire, pas un oubli de nettoyage. Contrairement à une version antérieure de
  cette note, aucun fichier XAML ne déclare plus `TileWidth="130"` explicitement aujourd'hui : le span se
  base sur le défaut de classe (140) plutôt que sur la taille visuelle réelle de la tuile (130,
  `CodexTileFrameStyle`) — vérifié fonctionnel à l'usage (2026-08-15), donc pas une régression à corriger
  sans y être invité.
