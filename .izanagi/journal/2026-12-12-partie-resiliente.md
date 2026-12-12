# Journal, plan : docs/plans/2026-12-12-partie-resiliente.md

## Tranche 1 — contrôles

- Tâches 1 et 2 partagent `LobbyProtocol.cs` et `LobbyRejoinTicket` : la tâche 1 crée le record (champs), la tâche 2 y ajoute ToJson/FromJson/IsFor. Concordant.
- Tâches 2 et 3 : la tâche 3 consomme `LobbyPresence.Compare` et `PresenceNotice` de la tâche 2. Concordant.
- Tâche 1 : tests d'intégration sur `CuttableRelay` (créé dans la même tâche) ; les signatures Start/JoinAsync changent, `LobbyTests` est adapté dans la tâche. Concordant.
- Tâche 2 : tests unitaires sur des `LobbySnapshot` construits à la main. Concordant.
- Tâche 3 : pas de test (appli MAUI) ; recette à deux appareils. Concordant avec le plan.
- Décision : `LobbyClient.WithWarband(int)` renvoie un nouveau ticket sans muter le client, parce que le ticket est un record immuable. Si c'est faux : la tâche 6 garde le ticket complété elle-même, sans coût.
- Tâche 1 : mineur : Seq/Ack portés par ping/hello/welcome en plus de l'interface du plan (justifié par le point de revue 3, à signaler à l'utilisateur).
- Tâche 1 : mineur : SlowLargeMessage (1 s) et Rejoin_WhileOldConnectionHalfOpen (30 s) s'écartent des délais du brief, raisons tenables.
- Tâche 1 : tour de correction 1/3 (1 traité, 0 ouvert : refus d'un retour testé après Quitter et pendant la reconnexion, commits f9ae40f..05f7576)
- Tâche 1 : mineur : le nom « AndStopsRetrying » n'est pas vérifié par le test (comportement juste).
- Tâche 1 : terminée (commits 9e5b6aa..05f7576, 3 constats notés)
