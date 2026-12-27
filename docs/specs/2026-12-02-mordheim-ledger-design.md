# Mordheim Ledger — spec

Spec des jalons conduits avec Izanagi. Le contexte produit et l'historique des versions sont dans
[ROADMAP.md](../../ROADMAP.md) ; les décisions techniques antérieures, dans [CLAUDE.md](../../CLAUDE.md).
Une section par jalon.

## Jalon « Fin de partie en ViewModels d'étape »

### But et raison

La Fin de partie (wizard après une partie) est aujourd'hui **une seule classe**, `EndOfGamePageViewModel`, découpée en
35 fichiers `partial` (~9 000 lignes) dans la tête MAUI, à laquelle les 33 vues d'étape (`Steps/*.xaml`) se lient
toutes directement. Toutes les étapes ont été vérifiées à la main ; le comportement est le bon.

Le but est de la rendre **plus simple, lisible, et testable par chacun des types de tests du projet** : tests xUnit
(unitaires et d'intégration sur base temporaire), tests de mutation (Stryker) et test de bout en bout (Appium). Aujourd'hui
seul le test E2E couvre le câblage du wizard, parce que `MordheimLedgerApp.Tests` ne référence que Core et que la CI
(tests, Stryker) tourne sous `ubuntu-latest`, sans MAUI.

Le principe qui doit tenir partout : **une seule source de vérité, malléable**. La session tient une bande ; chaque
étape la modifie en ajoutant ou retirant selon les options choisies ; revenir en arrière défait proprement ce que
l'étape avait apporté ; rien n'est écrit en base avant Terminer.

### Buts

1. Un ViewModel par groupe d'étapes, qui ne reçoit que la session et ses propres services. `EndOfGamePageViewModel`
   ne garde que la navigation (`StepKind`, `WizardStep`) et l'ordre des écritures à Terminer.
2. Une `EndOfGameSession` qui tient l'instantané d'ouverture de la bande et les décisions de chaque groupe, et expose
   la bande projetée à un stade donné (le **brouillon**, voir § Brouillon).
3. Ces ViewModels, la session et le brouillon vivent dans un nouveau projet sans MAUI, testable sous Linux.
4. Chaque groupe extrait arrive avec ses tests, dans `MordheimLedgerApp.Tests` (décision 7) : il est piloté sans l'appli (choix, blocage de Suivant, lignes
   reconstruites au retour en arrière, décisions transmises à l'écriture).
5. Un test d'intégration rejoue une Fin de partie sur une base temporaire et vérifie que la bande en base après
   Terminer est égale au brouillon final. Il arrive dès la première tranche (réserve), la trésorerie dès la deuxième, et s'étend à chaque groupe (décision 9).
6. Le test E2E « partie complète » passe après chaque groupe.

### Hors périmètre

- Tout changement visible : mêmes écrans, mêmes textes, même ordre des étapes, mêmes phrases d'Historique.
- La mise en page des vues : elles ne changent que leur liaison (`x:DataType`, `BindingContext`).
- Les services Core d'écriture de la Fin de partie (`InjuryService`, `AdvancementService`, `ExplorationRewardService`,
  `PostBattleTradingService`, `RosterChangeService`, `PostBattleSequenceService`, `LeaderSuccessionService`,
  `SingleUseService`, `WarriorDepartureService`) et les règles déjà dans `Core/Rules` : réutilisés tels quels.
- Les autres écrans (assistant de création, fiche, Codex), même s'ils profiteraient de la traduction injectée.
- Aller sur `master` : le jalon vit sur `v2` (décision 2).

### Ce qui serait un échec, même si tout compile

- L'assistant qui se fige ou perd un choix quand on revient en arrière, en particulier les lignes qui se reconstruisent
  quand l'état hors de combat ou tué change, et les Hommes de main promus.
- Une écriture qui part dans un autre ordre qu'aujourd'hui (l'Exploration avant la promotion, la réserve en dernier,
  les objets à usage unique consommés à la toute fin…).
- Une deuxième source de vérité qui réapparaît : une étape qui garde sa propre copie d'un guerrier, de la réserve ou
  de la trésorerie au lieu de lire le brouillon.
- Une partie connectée (lot 4b : captifs négociés, résultat partagé, Poignée d'Or ciblée) qui ne fonctionne plus.

### Contraintes

- Branche de départ et cible des PR : `v2` (décision 2). `v2` se met à jour depuis `master` par rebase.
- Le nouveau projet est en `net10.0`, sans `UseMaui`, et ne référence que Core et CommunityToolkit.Mvvm : il doit compiler
  et se tester sous `ubuntu-latest` (jobs « Tests (Core) » et « Mutation (Stryker) » de `.github/workflows/ci.yml`).
- Stryker : `MordheimLedgerApp.Tests/stryker-config.json` ne mute qu'un projet (`MordheimLedgerApp.Core.csproj`). Le
  nouveau projet a besoin de sa propre passe, avec le même seuil (80 %) en `--since` sur la branche cible.
- La passe Stryker complète dépasse déjà la limite CI de 120 min (2 h 43) : la passe du nouveau projet ne doit pas
  s'ajouter au même job.
- L'E2E (`MordheimLedgerApp.UITests`) repère les contrôles par `AutomationId` : aucun ne doit changer.
- `LocalizationService` (textes `Loc[...]`, 316 usages dans la Fin de partie) et les dialogs/sélecteurs (moins de 10
  points d'appel) vivent dans l'appli : le nouveau projet ne les connaît que par interface. Les fichiers de textes
  (`AppStrings*.resx`) passent dans Presentation, pour que les tests voient les vraies phrases (décision 8).
- Le job Stryker de Presentation devient une vérification obligatoire de `v2` dès qu'il est vert (décision 10).
- La partie connectée est rejouée (émulateur + joueur simulé sur le PC) au test des tranches Résultat, Blessures et
  Mercenaires, et au test du jalon (décision 11).
- Règles du dépôt : commits courts, rien n'est commité sans relecture de l'utilisateur, recette Android avant de
  demander un commit (CLAUDE.md).

### Approches considérées

- **ViewModels restés dans la tête MAUI, tests qui référencent l'appli.** Écartée : les tests deviendraient Windows
  seulement et Stryker ne pourrait pas muter ce code (CI sous Linux).
- **A. Nouveau projet `MordheimLedgerApp.Presentation`** (`net10.0`, CommunityToolkit.Mvvm, référence Core) : session,
  brouillon, ViewModels de groupe, `WarriorOutcomeRow` et les entrées d'étape ; interfaces pour la traduction et les
  dialogs, implémentées par l'appli. Coût : un projet à câbler (solution, CI, Stryker) et le passage des `Loc[...]`
  par l'interface, surtout mécanique. Gain : l'objet que les vues utilisent est testé tel quel ; Core reste sans
  notion d'écran.
- **B. ViewModels dans Core.** Même gain sans nouveau projet, mais Core porterait des ViewModels et des clés de texte,
  contre sa raison d'être (modèles, données, services, règles). Écartée.
- **C. Logique en Core, ViewModels minces dans l'appli.** Deux classes par groupe plus le code de relais ; les liaisons
  et reconstructions de lignes, ce qui casse le plus, resteraient couvertes par l'E2E seulement. Écartée.

**Retenue : A** (décision 3).

### Brouillon : une seule source de vérité

Le modèle existe déjà pour la réserve (`EndOfGamePageViewModel.Reserve.cs`, décision du 2026-09-25) : elle n'est jamais
mutée par une étape, elle est **recalculée** à partir de l'instantané d'ouverture et des décisions de toutes les étapes,
dans l'ordre du livre, et chaque étape la lit à son stade (`ReserveStage`). Une décision qui vise un élément précis
retient sa clé ; quitter une étape par Précédent annule les décisions qui pourraient pointer vers un élément disparu.
La trésorerie suit déjà ce principe (`Core/Rules/PostBattleTreasury`).

Le jalon l'étend à **toute la bande** :

- `EndOfGameSession` garde l'instantané d'ouverture (guerriers, réserve, trésorerie, pierre magique, et ce que le
  chargement prépare déjà, comme les objets pris pour la partie) et les décisions publiées par chaque groupe.
- `Draft(stage)` rend la bande projetée à un stade : guerriers (XP, blessures, progressions, promus, recrues, renvois,
  départs), réserve, trésorerie, pierre magique. Le brouillon est recalculé, jamais muté sur place.
- Chaque ViewModel de groupe lit le brouillon à son stade et ne publie que ses décisions ; il ne garde aucune copie
  d'un guerrier, de la réserve ou de la trésorerie.
- Revenir en arrière = retirer ou corriger des décisions. Une décision devenue sans objet (guerrier mort entre-temps,
  objet disparu de la réserve) est **ignorée** par la projection, pas effacée : elle revient si son objet revient. Seules
  les étapes qui l'annulent déjà en quittant par Précédent (Achat/Vente, Réallouer) continuent de l'annuler ; le
  comportement actuel de chaque étape est relevé au plan (décision 12).
- **Écriture à Terminer** (décision 5) : inchangée dans son principe. Les décisions partent vers les services Core
  existants, dans le même ordre qu'aujourd'hui, dans la même transaction, avec les mêmes phrases d'Historique. Le
  brouillon sert à l'affichage, aux blocages et aux récapitulatifs.
- **Garde-fou** : le test d'intégration du but 5 compare la bande en base après Terminer au brouillon final (guerriers
  et leurs caractéristiques, XP, blessures, compétences, sorts, équipement porté, réserve, trésorerie, pierre magique).
  Toute divergence entre la projection et l'écriture le fait échouer.

### Groupes d'étapes (proposition)

| Groupe | Partials actuels | Vues |
|---|---|---|
| Résultat | `.cs` (partie résultat), `ScenarioRewards`, `Gains`, `SingleUse` | Result, ScenarioRewards, SingleUse |
| Blessures | `Injury`, `InjuryRecap`, `Captives`, `IndependentOutcomes` | OutOfAction, Injury, PitFight, InjuryRecap, Captives |
| Progression | `Advance`, `Promotion`, `ExperiencePrefill`, `Effects` (partie progression) | Experience, Advance |
| Exploration | `Exploration`, `Apply.Exploration` | ExplorationRoll, ExplorationResult, WyrdstoneSale |
| Commerce | `RareItems`, `EquipmentTrading`, `Reserve`, `Reallocation`, `TomeOfMagic`, `Effects` (Marchandage) | RareItems, RareItemPurchase, EquipmentTrading, EquipmentReallocation, TomeOfMagic |
| Mercenaires | `HiredSwords`, `DramatisPersonae`, `PairEngagement`, `PairDuel` | HiredSwords, DramatisPersonae, PairEngagement, PairDuel |
| Recrutement | `Recruitment`, `Roster`, `Dismissal`, `LeaderSuccession`, `Apply.Recruitment` | AvailableVeterans, DismissWarriors, LeaderSuccession, RecruitHeroesCount, RecruitHeroDetail, RecruitHenchmenCount, RecruitHenchmenEquipment, RecruitHenchmenNames, RecruitVeteranTopUp |
| Récap | `Recap`, `PostBattle` | Recap |

`Connected` (partie connectée) touche Résultat, Blessures (captifs) et Mercenaires (Poignée d'Or) : il suit ces
groupes, sans rien changer à son comportement. `Apply.WarriorOutcomes` et `Apply.PostBattleSequence` se répartissent
entre les groupes dont ils écrivent les décisions. `WarriorOutcomeRow` passe dans le nouveau projet ; ses calculs de
paliers et de blessures qui sont des règles du livre vont dans `Core/Rules`.

### Décisions

Décisions de l'utilisateur :

1. 2026-12-04 — Le jalon vise un code plus simple, lisible et testable par chacun des types de tests du projet ; toutes
   les étapes ont déjà été vérifiées à la main, aucun changement de comportement n'est attendu.
2. 2026-12-04 — Le jalon part de `v2` et ses PR ciblent `v2` (pas `master`) : la Fin de partie connectée n'existe que
   sur `v2`, on ne découpe qu'une fois la version complète.
3. 2026-12-04 — Approche A : nouveau projet `MordheimLedgerApp.Presentation`, sans MAUI.
4. 2026-12-04 — Une seule source de vérité, malléable : une bande que chaque étape modifie (ajoute, retire selon les
   options), enregistrée à la fin. Étendu à toute la bande sur le modèle de la réserve (§ Brouillon).
5. 2026-12-04 — À Terminer, on écrit les décisions par les services Core existants (option 1), avec un test
   d'intégration qui vérifie que la bande en base est égale au brouillon final ; pas d'écriture par différence du
   brouillon.

6. 2026-12-04 — La bande projetée s'appelle le **brouillon** (`Draft` dans le code) ; « valeur projetée » reste le nom
   de la valeur de bande du brouillon final au récap. « Aperçu » et « bande projetée » sont à éviter (`CONTEXT.md`).
7. 2026-12-04 — Les tests de Presentation vont dans `MordheimLedgerApp.Tests`, qui référence aussi Presentation : un
   seul `dotnet test`, job « Tests (Core) » inchangé, base temporaire et services Core déjà câblés.
8. 2026-12-04 — Les textes (`AppStrings.resx`, `AppStrings.en.resx`) passent de l'appli à Presentation ;
   `LocalizationService` les lit depuis là et implémente l'interface de traduction. Les tests voient les vraies phrases
   (français et anglais), ce qui permet de vérifier l'Historique et les messages hors de l'appli. Écarté : un faux qui
   rend la clé, qui ne vérifierait que les clés.
9. 2026-12-04 — Le test d'égalité base = brouillon arrive dès la première tranche et s'étend à chaque groupe extrait,
   plutôt qu'une fois à la fin. Précisé au plan : la réserve dès la tranche 1, la trésorerie dès la tranche 2, première
   à déplacer des écritures d'or hors de l'appli (en tranche 1, le test n'exercerait pas le vrai code d'écriture).
10. 2026-12-04 — Stryker sur Presentation : job CI à part, « Mutation (Presentation) », en `--since` sur la branche cible,
   seuil 80 %, rendu vérification obligatoire de `v2` dès qu'il est vert sur la première tranche (réglage de la
   protection fait par l'utilisateur, ou par Claude avec son accord explicite).
11. 2026-12-04 — La partie connectée (émulateur + joueur simulé sur le PC, `adb forward`, comme pour le lot 4b) est
   rejouée au test de chaque tranche qui touche `Connected` (Résultat, Blessures, Mercenaires) et au test du jalon.
12. 2026-12-04 — Une décision devenue sans objet est ignorée par la projection, pas effacée ; seules les étapes qui
   l'annulent déjà en quittant par Précédent (Achat/Vente, Réallouer) continuent de l'annuler. Le comportement actuel de
   chaque étape est relevé pendant le plan, pour que chaque tranche le reproduise.

Choix de Claude, à contrôler :

13. 2026-12-04 — Un bug trouvé en cours de route se corrige dans le groupe où il apparaît, avec un test qui le montre
   (comme lors des extractions vers Core), plutôt qu'à part.
14. 2026-12-04 — Le découpage en 8 groupes du tableau ci-dessus, repris du plan clean code (`CLEAN_CODE_PLAN.md`, lot 6)
   et complété des étapes ajoutées depuis (SingleUse, TomeOfMagic, LeaderSuccession, Connected).
15. 2026-12-04 — La traduction passe par une interface (`ILocalizer` ou équivalent) que `LocalizationService` implémente ;
   les dialogs et sélecteurs par une interface propre à la Fin de partie.
16. 2026-12-04 — Le premier groupe extrait est un groupe feuille avec peu d'état partagé (Mercenaires), pour poser la
   session, le brouillon et le câblage du projet avant les gros groupes (Exploration, Recrutement).
17. 2026-12-11 — Seule exception au « aucun changement visible » : « Une Poignée d'Or » se règle dans l'ordre du livre,
   avant le commerce, sur l'or d'après l'Exploration. Les recrutements, achats et ventes qui suivent ne font plus basculer
   la dette en saisie ou en duel ; ils sont limités par l'or qui reste après elle.

Écarts tranchés pendant l'exécution (tranche 11, 2026-12-25) :

18. La partie connectée arrive dans l'assistant par une fabrique `Func<int, IConnectedGame>` : elle dépend de l'id de la bande,
   connu seulement à l'ouverture.
19. Les guerriers de la Fin de partie (lignes, promus, morts, chef survivant) sont tenus par une classe à part,
   `EndOfGameRoster`, qui répond aux interfaces de guerriers de tous les groupes ; ni la page ni l'assistant ne les implémentent.
20. La fiche récapitulative d'un guerrier (`WarriorRecapDialog`) reste dans l'appli, ouverte par `IEndOfGameDialogs` comme les
   autres dialogs : elle ne décide rien.

Décision de l'utilisateur, après la tranche 11 :

21. 2026-12-25 — Une bande a au maximum 6 Héros (Tuomas Pirinen, auteur du jeu, https://mordheimer.net/docs/faqs), sans compter
   les Francs-Tireurs (https://mordheimer.net/docs/campaigns/hired-swords) ni les Dramatis Personae ; un Indisponible compte, un
   mort de la partie libère sa place. Au-delà, une promotion est refusée, un recrutement seulement averti (message ambre qui cite
   l'auteur) ; des promotions qui dépassent la limite par un retour en arrière sont averties de même.
22. 2026-12-25 — Quatre changements visibles faits pendant les tranches sont gardés (accord de l'utilisateur sur les trois premiers) :
   un chef renvoyé ouvre « Nouveau chef » dans la même Fin de partie, et le message « reprend la tête » suit tout chef recruté quand
   un autre la tient ; l'équipement des Francs-Tireurs et des Dramatis Personae ne se vend pas et ils ne portent aucun achat ; la
   valeur projetée du récapitulatif est celle qui sera enregistrée (solde refusée retirée, duo compté en entier) ; un promu dévoré
   par la Fosse ne compte plus dans l'effectif du recrutement ni dans le barème de vente de pierre magique.

### Au choix du constructeur

- Les noms exacts des classes (`EndOfGameSession`, `XxxStepsViewModel`…), des interfaces et des stades du brouillon.
- La forme des décisions publiées par un groupe (objets dédiés, listes typées) et la façon dont la session les ordonne.
- Où vivent `ReserveCollection`, les entrées d'étape (`*Entry`, `*Row`) : dans Presentation, ou dans Core quand elles ne
  portent que des règles.
- La façon de câbler la passe Stryker du nouveau projet (config à part, job à part), dans le respect des contraintes.
- L'ordre des groupes après le premier, tant que chaque groupe arrive avec ses tests et que l'E2E passe.

## Jalon « Partie connectée résiliente »

### But et raison

La recette multijoueur 2.0 du 2026-12-12 (PC Windows, téléphone réel, joueur simulé ; rapport « Recette multijoueur
2.0 » sur claude.ai) a montré que la partie connectée tient tant que rien ne se coupe : une coupure de Wi-Fi fait perdre
la partie pour de bon (le joueur ne peut plus revenir, il finit seul), les départs ne sont annoncés à personne, et un
échange qui arrive pendant que le joueur est sur une autre étape passe inaperçu. Or une vraie partie dure une à trois
heures, téléphones en veille dans la poche.

### Buts

- Un joueur coupé reprend sa place, sa bande et ses échanges dès qu'il revient, même après des heures, même après que
  son appli a été relancée.
- Chacun voit qui est déconnecté, qui est revenu, qui est parti.
- Un échange qui attend un joueur vient à lui, où qu'il soit dans l'appli, sans lui faire perdre sa saisie.

### Hors périmètre

- Reprendre une partie après la fermeture de l'appli de l'hôte : la partie est alors finie.
- Garder la saisie d'une Fin de partie après un relancement de l'appli (rien n'est enregistré avant Terminer).
- Jouer hors du même réseau local (pas de serveur, décision du lot 4a).

### Décisions

Décisions de l'utilisateur :

1. 2026-12-12 — Reconnexion automatique : l'appareil coupé retente seul, avec un bandeau « Reconnexion… », et reprend
   sa place (même joueur, même bande, mêmes échanges).
2. 2026-12-12 — Les autres voient « X est déconnecté, en attente… » au bout de 30 s à 1 min sans nouvelles, puis
   « X est revenu » ou « X a quitté la partie ».
3. 2026-12-12 — La place d'un joueur déconnecté est gardée sans limite de temps, tant que l'hôte n'a pas fermé la
   partie : une bataille dure des heures, téléphone en veille. Un joueur ne part que s'il quitte lui-même ou si l'hôte le
   retire (« Retirer »). Un échange en attente avec un joueur déconnecté garde « Décider à la table ». Remplace les
   « ~2 minutes puis à la table » envisagées d'abord.
4. 2026-12-12 — Un joueur est reconnu à son retour par un jeton secret que l'hôte lui remet à son arrivée (pas par le
   nom de l'appareil, que n'importe qui sur le Wi-Fi pourrait prendre).
5. 2026-12-12 — Hôte coupé : les invités retentent vers lui comme pour toute coupure ; l'hôte garde partie et places
   tant que son appli tourne. Appli de l'hôte fermée ou tuée = partie finie.
6. 2026-12-12 — Appli d'un invité relancée : elle garde le jeton et l'adresse de l'hôte, et une bande « en partie »
   propose « Reprendre la partie connectée ». Précisé le 2026-12-27 : aussi quand l'appli est tuée avant que la
   bande soit « en partie ». La reprise rouvre alors la salle d'attente, ou « Avant la partie » si l'hôte a commencé.
   Hôte injoignable : la place est gardée, le joueur choisit « Réessayer » ou « Continuer sans la partie connectée ».
   « Avant la partie » fermé par ✕ : « Lancer la partie » le rouvre, sans proposer une autre partie.
7. 2026-12-12 — Quand l'hôte enregistre sa Fin de partie, la partie reste ouverte tant qu'un autre joueur n'a pas fini
   la sienne ou quitté ; l'hôte voit « En attente des autres joueurs (n) ». Seul « Quitter la partie » sur l'hôte la
   ferme pour tous, après une confirmation qui dit que leurs échanges passeront à la table.
8. 2026-12-12 — Une fenêtre s'ouvre par-dessus l'étape en cours, sans perdre la saisie, pour les deux échanges qui
   attendent l'autre joueur : chez le capteur, un captif déclaré (proposer une rançon ou « à la table ») ; chez le
   propriétaire, une offre reçue (payer, refuser ou « à la table »). Le résultat reste un pré-remplissage ; le sort du
   captif après un refus reste dans Prisonniers ennemis.
9. 2026-12-12 — La fenêtre a « Plus tard » : l'échange reste signalé par une pastille et un rappel sur son étape.
10. 2026-12-12 — Plusieurs échanges en attente se présentent par ordre d'arrivée, un à la fois.
11. 2026-12-12 — Un capteur qui n'est pas dans sa Fin de partie voit la fenêtre où il est dans l'appli (proposition de
   rançon seulement) ; le captif l'attend ensuite dans Prisonniers ennemis.
12. 2026-12-12 — Vocabulaire : Échange, À la table, Déconnecté, Parti, Partie connectée, Hôte, Invité (`CONTEXT.md`).
13. 2026-12-12 — Une maquette à 2-3 variantes (fenêtre d'échange, bandeau de présence, « Retirer ») avant le plan.
14. 2026-12-12 — Ordre avec le jalon « Fin de partie en ViewModels d'étape », en cours : la partie réseau (reconnexion,
   présence, annonces, reprise) se fait maintenant, hors du code de la Fin de partie ; la fenêtre d'échange vient en
   dernière tranche, construite sur Presentation une fois les tranches 3 (Résultat) et 5 (Blessures) de l'autre jalon
   arrivées dans master. Écrite avant, elle serait réécrite par l'extraction.
15. 2026-12-12 — Pendant une partie connectée, chaque appareil Android affiche une notification « Partie connectée en
   cours » (service au premier plan, type `connectedDevice`) pour garder la connexion en veille et ne pas être tué :
   indispensable à l'hôte, utile aux invités. La déclaration Google Play (vidéo) est faite par l'utilisateur. Le test de
   veille de la recette (D3) est fait pendant la première tranche.
16. 2026-12-12 — Partir est définitif : un joueur qui a quitté ou que l'hôte a retiré ne reprend pas sa place avec son
   jeton (ses échanges sont déjà passés à la table) ; il peut rejoindre une nouvelle partie.
17. 2026-12-12 — L'hôte ne peut « Retirer » qu'un joueur déconnecté, depuis la liste des joueurs, après confirmation.

18. 2026-12-12 — Maquette « Maquette Partie connectée résiliente » (claude.ai) : fenêtre d'échange en **dialog centré**
   (variante A, comme les autres dialogs : voile, « n sur N », « Plus tard » en lien) ; présence en **bandeau sous
   l'en-tête** (variante A, durable pendant la coupure, « revenu » 3 s) ; le reste tel que maquetté : puce « n échanges »
   dans l'en-tête de la Fin de partie qui rouvre la fenêtre, rappel dans la ligne du jet 61, « Retirer » dans l'onglet
   Adversaires de l'hôte, bandeau « En attente des autres joueurs (n) » et « Quitter la partie » sur la fiche de l'hôte,
   « Reprendre » dans la liste des bandes, notification « Partie connectée en cours · chez Cyril · 3 joueurs ».

19. 2026-12-12 — Revue de la tranche 1 : le protocole de la partie connectée est **chiffré** (le jeton de retour passait en
   clair, un voisin du Wi-Fi qui écoute aurait pu prendre une place). Chaque connexion TCP commence par un échange de clés
   éphémère (ECDH P-256), dont la clé de session (HKDF-SHA256) chiffre et authentifie chaque message (AES-GCM, compteur par
   sens). Protège contre l'écoute ; pas contre un attaquant actif sur le même Wi-Fi, qui peut de toute façon rejoindre la
   partie avec le code, annoncé en clair sur le réseau pour la liste des parties. Écarté : clé tirée du code de partie
   (le code est diffusé en clair par l'annonce UDP), TLS (certificats à gérer sans serveur).
20. 2026-12-12 — Revue de la tranche 1 : « Quitter » pendant une coupure tente une dernière connexion courte (3 s) pour
   annoncer le départ ; sinon l'hôte retire le joueur (« Retirer »).

### Au choix du constructeur

- Le signal de présence (fréquence, délai exact entre 30 s et 1 min) et le rythme des tentatives de reconnexion.
- La forme du jeton et l'endroit où l'invité le garde (préférences, avec l'adresse de l'hôte).
- Le message de protocole de retour (`rejoin` ou équivalent) et l'éventuelle montée de `LobbyProtocol.Version`.
- Où vit la file des échanges en attente (Core, à côté de `CaptureLedger`, de préférence, pour être testée).
