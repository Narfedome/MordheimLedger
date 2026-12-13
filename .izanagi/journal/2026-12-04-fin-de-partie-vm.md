# Journal, plan : docs/plans/2026-12-04-fin-de-partie-vm.md

## Tranche 1 : contrôles avant la première tâche

- Tâches 1/2 : partagent `MordheimLedgerApp.Presentation.csproj` (créé en 1, étendu en 2) ; aucune interface commune. RAS.
- Tâches 2/3 : 3 consomme `WarbandSnapshot.LoadAsync`, `WarbandDraft`, `EndOfGameSession` produits par 2, et modifie à nouveau `EndOfGamePageViewModel.cs` et `.Reserve.cs`. Signatures concordantes.
- Tâches 3/4 : le filtre Stryker de 4 nomme `EndOfGameSaveTests` (créé en 3) et `Tests.Presentation` (namespace des tests de 1-3). Concordant.
- Tâche 1 : tests (`AppTextTests`) concordent avec `AppText` ; crée le projet que 2-4 étendent.
- Tâche 2 : tests concordent ; `ReserveStage` supprimé au profit de `DraftStage` : toutes ses lectures dans la page sont dans `.Reserve.cs`, `.cs` et les étapes qui appellent `BuildReserve(ReserveStage.X)`.
- Tâche 3 : `ReserveSaveStep.Create(IPostBattleTradingService, WarbandSnapshot)` : l'interface existe dans `Core/Services/PostBattleTradingService.cs` (`ApplyReserveAsync(int, IReadOnlyList<StashLine>, IReadOnlyList<StashLine>)`). Concordant.
- Tâche 4 : outillage seul ; sa dernière étape (vérification obligatoire sur `v2`) touche la protection de branche : je la poserai à l'utilisateur, pas à l'implémenteur.
- Décision : les commits de tâche restent sur la branche locale de la tranche et l'utilisateur relit le diff complet de la tranche avant la PR (niveau élevé), parce que CLAUDE.md exige sa relecture avant tout commit publié et que le flux commite par tâche. Si c'est faux : il faudra réécrire l'historique local de la tranche avant la PR.

## Tranche 1

Tâche 1 : mineur : un avertissement du premier build Windows n'est pas nommé dans le rapport (à nommer au build Windows de la fin de tranche).
Tâche 1 : mineur : `AppTextTests` change `AppText.Instance.Language`, un singleton global, alors que xUnit lance les classes de test en parallèle.
Décision : tout test qui lit ou change la langue de `AppText` rejoint une collection xUnit `[Collection("AppText")]` sans parallélisme (`DisableParallelization = true`), à poser dès la première tâche qui en ajoute un. Parce que les tests de ViewModels liront des phrases pendant qu'`AppTextTests` passe en anglais. Si c'est faux : des échecs au hasard en CI.
Tâche 1 : mineur : le satellite `en` n'est vérifié que dans `bin/` ; l'affichage en anglais sous Android reste à confirmer au test de la tranche.
Tâche 1 : terminée (commits 46e02a0..2034fa3, 2 constats notés)
Décision : en tâche 2, la trésorerie du brouillon est recopiée par un contributeur `Final`, mais les lectures du solde dans la page restent sur son propre `TreasuryInput`, parce que « Céder du matériel » fait boucler réserve → trésorerie → réserve si le solde passe par `Draft(Final)`. Si c'est faux : le brouillon et la page pourraient montrer deux soldes ; le test d'égalité de la tranche 2 le verrait.
Tâche 2 : tour de correction 1/3 (1 traité, 0 ouvert : test de NotifyDecisionsChanged, commits c785af3..61f7e41)
Tâche 2 : mineur : `WarbandSnapshot.LoadAsync` sans test propre ; couvert par `EndOfGameSaveTests` de la tâche 3 (relecture après Terminer).
Tâche 2 : mineur : le constructeur de la page démarre une session sur un instantané vide (remplacée à `InitializeAsync`) ; le contributeur `Final` de trésorerie n'est lu par personne jusqu'à la tranche 2.
Tâche 2 : mineur : `GetWarbandAsync`/`GetGameItemUsesAsync` lus deux fois à l'ouverture ; `Draft(Final)` recalcule `TreasuryInput` à chaque lecture de `ReallocationCarriers`.
Tâche 2 : terminée (commits 418c815..61f7e41, 3 constats notés)
Décision : en tâche 3, `MauiEndOfGameDialogs` est construit par une fabrique de la page (pas enregistré comme `IEndOfGameDialogs`) et `BaseViewModel.Loading` passe en `protected init` / `CurrentPage` en `internal`, parce que la page et ses dialogs doivent partager le même `LoadingService` (transient) pour que le voile s'affiche à Terminer. Si c'est faux : un consommateur qui demanderait `IEndOfGameDialogs` au conteneur échouerait ; à revoir quand `EndOfGameWizardViewModel` sortira de la page (tranche 11).
Tâche 3 : mineur : `WarbandDraftComparison` compare la réserve par (objet, matériau, quantité) sans `FoundValueOverride` (conforme au plan) ; à ajouter quand la comparaison s'étend (tranche 2), le garde-fou de la spec visant toute divergence.
Tâche 3 : mineur : `Exit()` appelle encore `Shell.Current.GoToAsync("..")` en direct ; à passer par `IEndOfGameDialogs.CloseAsync` quand la navigation sort de la page.
Tâche 3 : mineur : Terminer (voile, fermeture, message d'erreur) non joué sur appareil ; au test E2E de la tranche.
Tâche 3 : terminée (commits 734f1f4..2d25576, 4 constats notés)
Décision : en tâche 4, `EquipmentPick` reste dans le `mutate` de Presentation malgré 11 survivants non équivalents, parce qu'aucune couture convenue ne l'atteint avant la tranche Recrutement (10), qui le déplace dans un ViewModel testé. Si c'est faux : une PR qui ne modifie que `EquipmentPick` avant la tranche 10 ferait échouer « Mutation (Presentation) » (`--since`) ; parade : ajouter ses tests à cette PR.
Tâche 4 : mineur : `Opening_LeavesOutItemsTakenFromTheReserveForTheGame` appelle `WarbandSnapshot.LoadAsync` en direct, hors des coutures listées ; le survivant `WarbandSnapshot.cs:18` (GameInProgress false avec GameItemUse restants) se tuerait par un second cas.
Tâche 4 : mineur : `Differences_ReportLinesTheSaveDidNotWrite` vérifie surtout `WarbandDraftComparison` (étapes vides).
Tâche 4 : mineur : score local 84,50 % (marge mince) ; premier passage CI et ajout aux vérifications obligatoires de `v2` (par l'utilisateur) à faire.
Tâche 4 : terminée (commits b708c81..9307f35, 4 constats notés)
Correctif du journal : `[Collection("AppText")]` n'a pas été posé (la décision de tâche 1 le disait) ; pas de course aujourd'hui, `AppTextTests` est la seule classe qui change `AppText.Language`. À poser si une seconde classe la change.
Tâche 4 : étape 2 décochée : commit fait, demande d'ajout de « Mutation (Presentation) » aux vérifications obligatoires de `v2` en attente du premier passage CI.
Revue tranche 1, tour 1 : Sécurité 0 constat ; Standards 0 Important, 4 Jugement, 7 Nit (mineurs du journal confirmés) ; Spec 0 Important, 4 Jugement. Nits laissés (aucun ne tient en une ligne isolée).
Décision (utilisateur) : trésorerie lue depuis le brouillon et comparaison étendue (trésorerie + `FoundValueOverride`) en tranche 2.
Décision (utilisateur) : les étapes d'enregistrement passent à un enum dès la tranche 1 (contrôle à la compilation).
Décision (utilisateur) : une seule liste de langues, `LocalizationService` reprend `AppText.SupportedLanguages`, dès la tranche 1.
Décision (utilisateur) : `EquipmentPick` change d'espace de noms à la tranche Recrutement (10).
Revue tranche 1 : acceptés sans changement : fichiers hors liste (`BaseViewModel`, `MauiProgram`), `MauiEndOfGameDialogs.ShowInfoAsync` qui refait `BaseViewModel.ShowInfoAsync` (reprise à la tranche 11).
Revue tranche 1, tour 2 : Sécurité 0 ; Spec 0 ; Standards 0 Important, 2 Jugement (ordre écrit deux fois enum/Names ; liste de langues modifiable), tranchés par l'utilisateur : `Names = Enum.GetValues<SaveStepName>()`, langues en `IReadOnlyDictionary` (commits 3654b3e..0d1963f, relus par moi : changement mécanique, check.sh vert).
Revue tranche 1 : convergée en 2 tours, niveau retenu élevé (chemins sensibles), 0 constat écarté, aucune issue ouverte.
Correction : l'utilisateur a relu le diff de la tranche 1 et autorisé la PR.
Décision : le job « Mutation (Presentation) » de la PR #97 est rouge (77,67 %, après les commits de revue 4ba4e59/0d1963f) ; des tests unitaires directs sur `EquipmentPick` sont permis dès maintenant pour tuer ses survivants, parce que la marge du seuil de 80 % ne tient pas sans eux. Si c'est faux : ces tests seront à déplacer à la couture du Recrutement en tranche 10.
Tranche 1 : CI rouge corrigée (commit 4ad1ba3, tests EquipmentPick + SupportedLanguages, Stryker Presentation local 93,20 %, check.sh vert) ; E2E sur émulateur : 4 scénarios verts (« Mort du chef » rejoué seul après une interférence de Resonance sur le même émulateur), anglais affiché sous Android.
Tranche 1 : fusionnée, 2 tours de revue, niveau eleve
Tranche 2 : contrôle : tâches 5 et 6 partagent `MercenaryStepsViewModel` (5 le produit avec ses contributions `BeforeSales` et ses SaveStep, 6 rebranche les vues dessus et étend `WarbandDraftComparison`) : cohérent, les noms publics liés par les vues restent ceux de la page.
Tranche 2 : contrôle : tâche 5, tests unitaires sur le ViewModel, fichiers créés/déplacés cohérents avec la tâche 6 (vues sous `Features/Warbands/EndOfGame/Steps/`).
Tranche 2 : contrôle : tâche 6, test d'intégration Mercenaries_SavedEqualsFinalDraft cohérent avec l'extension de la comparaison.
Décision : en tranche 2, la trésorerie de la page est lue dans le brouillon (décision utilisateur de la revue de tranche 1) ; pour casser la boucle réserve → trésorerie → réserve de « Céder du matériel », un contributeur d'un stade ne lit que `Draft` d'un stade antérieur (la Poignée d'Or, au stade `BeforeSales`, règle sa dette sur l'or et la réserve de `Draft(AfterExploration)`). Si c'est faux : le solde affiché à la Poignée d'Or ignorerait des achats d'un stade ultérieur, comme aujourd'hui (la dette est réglée avant les ventes).
Décision : `WarbandDraftComparison` compare aussi `FoundValueOverride` des lignes de réserve en tâche 6 (décision utilisateur de la revue de tranche 1). Si c'est faux : un test plus strict qui pourrait échouer sur une valeur trouvée non écrite.
Tâche 5 : question de l'implémenteur (6 points, rapport tache-5.rapport.md), réponses :
Décision : Q1 = B, interface provisoire `IMercenaryRoster` implémentée par la page (vivants, chef, mort au duel), parce que la forme des guerriers dans le brouillon revient à la tranche 4 et qu'il ne faut pas l'engager ici. Si c'est faux : une interface à retirer en tranche 4/5.
Décision : Q2 oui (chef exposé en `Warrior`, carte liée à la page jusqu'à la tranche Blessures) ; Q3 oui (`Load(MercenaryCatalog)` rempli par la page, `EquipmentQuantityChip` dans Presentation) ; Q4 oui (entrées provisoires `FreeHiredSwordId`, `IsPersonaRecruitedThisGame`) ; `PickHiredSwordAsync` n'est pas ajouté à `IEndOfGameDialogs` dans cette tranche (il ne sert qu'à Exploration, tranche 7), écart au plan ; Q5 oui (record `ConnectedOpponent(PlayerName, DramatisPersonaKeys)`).
Décision : Q6 oui, la page contribue la trésorerie d'Exploration à `AfterExploration` et la Poignée d'Or lit `Draft(AfterExploration)`, parce que le livre règle la Poignée d'Or avant le commerce et que c'est la seule façon de casser la boucle sans garde. Si c'est faux : changement visible seulement en revenant à la Poignée d'Or après recrutement/achat/vente (les dépenses ne réduisent plus son or disponible) ; à signaler à l'utilisateur à la revue de la tranche.
Tâche 5 : mineur : changement visible accepté par Q6 (or de la Poignée d'Or sur `Draft(AfterExploration)`, revenir après recrutement/achat/vente ne le change plus) : à faire trancher par l'utilisateur à la revue de la tranche.
Tâche 5 : mineur : `IConnectedGame.Changed` relayé par `LobbyConnectedGame` mais écouté par personne (comportement inchangé : cartes construites à l'ouverture) ; point de revue 5.
Tâche 5 : mineur : 40 tests de caractérisation écrits après le code pour la mutation ; `ShowHiredSwordToRecruitDetail` (code mort) supprimé.
Tâche 5 : mineur : test d'intégration trésorerie (décision 9) et partie connectée rejouée (décision 11) attendus en tâche 6.
Tâche 5 : terminée (commits 7524d6c..b0cd47f, 4 constats notés)
Tâche 6 : mineur : `Mercenaries` réaffecté sans notification (constructeur puis InitializeAsync) alors que 4 vues y lient leur BindingContext ; sans effet aujourd'hui (Résultat est la première étape).
Tâche 6 : tour de correction 1/3 (1 traité, 0 ouvert : XC0025 nouveau de la carte du chef, retour à la liaison sur la page ; non commité, en attente de la relecture de l'utilisateur)
Tâche 6 : mineur : dans `PairDuelStepView`, le BindingContext `Mercenaries` est posé sur la liste des duels et non sur la racine (carte du chef sur la page, Q2) : écart au plan à faire valider à la revue.
Tâche 6 : mineur : `AppSession` (UITests) ne passe pas `udid` à Appium ; avec un téléphone branché, l'E2E vise le téléphone (refusé 4 fois, rien installé). Correctif d'une ligne hors tâche.
Tâche 6 : mineur : commentaires XAML des 4 vues qui citent des partials supprimés en tâche 5.
Correction : l'utilisateur a autorisé le commit de la tâche 6 après le refus du filtre de permissions.
Tâche 6 : terminée (commits e242924..50acbbe, 4 constats notés)
Tranche 2 : revue tour 1 (élevé) : Sécurité 0 ; Standards 1 Important (tests `RefreshRoster_/RefreshTreasury_Notifies…` sur la séquence exacte des PropertyChanged), 2 Jugement (doublon paiement soldes DP/Franc-Tireur ; `IConnectedGame.Changed` sans écouteur), 2 Nit (commentaires périmés, `Mercenaries` sans notification), 1 Préexistant (`udid` UITests) ; Spec 1 Important (Poignée d'Or sur `Draft(AfterExploration)` change aussi en marche avant : recrutement/achat bloqués au lieu de basculer la dette en saisie/duel, vente ultérieure ne permet plus de payer en or), 4 Jugement (BindingContext du duel, `PickHiredSwordAsync`, `Mercenaries` sans notification, test d'égalité sans or versé ni saisie).
Décision : l'Important Spec du tour 1 (Poignée d'Or sur `Draft(AfterExploration)`, changement visible en marche avant) est accepté par l'utilisateur, « ordre du livre » (décision 17 de la spec, 2026-12-11) ; pas de correction de code.
Décision : le tour de correction 1 traite l'Important Standards (tests de notification) et, parce qu'ils coûtent une ligne ou un test et renforcent le filet de la tranche suivante, la notification de `Mercenaries` et un cas corruption payée en or + saisie dans le test d'égalité. Les commentaires périmés, le doublon des soldes et `IConnectedGame.Changed` restent mineurs pour la revue de jalon. Si c'est faux : un tour un peu plus long.
Tranche 2 : revue tour de correction 1/3 (3 traités, 0 ouvert : tests de notification en Superset, `Mercenaries` notifiée, test d'égalité Poignée d'Or or + saisie ; commit 67b1b3f, deux corrections dans l'arbre, commit refusé par le filtre). Revue convergée.
Correction : l'utilisateur a autorisé les deux commits de la correction de revue refusés par le filtre (jusqu'à 168e53f).
Tranche 2 : fusionnée, 1 tour de revue, niveau élevé
Correction : l'utilisateur fait reprendre ce jalon à la tranche 3 depuis la session de la Partie connectée résiliente (worktree inspiring-lewin-8e9454), dont la tranche 5 attend les tranches 3 et 5 de ce jalon.
Tranche 3, contrôle avant tâches : tâches 7 et 8 partagent les vues Result/ScenarioRewards/SingleUse et la page (7 crée `ResultStepsViewModel` et expose `Result` avec des passe-plat provisoires ; 8 rebranche les vues et retire les passe-plat) : séquentielles, pas de conflit. Tâche 7 : tests unitaires à la couture du ViewModel et de `Draft` ; tâche 8 : test d'intégration `Result_SavedEqualsFinalDraft`. Tâche 7 : base a931647.
Décision : la base de la tranche reste jalon/fin-de-partie sans y fusionner master (v2 y est déjà fusionnée depuis, et la Partie connectée résiliente n'y est pas encore), parce que la mise à jour de la branche du jalon depuis master est une opération à part, à faire avant la PR vers master. Si c'est faux : des conflits plus gros à la fin du jalon, en particulier sur `EndOfGamePageViewModel.Connected.cs` et `LobbySession`.
Tâche 7 : mineur : Jugement — objets du scénario versés au stade BeforeSales (comme l'ancien `ReserveGains`) et non AfterInjuries comme le dit l'interface du plan ; or et pierre du scénario à AfterInjuries. Le plan se contredit (nom du test « BeforeSales ») ; gardé, parce qu'à AfterInjuries la Poignée d'Or pourrait saisir ces objets (changement visible, plantage).
Tâche 7 : mineur : Jugement — `IConnectedGame` gagne aussi `LocalPlayerId`, `Players`, `PlayerNameOf` ; `GameResult.ChosenBy` ignoré par `LobbyConnectedGame.ProposeResultAsync` ; `.Gains.cs` déplacé en partie seulement.
Tâche 7 : mineur : Jugement — mot du résultat dans la phrase d'Historique relu dans la langue courante (avant : libellé figé à l'ouverture) ; conforme au point de revue 4, visible seulement si la langue change pendant l'assistant.
Tâche 7 : tour de correction 1/3 (1 traité, 0 ouvert : survivants de mutation tués ou déclarés équivalents, 97,39 % sur les fichiers de la tâche ; `MaterialChoice*.cs` ajouté au `mutate` de Presentation, commits 8cd993e..5d2026a)
Tâche 7 : mineur : `--since` de Stryker ne teste aucun mutant dans un worktree git : mesure faite par un passage complet filtré ; le comportement du job CI en `--since` reste à observer sur la PR.
Tâche 7 : mineur : `SingleUse_AutoRoll_ReachesEveryFace` dépend de `Random.Shared` (échec < 1e-20).
Tâche 7 : terminée (commits a931647..5d2026a, 5 constats notés)
Tâche 8 : base 8edf7c8.
Tâche 8 : mineur : Jugement — `Result_SavedEqualsFinalDraft` ajoute lui-même la phrase de résultat avant les SaveStep : il ne vérifie pas que la page la met en premier dans `ApplyEndOfGameAsync` (couvert à l'extraction de la page, tranche 11).
Tâche 8 : mineur : trois passe-plat restent sur la page (`SelectedResult`, `HasScenarioRewardsRecap`, `ScenarioRewardsRecapLines`), lus par la vue Récap (tranche 11) ; liaisons RelativeSource vers `ResultStepsViewModel` non compilées, à vérifier sur appareil.
Tâche 8 : terminée (commits 8edf7c8..f1ffda4, 2 constats notés)
Revue tranche 3, tour 1 : niveau retenu élevé (risk.sh). Standards : 2 Important (assertion de phrase d'Historique qui relit ce que le test a écrit ; test qui exige qu'une méthode ne soit pas appelée), 1 Nit (variable `weapons`), 5 Jugement. Spec : 0 Important, 7 Jugement, 1 Nit. Sécurité : rien. Importants et Nit renvoyés à l'implémenteur de la tâche 8 ; Jugements présentés à l'utilisateur.
Revue tranche 3 : écarté (Spec) : `--since` de Stryker dans un worktree — limite d'outillage, pas un défaut du code.
Décision (utilisateur) : revue de tranche 3, trois Jugements à corriger dans la tranche — un seul filtre `IsWeapon`, phrases des conséquences après la bataille fournies par `ResultStepsViewModel` au Récap, `ProposeResultAsync(string? winnerPlayerId)`.
Décision (utilisateur) : revue de tranche 3, écarts acceptés tels quels — objets du scénario à BeforeSales ; `IConnectedGame` plus large (LocalPlayerId, Players, PlayerNameOf) ; mot du résultat dans la langue courante ; trois passe-plat jusqu'à la tranche 11 ; `IResultRoster`/`MaterialChoices` hors liste du plan ; pierre magique comparée dès maintenant.
Revue tranche 3 : non retenu (Standards, Jugement) : résultat repéré par index dans `ResultOptions` — motif repris de l'ancien code ; Nit `SingleUse_AutoRoll_ReachesEveryFace` (Random.Shared) — probabilité d'échec négligeable.
Revue tranche 3, tour 1 : Importants et Nit corrigés (commit 9ce1e9d).
Revue tranche 3, tour 2 : 0 Important (Standards : 2 constats du tour 1 traités, 1 Nit ; Spec : traités, 1 Nit ; Sécurité : rien). Nit commun (commentaire périmé de `LobbyConnectedGame.ProposeResultAsync`) corrigé par le coordinateur. Contrôlé hors diff : la page met toujours `Result.ResultHistorySentence()` en tête de `context.Sentences` (`EndOfGamePageViewModel.cs:1189`).
Revue tranche 3 : convergée en 2 tours, niveau retenu élevé, 3 constats écartés ou non retenus (notés), aucune issue ouverte.
