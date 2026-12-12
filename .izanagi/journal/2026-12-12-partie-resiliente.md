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
- Tâche 2 : mineur : LobbyPresenceTests tourne dans l'étape intégration de check.sh (le filtre unitaire ne liste que 4 classes) ; à revoir à la revue de tranche.
- Tâche 2 : mineur (jugement) : FromJson accepte un ticket sans HostName ; le welcome porte le nom de l'hôte (tâche 1), l'appli prévoit un repli « ? ».
- Tâche 2 : terminée (commits ff0b936..a9e35c6, 2 constats notés)
- Décision : la recette à deux appareils de la tâche 3 (étape 3) est faite au test ciblé de la tranche, pas par l'implémenteur, parce qu'elle demande le téléphone réel de l'utilisateur. Si c'est faux : une recette de plus, rien d'autre.
- Tâche 3 : mineur (jugement) : FormPageLayout modifié hors table (TopContent masqué avec son contenu) ; gabarit partagé, à vérifier en recette.
- Tâche 3 : mineur (jugement) : onglet Adversaires garde les points « Connecté » d'avant la coupure chez l'invité qui se reconnecte ; « depuis n min » part de la réception du snapshot (~45 s de retard). À reprendre à la revue de tranche.
- Tâche 3 : mineur (préexistant) : SlowLargeMessage_IsNotASilence instable dans la suite complète (2/3) ; diagnostic lancé.
- Tâche 3 : terminée (commits bb1989e..b954410, 3 constats notés)
- Tâche 1 : diagnostic de SlowLargeMessage_IsNotASilence : test fragile sous charge (pauses de planification de 0,3-0,94 s du processus de test, relais dans le même processus), pas un défaut du code. Décision : marge de silence à 3 s dans les tests de transfert lent et LobbyResilienceTests hors parallélisation, parce que les pauses mesurées approchent 1 s. Si c'est faux : tests réseau un peu plus longs.
- Tâche 1 : tour de correction 2/3 (1 traité, 0 ouvert : instabilité de SlowLargeMessage, marge de 3 s et tests réseau hors parallélisation, commits 05f7576..03d0cfe)
- Tâche 1 : mineur (jugement) : le test ..._WhenTheTestProcessStalls protège la marge de délai plus que le code (~20 s) ; à trancher avec l'utilisateur.
- Tâche 1 : mineur (jugement) : couche intégration de check.sh passée de ~46 s à ~1 min 50 s.
- Revue tranche 1, tour 1 (niveau eleve) : Standards 0 Important / 2 Nit / 5 Jugement ; Spec 1 Important / 1 Nit / 3 Jugement ; Sécurité 2 Jugement. Important corrigé (LobbyPresenceTests et CaptureLedgerTests en unitaire) et Nit du nom de test, commit 7907829. Jugements soumis à l'utilisateur.
- Revue tranche 1 : écartés par le relecteur Spec : Seq/Ack (nécessaires au point de revue 3), délais des tests (raisons tenables), FromJson sans HostName (repli dans l'appli).
- Revue tranche 1 : décisions de l'utilisateur sur les jugements : jeton en clair → chiffrer (nouvelle tranche 2, décision 19 de la spec, plan renuméroté) ; Quitter pendant une coupure → essai rapide (décision 20) ; remaniements Standards → maintenant ; retouches laissées à Claude : présence masquée pendant la reconnexion, test de famine retiré, GameResultAgreementTests en unitaire, « depuis n min » inchangé. Occupation durable d'une place (sécurité 2) : acceptée, c'est la décision 3 ; « Retirer » arrive en tranche 3.
- Revue tranche 1 : corrections du tour 2, commits 6cedd0c..ea8733a.
- Revue tranche 1, tour 2 (niveau eleve) : Standards 0 Important / 2 Jugement (triplet verrou/lien/file passé à PingIfIdleAsync ; WarbandId mis à 0 deux fois dans LobbyClient) ; Spec 0 ; Sécurité 0. Revue convergée en 2 tours, niveau eleve ; check.sh --host --complet vert (619 unitaires, 298 intégration). Reste : relecture du diff par l'utilisateur.
- Test ciblé tranche 1 (PC hôte + Redmi, 2026-12-12) : coupures de 60 s en salle d'attente et en Fin de partie, bandeaux des deux côtés, retour sur la place, offre de rançon envoyée pendant la coupure reçue puis payée, présence masquée pendant la reconnexion, « De retour dans la partie ». Aucun retour à traiter.
- Tranche 1 : fusionnée, 2 tours de revue, niveau eleve
