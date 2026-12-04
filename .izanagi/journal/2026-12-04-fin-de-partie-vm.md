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
