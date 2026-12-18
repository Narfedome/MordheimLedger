# Fin de partie en ViewModels d'étape : plan d'implémentation

> **Exécution :** `izanagi:task-loop` exécute ce plan tranche par tranche. Les étapes sont des cases à cocher (`- [ ]`).

**But :** sortir la Fin de partie de la tête MAUI vers un projet `MordheimLedgerApp.Presentation` testable sous Linux, en
ViewModels par groupe d'étapes autour d'une `EndOfGameSession` qui tient un brouillon unique, sans aucun changement visible.

**Architecture :** migration progressive (« étrangleur ») : la tranche 1 pose le projet, les textes, les interfaces, la
session et l'enregistrement ordonné ; `EndOfGamePageViewModel` reste dans l'appli et branche ses parties non encore
extraites sur la session par des contributeurs délégués. Chaque tranche suivante déplace un groupe (ViewModel + ses
contributions au brouillon + ses étapes d'enregistrement + ses vues rebranchées). La dernière déplace ce qui reste de la
page dans `EndOfGameWizardViewModel`.

**Pile :** .NET 10, CommunityToolkit.Mvvm 8.4.2, sqlite-net-pcl (via Core), xUnit, Stryker.NET 5.1, Appium (E2E local).

**Spec :** `docs/specs/2026-12-02-mordheim-ledger-design.md`, section « Jalon Fin de partie en ViewModels d'étape »
(buts 1-6, § Brouillon, § Groupes d'étapes, décisions 1-16).

## Coutures

- `EndOfGameSession.Draft(DraftStage)` (unitaire) : le brouillon = instantané d'ouverture + contributions dans l'ordre des
  stades ; une décision sans objet est ignorée sans être effacée ; l'instantané n'est jamais muté.
- `XxxStepsViewModel` de chaque groupe (unitaire) : propriétés liées par les vues, commandes, `CanGoNext`/message de
  blocage, contributions publiées dans la session ; piloté avec un faux `IEndOfGameDialogs` et les vrais textes.
- `EndOfGameSave.ApplyAsync(SaveContext)` (intégration, base temporaire) : après l'enregistrement, la bande relue est égale
  à `Draft(DraftStage.Final)` ; phrases d'Historique identiques et dans le même ordre ; étapes d'enregistrement dans
  l'ordre de `EndOfGameSaveOrder.Names`.
- `EndOfGameWizardViewModel` (unitaire, tranche 11) : liste des étapes, Suivant/Précédent, annulations au retour.

Couches (à déclarer dans `docs/agents/harness.md`, tâche 1) : unitaire = `MordheimLedgerApp.Tests`, filtre
`RulesTests|EntityMappingTests|HistoryTextTests|WhatsNewTests|Tests.Presentation` ; intégration = le reste. Pas de couche
fonctionnelle déclarée : aucune tranche ne change de comportement visible, donc aucune ligne **Acceptation**. Le test
E2E (`MordheimLedgerApp.UITests`, « partie complète sur la bande d'exemple ») sert de test manuel à chaque tranche.

## Contraintes globales

- Branche de départ et cible des PR : `v2` (décision 2). Jamais `master`.
- `MordheimLedgerApp.Presentation` : `net10.0`, sans `UseMaui`, références : `MordheimLedgerApp.Core` et
  `CommunityToolkit.Mvvm` 8.4.2 seulement. `InternalsVisibleTo MordheimLedgerApp.Tests`.
- Aucun changement visible : textes, ordre des étapes, phrases d'Historique, `AutomationId` (l'E2E les utilise) inchangés.
- Aucun service d'écriture Core ni règle `Core/Rules` existants n'est modifié, sauf ajout de règles extraites (tranche 4).
- Les vues ne changent que `x:DataType`, `BindingContext` et les `xmlns` des types déplacés.
- Les termes du code suivent le glossaire : `Draft` (brouillon), `DraftStage` (stade), « Opening » (instantané
  d'ouverture) ; jamais « Preview »/« Projected » pour le brouillon (`ProjectedWarbandRating` reste, c'est la valeur
  projetée).
- Retour en arrière (décision 12, relevé dans `EndOfGamePageViewModel.Back`) : seules deux étapes annulent leurs
  décisions en quittant par Précédent — Réallouer (`UndoReallocation`) et Achat/Vente (`PendingSales.Clear()` si non
  vide). Toutes les autres gardent leurs décisions ; le brouillon ignore celles devenues sans objet.
- Un bug trouvé en cours de route se corrige dans la tranche, avec un test qui le montre rouge d'abord (décision 13).
- Commits courts, une phrase ; rien n'est commité sans relecture de l'utilisateur (CLAUDE.md).
- `// Stryker disable all` n'est pas posé dans Presentation (pas de requête sqlite-net).

## Points de revue

1. Retour en arrière après un changement de statut (Héros passé Tué puis remis Actif) : ses décisions de progression et
   d'Exploration réapparaissent, comme aujourd'hui ; les lignes d'effets se reconstruisent.
2. Une décision qui vise une ligne de réserve disparue (vente puis retour, recrue qui prenait dans la réserve) : le
   brouillon l'ignore, le pick redevient payant (`RecruitPickCost`), jamais d'objet gratuit ni d'exception.
3. Promus de la partie (`_promotedHeroRows`) : présents dans le brouillon dès l'étape Expérience, jamais en double avec
   leur groupe d'origine.
4. Changement de langue de l'appli pendant une Fin de partie ouverte : les textes des ViewModels suivent (`AppText`
   notifie), l'Historique est écrit dans la langue courante à Terminer.
5. Partie connectée : un message du lobby arrive pendant que l'étape concernée n'est pas affichée (captif, résultat) ;
   l'état est appliqué à la session et visible au retour sur l'étape.

---

## Tranche 1 : socle Presentation, brouillon de la réserve, enregistrement ordonné

**À essayer :** une Fin de partie complète sur l'émulateur (E2E « partie complète » + achat d'un objet en réserve, une
vente, Réallouer) se comporte exactement comme avant ; l'appli reste en français/anglais partout.

**Risque :** élevé.

### Tâche 1 : projet Presentation, textes déplacés, couches déclarées

**Coutures :** `XxxStepsViewModel` (unitaire, via `AppText`).

**Fichiers :**
- Créer : `MordheimLedgerApp.Presentation/MordheimLedgerApp.Presentation.csproj`
- Créer : `MordheimLedgerApp.Presentation/Text/ILocalizer.cs`, `MordheimLedgerApp.Presentation/Text/AppText.cs`
- Déplacer (`git mv`) : `MordheimLedgerApp/Strings/AppStrings.resx`, `AppStrings.en.resx` →
  `MordheimLedgerApp.Presentation/Strings/` (reprendre la règle d'embarquement du satellite `en` de
  `MordheimLedgerApp.csproj:54-56,147-150`)
- Modifier : `MordheimLedgerApp/Services/LocalizationService.cs` (délègue à `AppText`, garde `Preferences` pour `app_lang`)
- Modifier : `MordheimLedger.slnx`, `MordheimLedgerApp/MordheimLedgerApp.csproj`, `MordheimLedgerApp.Tests/MordheimLedgerApp.Tests.csproj` (références)
- Modifier : `scripts/check.sh:73-77` (ajouter `|FullyQualifiedName~Tests.Presentation` au filtre unitaire et
  `&FullyQualifiedName!~Tests.Presentation` au filtre intégration), `docs/agents/harness.md` (couches unitaire et
  intégration avec ces commandes)
- Test : `MordheimLedgerApp.Tests/Presentation/AppTextTests.cs`

**Interfaces :**
- Produit : `public interface ILocalizer { string this[string key] { get; } CultureInfo Culture { get; } string Language { get; } }`
- Produit : `public sealed class AppText : ILocalizer, INotifyPropertyChanged` avec `public static AppText Instance { get; }`,
  `public string Language { get; set; }` (lève `PropertyChanged` avec `"Item[]"`), `public static string GetString(string key, string languageCode)` ;
  clé absente → la clé elle-même.

- [x] **Étape 1 : écrire les tests**
  - `AppTextTests.Indexer_ReturnsFrenchThenEnglish` : `Language = "fr"` → `this["ErrorTitle"]` = valeur du `.resx` neutre ;
    `Language = "en"` → valeur de `AppStrings.en.resx` ; les deux diffèrent.
  - `AppTextTests.Indexer_UnknownKey_ReturnsKey` : `this["NoSuchKey"] == "NoSuchKey"`.
  - `AppTextTests.LanguageChange_RaisesItemChanged` : changer `Language` lève `PropertyChanged("Item[]")`.
- [x] **Étape 2 : lancer `dotnet test MordheimLedgerApp.Tests --filter FullyQualifiedName~AppTextTests`, constater l'échec (type absent)**
- [x] **Étape 3 : créer le projet, déplacer les `.resx`, écrire `AppText`, brancher `LocalizationService` dessus**
- [x] **Étape 4 : tests verts ; `dotnet build MordheimLedgerApp/MordheimLedgerApp.csproj -f net10.0-windows10.0.19041.0` sans erreur ; `bash scripts/check.sh` vert**
- [x] **Étape 5 : commiter**

### Tâche 2 : session, brouillon de la réserve et de la trésorerie

**Coutures :** `EndOfGameSession.Draft(DraftStage)` (unitaire).

**Fichiers :**
- Créer : `MordheimLedgerApp.Presentation/EndOfGame/DraftStage.cs`, `WarbandSnapshot.cs`, `WarbandDraft.cs`,
  `IDraftContributor.cs` (avec `DelegateDraftContributor`), `EndOfGameSession.cs`
- Déplacer : `MordheimLedgerApp/Features/Warbands/EndOfGame/ReserveCollection.cs`, `ReserveLine.cs`, `SingleUseReserve.cs`
  et `MordheimLedgerApp/Features/Warbands/CreateEdit/EquipmentPick.cs` → `MordheimLedgerApp.Presentation/EndOfGame/`
  (namespace `MordheimLedgerApp.Presentation.EndOfGame` ; `EquipmentPick` sert aussi l'assistant de création, qui
  référence désormais ce namespace)
- Modifier : `EndOfGamePageViewModel.Reserve.cs` (`BuildReserve` devient `_session.Draft(stage).Reserve` ; ses six
  sources deviennent des `DelegateDraftContributor` enregistrés à `InitializeAsync`), `EndOfGamePageViewModel.cs:263-287`
  (`TreasuryInput` lu dans `_session.Draft(DraftStage.Final).TreasuryInput`)
- Test : `MordheimLedgerApp.Tests/Presentation/EndOfGameSessionTests.cs`

**Interfaces :**
- Produit : `public enum DraftStage { Opening, AfterInjuries, AfterExperience, AfterExploration, BeforeSales, AfterSales, AfterRecruitment, Final }`
  (les quatre derniers remplacent `ReserveStage`, supprimé).
- Produit : `public sealed record WarbandSnapshot(int WarbandId, int Treasury, int Wyrdstone, IReadOnlyList<ReserveLine> Reserve)`
  et `public static Task<WarbandSnapshot> LoadAsync(IWarbandService warbands, int warbandId)` (relit la base : sert à
  l'ouverture et à la relecture après Terminer). La tranche 4 ajoute `Warriors`.
- Produit : `public sealed class WarbandDraft { ReserveCollection Reserve; PostBattleTreasuryInput TreasuryInput { get; set; } int Treasury => PostBattleTreasury.Remaining(TreasuryInput); int Wyrdstone { get; set; } }`
- Produit : `public interface IDraftContributor { DraftStage Stage { get; } void Contribute(WarbandDraft draft); }` ;
  `public sealed class DelegateDraftContributor(DraftStage stage, Action<WarbandDraft> contribute) : IDraftContributor`
- Produit : `public sealed class EndOfGameSession : ObservableObject` — `EndOfGameSession(WarbandSnapshot opening)`,
  `WarbandSnapshot Opening`, `void Register(IDraftContributor contributor)`, `WarbandDraft Draft(DraftStage stage)`
  (neuf à chaque appel : instantané, puis chaque contributeur de stade ≤ `stage`, par stade puis ordre d'enregistrement),
  `void NotifyDecisionsChanged()` (lève `PropertyChanged(nameof(Draft))`).

- [x] **Étape 1 : écrire les tests**
  - `Draft_Opening_EqualsSnapshot` : réserve de 2 lignes, trésorerie 100 → `Draft(Opening)` a les mêmes lignes et `Treasury == 100`.
  - `Draft_AppliesContributorsUpToStage` : contributeur `BeforeSales` (+1 Épée) et `AfterSales` (−1 Épée) → `Draft(BeforeSales)` a l'Épée, `Draft(Final)` ne l'a pas.
  - `Draft_SameStage_RegistrationOrder` : deux contributeurs du même stade s'appliquent dans l'ordre d'enregistrement.
  - `Draft_NeverMutatesOpening` : après `Draft(Final)` avec retraits, `Opening.Reserve` est inchangé.
  - `Draft_DecisionWithoutTarget_IgnoredNotErased` : un contributeur qui retire une clé absente ne lève rien ; quand un
    contributeur antérieur remet la ligne, le retrait s'applique de nouveau (point de revue 2).
- [x] **Étape 2 : lancer `--filter FullyQualifiedName~EndOfGameSessionTests`, constater l'échec**
- [x] **Étape 3 : écrire les types ; brancher `BuildReserve`/`TreasuryInput` de la page sur la session**
- [x] **Étape 4 : tests verts, build Windows vert, `bash scripts/check.sh` vert**
- [x] **Étape 5 : commiter**

### Tâche 3 : enregistrement ordonné et égalité base = brouillon (réserve)

**Coutures :** `EndOfGameSave.ApplyAsync(SaveContext)` (intégration).

**Fichiers :**
- Créer : `MordheimLedgerApp.Presentation/EndOfGame/Save/SaveStep.cs`, `SaveContext.cs`, `EndOfGameSave.cs`,
  `EndOfGameSaveOrder.cs`, `ReserveSaveStep.cs`, `WarbandDraftComparison.cs`
- Créer : `MordheimLedgerApp.Presentation/EndOfGame/IEndOfGameDialogs.cs`, `MordheimLedgerApp/Features/Warbands/EndOfGame/MauiEndOfGameDialogs.cs`
- Modifier : `EndOfGamePageViewModel.cs:1225-1330` (`Finish` passe par `IEndOfGameDialogs.RunWithLoadingAsync`/`CloseAsync` ;
  `ApplyEndOfGameAsync` construit la liste des `SaveStep` dans l'ordre et appelle `EndOfGameSave`), suppression de
  `ApplyReserveAsync` dans `EndOfGamePageViewModel.Reserve.cs`
- Test : `MordheimLedgerApp.Tests/Presentation/EndOfGameSaveOrderTests.cs`, `MordheimLedgerApp.Tests/EndOfGameSaveTests.cs` (sur `SeededDatabaseFixture`)

**Interfaces :**
- Produit : `public sealed record SaveStep(string Name, Func<SaveContext, Task> RunAsync)`
- Produit : `public sealed class SaveContext { string Language; List<string> Sentences; WarbandDraft FinalDraft; }` (les
  tranches suivantes y ajoutent les valeurs figées avant le pipeline : plans de vétérans, picks servis, Marchandage).
- Produit : `public static class EndOfGameSaveOrder { public static readonly IReadOnlyList<string> Names }` = dans cet ordre :
  `ScenarioRewards, ExplorationOutcome, WarriorOutcomes, CapturedEnemies, WyrdstoneSale, AvailableVeterans, RareItemSearch,
  TomeOfMagic, ClearDramatisPersonaCooldowns, WandererDepartures, DramatisPersonaUpkeep, PairEquipmentSeizure, PairDuel,
  HiredSwordUpkeep, Dismissals, EquipmentTrading, LeaderSuccession, Recruitment, HenchmanRecruitment, HaggleSavings,
  SicknessLifecycle, EquipmentReallocation, Reserve, RehiredLeader, SingleUse, EndGame, ArchiveWarband, History`
  (relevé de `ApplyEndOfGameAsync`).
- Produit : `public sealed class EndOfGameSave(IReadOnlyList<SaveStep> steps)` — le constructeur lève
  `InvalidOperationException` si les noms ne sont pas exactement `EndOfGameSaveOrder.Names` ; `Task ApplyAsync(SaveContext context)`
  exécute les étapes dans l'ordre.
- Produit : `public static class ReserveSaveStep { public static SaveStep Create(IPostBattleTradingService trading, WarbandSnapshot opening) }`
  (reprend `ApplyReserveAsync` tel quel : instantané d'ouverture vs `context.FinalDraft.Reserve`).
- Produit : `public static class WarbandDraftComparison { public static IReadOnlyList<string> Differences(WarbandDraft final, WarbandSnapshot saved) }`
  — une ligne lisible par écart ; compare ici la réserve (objet, matériau, quantité) ; trésorerie à la tranche 2,
  pierre magique à la tranche 8, guerriers à partir de la tranche 4.
- Produit : `public interface IEndOfGameDialogs { Task ShowInfoAsync(string title, string message); Task RunWithLoadingAsync(Func<Task> work); Task CloseAsync(); }`
  (chaque tranche y ajoute les sélecteurs et dialogs de son groupe) ; `MauiEndOfGameDialogs` l'implémente avec
  `LoadingService`, `DialogStack` et `Shell.Current.GoToAsync("..")`.

- [x] **Étape 1 : écrire les tests**
  - `EndOfGameSaveOrderTests.Constructor_WrongOrder_Throws` et `.ApplyAsync_RunsStepsInOrder` (étapes factices qui notent leur nom).
  - `EndOfGameSaveTests.Reserve_SavedEqualsFinalDraft` : bande d'exemple ; session avec contributeurs : +1 objet acheté
    (`BeforeSales`), vente d'une ligne existante (`AfterSales`) ; `EndOfGameSave` avec `ReserveSaveStep` et des étapes
    vides pour les autres noms ; après `ApplyAsync`, `WarbandDraftComparison.Differences(session.Draft(Final), await WarbandSnapshot.LoadAsync(...))` est vide.
- [x] **Étape 2 : lancer `--filter "FullyQualifiedName~EndOfGameSave"`, constater l'échec**
- [x] **Étape 3 : écrire les types, câbler la page**
- [x] **Étape 4 : tests verts ; build Windows ; `bash scripts/check.sh` vert**
- [x] **Étape 5 : commiter**

### Tâche 4 : mutation de Presentation en CI

**Coutures :** aucune nouvelle (outillage).

**Fichiers :**
- Créer : `MordheimLedgerApp.Tests/stryker-presentation.json` (`project` : `MordheimLedgerApp.Presentation.csproj` ;
  `mutate` : `**/EndOfGame/**/*.cs`, `**/Text/*.cs` ; `coverage-analysis: off` ; `test-case-filter` :
  `FullyQualifiedName~Tests.Presentation|FullyQualifiedName~EndOfGameSaveTests` ; seuil `break` 80)
- Modifier : `.github/workflows/ci.yml` (job « Mutation (Presentation) », copie du job Stryker existant avec
  `--config-file stryker-presentation.json`, `ubuntu-latest`, `timeout-minutes: 120`)

- [x] **Étape 1 : lancer `dotnet stryker --config-file stryker-presentation.json` en local depuis `MordheimLedgerApp.Tests`, score ≥ 80 % ; ajouter les tests qui tuent les survivants non équivalents**
- [ ] **Étape 2 : commiter ; après le premier passage vert en CI, demander à l'utilisateur d'ajouter « Mutation (Presentation) » aux vérifications obligatoires de `v2` (décision 10)**

---

## Tranche 2 : Mercenaires

**À essayer :** Francs-Tireurs (solde payée/refusée, nouvel engagement), Dramatis Personae (solde, départ des vagabonds),
« Une Poignée d'Or » (corruption, saisie, duel) se comportent comme avant ; partie connectée rejouée (Poignée d'Or ciblée).

**Risque :** élevé.

### Tâche 5 : `MercenaryStepsViewModel`

**Coutures :** `XxxStepsViewModel` (unitaire), `EndOfGameSession.Draft` (unitaire).

**Fichiers :**
- Créer : `MordheimLedgerApp.Presentation/EndOfGame/Steps/StepsViewModel.cs` (base commune),
  `MordheimLedgerApp.Presentation/EndOfGame/Steps/MercenaryStepsViewModel.cs`, `MordheimLedgerApp.Presentation/EndOfGame/IConnectedGame.cs`
- Déplacer et adapter : `EndOfGamePageViewModel.HiredSwords.cs`, `.DramatisPersonae.cs`, `.PairEngagement.cs`, `.PairDuel.cs`,
  la partie Poignée d'Or de `.Connected.cs`, et `HiredSwordUpkeepEntry.cs`, `DramatisPersonaUpkeepEntry.cs`,
  `FistfulOfCrownsEntry.cs` → `MordheimLedgerApp.Presentation/EndOfGame/Steps/Mercenaries/`
- Créer : `MordheimLedgerApp/Services/LobbyConnectedGame.cs` (implémente `IConnectedGame` sur `LobbySession`)
- Test : `MordheimLedgerApp.Tests/Presentation/MercenaryStepsViewModelTests.cs`

**Interfaces :**
- Produit : `public abstract class StepsViewModel : ObservableObject` — `protected StepsViewModel(EndOfGameSession session, ILocalizer loc, IEndOfGameDialogs dialogs)`,
  `public ILocalizer Loc`, `public EndOfGameSession Session`, `public virtual bool CanGoNext(StepKind kind)`,
  `public virtual void OnLeavingBack(StepKind kind) { }`, `public abstract IEnumerable<IDraftContributor> Contributors { get; }`,
  `public abstract IEnumerable<SaveStep> SaveSteps { get; }`. `StepKind` passe dans Presentation (`EndOfGame/StepKind.cs`).
- Produit : `public interface IConnectedGame { bool IsActive { get; } IReadOnlyList<OpponentRosterFacts> Opponents { get; } event EventHandler? Changed; }`
  (les membres de captifs et résultat s'ajoutent aux tranches 3 et 5).
- Produit : `MercenaryStepsViewModel : StepsViewModel` — `MercenaryStepsViewModel(EndOfGameSession, ILocalizer, IEndOfGameDialogs, IWarbandService, IPostBattleSequenceService, IConnectedGame)` ;
  garde les noms publics actuels liés par `HiredSwordsStepView`, `DramatisPersonaeStepView`, `PairEngagementStepView`,
  `PairDuelStepView` ; contribue au stade `BeforeSales` (soldes, engagement, `FistfulOfCrownsPaid`, lignes cédées) ;
  produit les `SaveStep` `ClearDramatisPersonaCooldowns`, `WandererDepartures`, `DramatisPersonaUpkeep`, `PairEquipmentSeizure`,
  `PairDuel`, `HiredSwordUpkeep`.
- `IEndOfGameDialogs` gagne : `Task<HiredSword?> PickHiredSwordAsync(int? warbandArchetypeId, IReadOnlyList<int>? excludedIds)`.

- [x] **Étape 1 : écrire les tests**
  - `HiredSwordUpkeep_Refused_TreasuryUnchanged_AndLeaves` : solde refusée → `Draft(Final).Treasury` = ouverture, la SaveStep `HiredSwordUpkeep` retire le Franc-Tireur.
  - `HiredSwordUpkeep_Unanswered_BlocksNext` : `CanGoNext(HiredSwords)` faux tant qu'une solde n'a pas de réponse.
  - `FistfulOfCrowns_NotEnoughGold_FallsBackToSeizureThenDuel` (règle `PairDebtRules.SettleInOrder`) : or insuffisant → ligne cédée retirée de `Draft(Final).Reserve`, puis duel requis.
  - `FistfulOfCrowns_OnlyPaidGoldLeavesTreasury` : une dette réglée par saisie ne baisse pas `Draft(Final).Treasury`.
  - `Connected_OnlyOpponentCharactersOffered` : `IConnectedGame` factice avec un adversaire qui aligne Bertha → seule elle est proposée.
- [x] **Étape 2 : lancer `--filter FullyQualifiedName~MercenaryStepsViewModelTests`, constater l'échec**
- [x] **Étape 3 : écrire `StepsViewModel`, `MercenaryStepsViewModel`, `LobbyConnectedGame` ; la page expose `public MercenaryStepsViewModel Mercenaries` et délègue `Validate*`/contributions/SaveSteps**
- [x] **Étape 4 : tests verts ; build Windows ; `check.sh` vert**
- [x] **Étape 5 : commiter**

### Tâche 6 : vues rebranchées et égalité étendue à la trésorerie

**Coutures :** `EndOfGameSave.ApplyAsync` (intégration).

**Fichiers :**
- Modifier : `Steps/HiredSwordsStepView.xaml`, `DramatisPersonaeStepView.xaml`, `PairEngagementStepView.xaml`, `PairDuelStepView.xaml`
  (`x:DataType="pres:MercenaryStepsViewModel"`, `BindingContext="{Binding Mercenaries}"`, `xmlns` des types déplacés)
- Modifier : `WarbandDraftComparison.cs` (compare la trésorerie), `EndOfGameSaveTests.cs`

- [x] **Étape 1 : test `EndOfGameSaveTests.Mercenaries_SavedEqualsFinalDraft`** : bande d'exemple + un Franc-Tireur engagé, solde payée ; un Dramatis Persona en solde refusée ; `Differences` vide (réserve et trésorerie).
- [x] **Étape 2 : constater l'échec, rebrancher les vues, faire passer**
- [x] **Étape 3 : build Windows avec `-p:MauiXamlInflator=XamlC` sans XC0045 ; E2E « partie complète » vert sur l'émulateur ; partie connectée rejouée (émulateur + joueur simulé PC, `adb forward`)**
- [x] **Étape 4 : commiter**

---

## Tranche 3 : Résultat

**À essayer :** vainqueur, récompenses de scénario (équipement avec matériau), gains, objets à usage unique (pris, utilisés,
conséquences) comme avant ; partie connectée : résultat partagé reçu et envoyé.

**Risque :** élevé.

### Tâche 7 : `ResultStepsViewModel`

**Coutures :** `XxxStepsViewModel` (unitaire), `EndOfGameSession.Draft` (unitaire).

**Fichiers :**
- Créer : `MordheimLedgerApp.Presentation/EndOfGame/Steps/ResultStepsViewModel.cs`
- Déplacer et adapter : partie résultat de `EndOfGamePageViewModel.cs` (`SelectedResult`, `WinnerOptionRow`, `ResultHistorySentence`),
  `.ScenarioRewards.cs`, `.Gains.cs`, `.SingleUse.cs`, partie résultat de `.Connected.cs`, `SingleUseEntries.cs`
- Test : `MordheimLedgerApp.Tests/Presentation/ResultStepsViewModelTests.cs`

**Interfaces :**
- Produit : `ResultStepsViewModel : StepsViewModel` — contribue au stade `AfterInjuries` (récompenses de scénario dans la
  réserve, or et pierre du scénario) ; produit les `SaveStep` `ScenarioRewards`, `SingleUse`, `EndGame` ; expose
  `string ResultHistorySentence()` (première phrase de l'Historique).
- `IConnectedGame` gagne : `GameResult? SharedResult { get; }`, `Task ProposeResultAsync(GameResult result)`.
- `IEndOfGameDialogs` gagne : `Task<IReadOnlyList<EquipmentItem>> PickEquipmentAsync(int warbandArchetypeId, bool allowCreate, bool unrestricted)`,
  `Task<IReadOnlyList<MaterialChoice>?> PickMaterialsAsync(IReadOnlyList<MaterialChoice> choices)` (`MaterialChoice` déplacé dans Presentation).

- [x] **Étape 1 : tests** — `DefaultResult_IsSetBeforeFirstBinding` (constructeur, régression du 2026-09-22) ;
  `ScenarioReward_Item_InDraftReserveBeforeSales` ; `SingleUse_TakenFromReserve_RemovedFromOpeningView` (`SingleUseReserve`) ;
  `Connected_SharedResult_PrefillsUntilTouched` (jamais écrasé une fois modifié) ; `ResultHistorySentence_FrenchAndEnglish`.
- [x] **Étape 2 : constater l'échec**
- [x] **Étape 3 : écrire le ViewModel ; la page expose `Result` et délègue**
- [x] **Étape 4 : tests verts ; build ; `check.sh`**
- [x] **Étape 5 : commiter**

### Tâche 8 : vues et égalité

**Fichiers :** `Steps/ResultStepView.xaml`, `ScenarioRewardsStepView.xaml`, `SingleUseStepView.xaml` ; `EndOfGameSaveTests.cs`.

- [x] **Étape 1 : test `EndOfGameSaveTests.Result_SavedEqualsFinalDraft`** (victoire, récompense : une Épée en réserve + 20 CO, un objet à usage unique utilisé) ; `Differences` vide ; première phrase d'Historique = `ResultHistorySentence()`.
- [x] **Étape 2 : rebrancher les vues, faire passer ; XamlC sans XC0045 ; E2E vert ; partie connectée rejouée (résultat reçu/envoyé)**
- [x] **Étape 3 : commiter**

---

## Tranche 4 : guerriers dans le brouillon

**À essayer :** saisie hors de combat, XP gagnée (+/−), statuts et paliers affichés comme avant ; récap des guerriers inchangé.

**Risque :** élevé.

### Tâche 9 : règles de paliers et de blessures vers Core

**Coutures :** `XxxStepsViewModel` (unitaire, par les règles qu'il appelle) — tests dans `RulesTests.cs`.

**Fichiers :**
- Créer : `MordheimLedgerApp.Core/Rules/WarriorOutcomeRules.cs` (calculs aujourd'hui dans `WarriorOutcomeRow.cs` :
  `MilestoneCount`, `ExplorationMilestoneCount`, morts par figurine, statut résultant d'un jet)
- Test : `MordheimLedgerApp.Tests/RulesTests.cs` (section `WarriorOutcomeRules`)

**Interfaces :**
- Produit : `public static class WarriorOutcomeRules` — `int MilestonesCrossed(bool isHero, int experienceBefore, int experienceGained)`,
  `int ExplorationMilestonesCrossed(bool isHero, int experienceAfterBattle, int explorationExperience)`,
  `WarriorStatus StatusAfter(InjuryResolution resolution)` (nom du type de jet existant, à garder) ; valeurs reprises de
  `ExperienceMilestones` (Héros et Hommes de main).

- [x] **Étape 1 : tests** : Héros 0 XP +2 → 1 palier (premier palier à 2) ; Homme de main 1 XP +1 → 1 palier (2) ; XP
  d'Exploration qui franchit un palier déjà franchi par la bataille → 0 de plus.
- [x] **Étape 2 : échec ; Étape 3 : extraire, `WarriorOutcomeRow` appelle les règles ; Étape 4 : verts, `check.sh` ; Étape 5 : commiter**

### Tâche 10 : `WarriorOutcomeRow` dans Presentation, guerriers projetés

**Coutures :** `EndOfGameSession.Draft` (unitaire), `EndOfGameSave.ApplyAsync` (intégration).

**Fichiers :**
- Déplacer : `WarriorOutcomeRow.cs`, `InjurySubRollEntry.cs`, `IndependentOutcomeEntry.cs`, `PromotionContext.cs` →
  `MordheimLedgerApp.Presentation/EndOfGame/Warriors/` (`LocalizationService` → `ILocalizer` passé au constructeur)
- Créer : `MordheimLedgerApp.Presentation/EndOfGame/WarriorDraft.cs`
- Modifier : `WarbandSnapshot.cs` (ajoute `IReadOnlyList<WarriorDraft> Warriors`), `WarbandDraft.cs` (ajoute `List<WarriorDraft> Warriors`),
  `WarbandDraftComparison.cs` (compare guerriers), vues qui déclarent `x:DataType="local:WarriorOutcomeRow"` (`xmlns`)

**Interfaces :**
- Produit : `public sealed record WarriorDraft(int WarriorId, WarriorStatus Status, int Experience, int HeadCount, IReadOnlyList<int> InjuryIds, IReadOnlyList<int> SkillIds, IReadOnlyList<int> SpellIds, IReadOnlyList<(int ItemId, int? MaterialId, int Quantity)> Equipment, CharacteristicProfile Profile)`
  (`CharacteristicProfile` = M/CC/CT/F/E/PV/I/A/Cd ; type existant s'il y en a un dans Core, sinon créé ici).
- Chaque `WarriorOutcomeRow` publie un contributeur `AfterInjuries` (statut, effectif) et `AfterExperience` (XP).

- [x] **Étape 1 : tests** : `Draft_AfterExperience_HasBattleExperience` ; `Draft_HeroKilledThenRevived_KeepsDecisions` (point de revue 1) ; `EndOfGameSaveTests.Warriors_SavedEqualsFinalDraft` (un Héros +3 XP, un Homme de main tué) ; `Differences` vide.
- [x] **Étape 2 : échec ; Étape 3 : déplacer, publier ; Étape 4 : verts, XamlC, E2E vert ; Étape 5 : commiter**

---

## Tranche 5 : Blessures

**À essayer :** hors de combat, jets de blessure (D66, sous-jets, Blessures multiples), Fosses, récap des blessures,
captifs (rançon, vente, Zombie, sacrifice) comme avant ; partie connectée : captif négocié (payé, refusé, à la table).

**Risque :** élevé.

### Tâche 11 : `InjuryStepsViewModel`

**Coutures :** `XxxStepsViewModel` (unitaire).

**Fichiers :**
- Créer : `MordheimLedgerApp.Presentation/EndOfGame/Steps/InjuryStepsViewModel.cs`
- Déplacer et adapter : `.Injury.cs`, `.InjuryRecap.cs`, `.Captives.cs`, `.IndependentOutcomes.cs`, partie captifs de `.Connected.cs`,
  `ConnectedEndOfGameRows.cs`, `CapturedEnemyEntry.cs`, `Apply.WarriorOutcomes.cs` (partie blessures), `Apply.PostBattleSequence.cs` (`ApplyCapturedEnemiesAsync`)
- Test : `MordheimLedgerApp.Tests/Presentation/InjuryStepsViewModelTests.cs`

**Interfaces :**
- Produit : `InjuryStepsViewModel : StepsViewModel` — contributeurs `AfterInjuries` (statuts, blessures, morts par figurine,
  captifs) ; `SaveStep` `WarriorOutcomes` (partie blessures ; la partie progression rejoint la tranche 6 dans la même
  étape nommée, composée par `EndOfGameSave`), `CapturedEnemies`, `SicknessLifecycle`.
- `IConnectedGame` gagne les membres de `CaptureLedger` utilisés aujourd'hui (déclarer, proposer une rançon, payer/refuser, « Décider à la table »).

- [x] **Étape 1 : tests** : `Injury_MissingRoll_BlocksNext_WithMessage` ; `MultipleInjuries_EachSubRollResolved` ;
  `PitFight_OnlyForSoldToPits` ; `Captive_Connected_PendingBlocksNext_TableUnblocks` ;
  `Captive_Connected_MessageWhileStepHidden_AppliedOnReturn` (point de revue 5 : `IConnectedGame.Changed` levé hors de
  l'étape Captifs → l'état est dans la session, visible au retour) ; `HenchmanGroup_NoInjuryChip` (règle 2026-11-11).
- [x] **Étape 2 : échec ; Étape 3 : écrire ; Étape 4 : verts ; Étape 5 : commiter**

### Tâche 12 : vues et égalité

**Fichiers :** `Steps/OutOfActionStepView.xaml`, `InjuryStepView.xaml`, `PitFightStepView.xaml`, `InjuryRecapStepView.xaml`, `CaptivesStepView.xaml` ; `EndOfGameSaveTests.cs`.

- [x] **Étape 1 : test `Injuries_SavedEqualsFinalDraft`** (Héros jambe blessée, Homme de main mort, captif vendu) ; Historique identique à l'ordre attendu.
- [x] **Étape 2 : rebrancher ; XamlC ; E2E ; partie connectée rejouée (captif payé, refusé puis vendu, à la table)**
- [x] **Étape 3 : commiter**

---

## Tranche 6 : Progression

**À essayer :** expérience pré-remplie avec son astuce, progressions (caractéristique, compétence, sort tiré, doublon −1),
promotion d'un Homme de main, effets de compétences (bonus cochables, relance) comme avant.

**Risque :** élevé.

### Tâche 13 : `AdvanceStepsViewModel`

**Coutures :** `XxxStepsViewModel` (unitaire).

**Fichiers :**
- Créer : `MordheimLedgerApp.Presentation/EndOfGame/Steps/AdvanceStepsViewModel.cs`
- Déplacer et adapter : `.Advance.cs`, `.Promotion.cs`, `.ExperiencePrefill.cs`, `.Effects.cs` (partie progression), `AdvanceRollEntry.cs`,
  `EffectActionRow.cs`, `EffectTexts.cs`, partie progression d'`Apply.WarriorOutcomes.cs`
- Test : `MordheimLedgerApp.Tests/Presentation/AdvanceStepsViewModelTests.cs`

**Interfaces :**
- Produit : `AdvanceStepsViewModel : StepsViewModel` — contributeurs `AfterExperience` (progressions, promus ; un promu
  quitte son groupe d'origine dans le brouillon) ; sa part de la `SaveStep` `WarriorOutcomes`.
- `IEndOfGameDialogs` gagne : `PickSkillAsync`, `PickSpellsAsync`, `RollSpellAsync(IReadOnlyList<MagicSchool> schools, IReadOnlyCollection<int> knownSpellIds, bool allowDuplicate)` (signatures recopiées des services actuels).

- [x] **Étape 1 : tests** : `ExperiencePrefill_SurvivalAndWinningLeader` ; `Advance_SkillAlreadyKnown_Excluded` ;
  `Promotion_HeroCapCountsPromotionsThisGame` ; `Promoted_InDraftOnce` (point de revue 3) ; `DuplicateSpell_DifficultyMinusOne`.
- [x] **Étape 2 : échec ; Étape 3 : écrire ; Étape 4 : verts ; Étape 5 : commiter**

### Tâche 14 : vues et égalité

**Fichiers :** `Steps/ExperienceStepView.xaml`, `AdvanceStepView.xaml`, `Effects/*View.xaml` (`xmlns`) ; `EndOfGameSaveTests.cs`.

- [x] **Étape 1 : test `Advances_SavedEqualsFinalDraft`** (Héros +1 CC, compétence ; promotion d'un Homme de main) ; `Differences` vide.
- [x] **Étape 2 : rebrancher ; XamlC ; E2E ; Étape 3 : commiter**

---

## Tranche 7 : Exploration (1/2) — jets et résultats

**À essayer :** dés d'Exploration (dés en plus, relance, ajustement), résultats (doubles, triples…), choix de branches
(Traînard, Prisonniers, Sanctuaire, Cimetière) avec leur message ambre, comme avant.

**Risque :** élevé.

### Tâche 15 : `ExplorationStepsViewModel` (jets, résultats)

**Coutures :** `XxxStepsViewModel` (unitaire).

**Fichiers :**
- Créer : `MordheimLedgerApp.Presentation/EndOfGame/Steps/ExplorationStepsViewModel.cs`
- Déplacer et adapter : partie jets et résultats de `.Exploration.cs`, `ExplorationDieEntry.cs`,
  `Effects/EffectToggle.cs` (servait seulement aux dés d'Exploration, retiré de la tranche 6)
- Test : `MordheimLedgerApp.Tests/Presentation/ExplorationStepsViewModelTests.cs`

**Interfaces :**
- Produit : `ExplorationStepsViewModel : StepsViewModel` — contributeurs `AfterExploration` (or, pierres, objets trouvés
  dans la réserve, XP répartie aux Héros) ; `IEndOfGameDialogs` gagne `PickHiredSwordAsync` (déjà là), `PickEquipmentAsync` (déjà là).

- [ ] **Étape 1 : tests** : `DiceCount_HeroesAndPromoted` ; `Doubles_ResolvedResult` ; `Branch_OtherThanWarband_ShowsWarning_NotBlocking` ;
  `HeroOnlyChoices_RestrictedToHeroes` ; `ExplorationXp_ReachesDraftAfterExploration`.
- [ ] **Étape 2 : échec ; Étape 3 : écrire ; Étape 4 : verts ; Étape 5 : commiter**

### Tâche 16 : vues

**Fichiers :** `Steps/ExplorationRollStepView.xaml`, `ExplorationResultStepView.xaml`.

- [ ] **Étape 1 : rebrancher ; XamlC ; E2E (dés d'Exploration `AutoRollButton`) ; Étape 2 : commiter**

---

## Tranche 8 : Exploration (2/2) — écritures et pierre magique

**À essayer :** récompenses d'Exploration enregistrées (or, pierres, Zombies offerts, prisonnier équipé, arme bénie, Franc-
Tireur offert), vente de pierre magique, comme avant.

**Risque :** élevé.

### Tâche 17 : écritures d'Exploration et vente

**Coutures :** `EndOfGameSave.ApplyAsync` (intégration), `XxxStepsViewModel` (unitaire).

**Fichiers :**
- Déplacer et adapter : `Apply.Exploration.cs`, reste de `.Exploration.cs` (vente), `WyrdstoneSaleTableRow.cs`,
  `ApplyWyrdstoneSaleAsync` (`Apply.PostBattleSequence.cs`) → `ExplorationStepsViewModel`
- Modifier : `WarbandDraftComparison.cs` (compare la pierre magique), vue `Steps/WyrdstoneSaleStepView.xaml`
- Test : `ExplorationStepsViewModelTests.cs`, `EndOfGameSaveTests.cs`

**Interfaces :**
- `ExplorationStepsViewModel` produit les `SaveStep` `ExplorationOutcome`, `WyrdstoneSale` ; contributeur `AfterExploration`
  pour `Wyrdstone` et `TreasuryWithGains`.

- [ ] **Étape 1 : tests** : `WyrdstoneSale_TableByWarbandSize` ; `EndOfGameSaveTests.Exploration_SavedEqualsFinalDraft` (or, 2 pierres dont 1 vendue, un objet trouvé) ; `Differences` vide (réserve, trésorerie, pierre).
- [ ] **Étape 2 : échec ; Étape 3 : déplacer ; Étape 4 : verts ; XamlC ; E2E ; Étape 5 : commiter**

---

## Tranche 9 : Commerce

**À essayer :** objets rares (recherche, achat, personnages spéciaux payés en or/pierre/objet), Achat/Vente (annulé en
revenant), Réallouer (annulé en revenant), Grimoire, Marchandage, comme avant.

**Risque :** élevé.

### Tâche 18 : `TradingStepsViewModel`

**Coutures :** `XxxStepsViewModel` (unitaire), `EndOfGameSession.Draft` (unitaire).

**Fichiers :**
- Créer : `MordheimLedgerApp.Presentation/EndOfGame/Steps/TradingStepsViewModel.cs`
- Déplacer et adapter : `.RareItems.cs`, `.EquipmentTrading.cs`, `.Reallocation.cs`, `.TomeOfMagic.cs`, `.Effects.cs` (Marchandage),
  le reste de `.Reserve.cs`, `RareItemSearchEntry.cs`, `SellableEquipment*.cs`, `ReallocatableItem.cs`, `TomeUseEntry.cs`,
  `Effects/Haggle*.cs`, `SellEquipmentSelectorViewModel.cs`
- Test : `MordheimLedgerApp.Tests/Presentation/TradingStepsViewModelTests.cs`

**Interfaces :**
- Produit : `TradingStepsViewModel : StepsViewModel` — contributeurs `BeforeSales` (achats, objets rares, paiements en
  objet), `AfterSales` (ventes), `Final` (déplacements de Réallouer) ; `OnLeavingBack(EquipmentTrading)` vide les ventes,
  `OnLeavingBack(EquipmentReallocation)` annule Réallouer ; `SaveStep` `RareItemSearch`, `TomeOfMagic`, `EquipmentTrading`,
  `HaggleSavings`, `EquipmentReallocation` ; `SaveContext` gagne `HaggleSavings` figé.
- `IEndOfGameDialogs` gagne : `PickRareEquipmentAsync`, `PickDramatisPersonaAsync`, `PickSaleAsync` (signatures actuelles).

- [ ] **Étape 1 : tests** : `Sales_ClearedOnBack` ; `Reallocation_UndoneOnBack` ; `RecruitPickFromReserve_NoLongerCovered_BecomesPaid` (point de revue 2) ;
  `Haggle_AppliedToEveryPurchase` ; `Tome_GivenLater_WarnsAlreadyUsed` ; `DramatisPersona_NeverACarrier`.
- [ ] **Étape 2 : échec ; Étape 3 : écrire ; Étape 4 : verts ; Étape 5 : commiter**

### Tâche 19 : vues et égalité

**Fichiers :** `Steps/RareItemsStepView.xaml`, `RareItemPurchaseStepView.xaml`, `EquipmentTradingStepView.xaml`,
`EquipmentReallocationStepView.xaml`, `TomeOfMagicStepView.xaml`, `SellEquipmentSelectorPage.xaml` ; `EndOfGameSaveTests.cs`.

- [ ] **Étape 1 : test `Trading_SavedEqualsFinalDraft`** (achat d'un objet rare marchandé, vente, Réallouer d'un Héros vers la réserve) ; `Differences` vide.
- [ ] **Étape 2 : rebrancher ; XamlC ; E2E ; Étape 3 : commiter**

---

## Tranche 10 : Recrutement

**À essayer :** vétérans disponibles, renvois, succession du chef, recrues Héros et Hommes de main (équipement, réserve
prioritaire, prix × effectif), renforts de groupes existants, comme avant.

**Risque :** élevé.

### Tâche 20 : `RecruitmentStepsViewModel`

**Coutures :** `XxxStepsViewModel` (unitaire).

**Fichiers :**
- Créer : `MordheimLedgerApp.Presentation/EndOfGame/Steps/RecruitmentStepsViewModel.cs`
- Déplacer et adapter : `.Recruitment.cs`, `.Roster.cs`, `.Dismissal.cs`, `.LeaderSuccession.cs`, `Apply.Recruitment.cs`,
  `ExistingHenchmanTopUp.cs`, `LeaderCandidateRow.cs`, et `MordheimLedgerApp/Features/Warbands/CreateEdit/WarriorRecruitRow.cs`
  (`WarriorNameSlot`, `HenchmanGroupDraft`, partagés avec l'assistant de création)
- Test : `MordheimLedgerApp.Tests/Presentation/RecruitmentStepsViewModelTests.cs`

**Interfaces :**
- Produit : `RecruitmentStepsViewModel : StepsViewModel` — contributeurs `AfterRecruitment` (consommation de la réserve
  par les vétérans puis les recrues, coûts) ; `SaveStep` `AvailableVeterans`, `Dismissals`, `LeaderSuccession`,
  `Recruitment`, `HenchmanRecruitment`, `RehiredLeader`, `ArchiveWarband` ; `SaveContext` gagne les plans de vétérans et
  les picks servis figés.
- `IEndOfGameDialogs` gagne : `PickMutationsAsync`, `PickEquipmentAsync` (surcharge liste d'équipement), `ShowWeaponLimitWarningAsync`.

- [ ] **Étape 1 : tests** : `TopUp_ReserveFirst_ThenBought` ; `NewHenchmanGroup_EquipmentQuantityPerModel` (régression « Épée x3 ») ;
  `LeaderDead_SuccessionStep_PrecheckedByLeadershipThenXp` ; `NoSuccessor_ArchiveChoice` ; `Dismissed_EquipmentToReserve`.
- [ ] **Étape 2 : échec ; Étape 3 : écrire ; Étape 4 : verts ; Étape 5 : commiter**

### Tâche 21 : vues et égalité

**Fichiers :** `Steps/AvailableVeteransStepView.xaml`, `DismissWarriorsStepView.xaml`, `LeaderSuccessionStepView.xaml`,
`Recruit*StepView.xaml` (6) ; `EndOfGameSaveTests.cs`.

- [ ] **Étape 1 : test `Recruitment_SavedEqualsFinalDraft`** (un Héros recruté équipé depuis la réserve, un groupe renforcé, un renvoi) ; `Differences` vide.
- [ ] **Étape 2 : rebrancher ; XamlC ; E2E ; Étape 3 : commiter**

---

## Tranche 11 : Récap et assistant

**À essayer :** récap (valeur projetée, lignes par guerrier et par promu, « Indisponible »), Terminer, retour à la fiche et
rappel « Soutenir le projet » comme avant ; Fin de partie complète, partie connectée comprise.

**Risque :** élevé.

### Tâche 22 : `RecapStepsViewModel`

**Coutures :** `XxxStepsViewModel` (unitaire).

**Fichiers :**
- Créer : `MordheimLedgerApp.Presentation/EndOfGame/Steps/RecapStepsViewModel.cs`
- Déplacer et adapter : `.Recap.cs`, `.PostBattle.cs`, `WarriorRecapDialogViewModel.cs`
- Test : `MordheimLedgerApp.Tests/Presentation/RecapStepsViewModelTests.cs`

**Interfaces :**
- Produit : `RecapStepsViewModel : StepsViewModel` — tout est lu dans `Draft(Final)` ; `ProjectedWarbandRating` calculé sur
  le brouillon final ; `SaveStep` `History`.

- [ ] **Étape 1 : tests** : `ProjectedRating_EqualsRatingOfFinalDraft` ; `Recap_PromotedHasOwnLine` ; `Recap_FailedWell_ShowsUnavailable`.
- [ ] **Étape 2 : échec ; Étape 3 : écrire ; Étape 4 : verts ; Étape 5 : commiter**

### Tâche 23 : `EndOfGameWizardViewModel` et page réduite

**Coutures :** `EndOfGameWizardViewModel` (unitaire), `EndOfGameSave.ApplyAsync` (intégration).

**Fichiers :**
- Créer : `MordheimLedgerApp.Presentation/EndOfGame/EndOfGameWizardViewModel.cs` (navigation `WizardStep`, `Steps`, `Next`/`Back`,
  `Finish`, construction des `SaveStep` dans l'ordre, rappel « Soutenir le projet » via `IEndOfGameDialogs`)
- Supprimer : `MordheimLedgerApp/Features/Warbands/EndOfGame/EndOfGamePageViewModel*.cs`
- Modifier : `EndOfGamePage.xaml(.cs)`, `StepViewConverter`, `MauiProgram.cs` (enregistrement DI), `Steps/RecapStepView.xaml`
- Test : `MordheimLedgerApp.Tests/Presentation/EndOfGameWizardViewModelTests.cs`, `EndOfGameSaveTests.cs`

**Interfaces :**
- Produit : `public sealed class EndOfGameWizardViewModel : ObservableObject` — `EndOfGameWizardViewModel(ILocalizer, IEndOfGameDialogs, IConnectedGame, IWarbandService, ILibraryReader, PostBattleServices)` ;
  `Task InitializeAsync(int warbandId)` ; propriétés `Result`, `Injuries`, `Advances`, `Exploration`, `Trading`,
  `Mercenaries`, `Recruitment`, `Recap` ; `StepKind CurrentStepKind` ; commandes `Next`, `Back`, `Finish`.
  `PostBattleServices` passe dans Presentation.

- [ ] **Étape 1 : tests** : `Steps_ResultFirst_RecapLast` ; `Back_FromEquipmentTrading_ClearsSales` ;
  `Next_BlockedStep_DoesNotAdvance` ; `EndOfGameSaveTests.FullGame_SavedEqualsFinalDraft` (bande d'exemple, partie
  complète pilotée par le ViewModel : un blessé, une progression, Exploration, achat, recrue) ; `Differences` vide ;
  Historique = même suite de phrases que la version d'avant (attendu recopié d'une exécution sur `v2` avant la tranche).
- [ ] **Étape 2 : échec ; Étape 3 : écrire, supprimer la page VM ; Étape 4 : verts ; XamlC ; E2E ; partie connectée rejouée ; `check.sh` ; Stryker Presentation ≥ 80 %**
- [ ] **Étape 5 : commiter ; mettre à jour CLAUDE.md (section clean code : lot 6 fait) et la spec si un écart a été tranché en cours de route**
