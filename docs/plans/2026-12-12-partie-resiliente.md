# Partie connectée résiliente : plan d'implémentation

> **Exécution :** `izanagi:task-loop` exécute ce plan tranche par tranche. Les étapes sont des cases à cocher (`- [ ]`).

**But :** une partie connectée qui survit aux coupures : un joueur coupé reprend sa place (même après un relancement),
chacun voit qui est déconnecté, revenu ou parti, et un échange qui attend un joueur vient à lui dans une fenêtre.

**Architecture :** tout le réseau reste dans `MordheimLedgerApp.Core/Lobby` : l'hôte garde la place d'un invité coupé
(jeton secret, file des messages manqués), l'invité se reconnecte seul ; un signal de présence (`ping`) détecte les
silences. Les règles qui lisent l'état (`LobbyPresence`, `LobbyRejoinTicket`) sont pures et testées en unitaire ; le
réseau est testé sur un vrai TCP local à travers un relais que le test coupe. `LobbySession` (appli) ne fait que
brancher ces événements sur les écrans (bandeau, Retirer, Reprendre, notification Android). La fenêtre d'échange
(tranche 5) se construit sur Presentation, après l'extraction du jalon « Fin de partie en ViewModels d'étape ».

**Pile :** .NET 10, MAUI, CommunityToolkit.Mvvm, xUnit ; `System.Net.Sockets` (TCP), JSON `System.Text.Json`.

**Spec :** `docs/specs/2026-12-02-mordheim-ledger-design.md`, section « Jalon « Partie connectée résiliente » »,
décisions 1 à 18 ; maquette « Maquette Partie connectée résiliente » (claude.ai), variantes A retenues.

## Coutures

- `LobbyHost` / `LobbyClient` sur TCP local à travers `CuttableRelay` (integration) : présence après silence, retour
  avec jeton, messages manqués livrés dans l'ordre dans les deux sens, refus après Retirer/Quitter, nouveaux venus
  refusés mais retours acceptés une fois la partie commencée.
- `LobbyPresence` (unitaire) : notices déconnecté / revenu / parti entre deux états ; invités encore en jeu.
- `LobbyRejoinTicket` (unitaire) : aller-retour JSON, bande concernée.
- `LobbyCipher` (unitaire, tranche 2) : aller-retour, trame altérée ou rejouée refusée, clés propres à chaque connexion.
- `CaptureLedger` (unitaire, tranche 5) : échanges qui attendent ce joueur, dans l'ordre d'arrivée.
- `ExchangePromptViewModel` (unitaire, tranche 5, Presentation) : fenêtre d'échange, « n sur N », Plus tard, réouverture.

Couches : `csharp | unitaire` et `csharp | integration` de `docs/agents/harness.md`, toutes deux dans
`MordheimLedgerApp.Tests` (`dotnet test MordheimLedgerApp.Tests`). Le projet ne déclare pas de couche fonctionnelle
(les tests E2E Appium restent locaux, hors harnais) : **aucune tranche ne porte de ligne Acceptation**, chaque tranche
se recette sur deux appareils (PC Windows + téléphone, joueur simulé `sim` pour un 3e joueur).

## Contraintes globales

- `MordheimLedgerApp.Core` reste sans dépendance MAUI ; les préférences, la notification et le thread UI restent dans l'appli.
- `LobbyProtocol.Version` passe de 1 à 2 (nouveau `hello` de retour, `ping`, `RejoinToken`) : un appareil en v1 est refusé
  avec `WrongCode`, comme aujourd'hui pour une version différente.
- Délais de l'appli (`LobbyTimings.Default`) : signal toutes les 10 s, « déconnecté » après 45 s de silence (décision 2 :
  30 s à 1 min), nouvel essai de connexion toutes les 3 s. Les tests passent des délais en millisecondes.
- La place d'un déconnecté est gardée sans limite (décision 3) ; seul « Quitter » ou « Retirer » la libère (décision 16).
- Tout texte affiché a sa clé dans `AppStrings.resx` **et** `AppStrings.en.resx`.
- Réseau local seulement, pas de serveur (décision du lot 4a, rappelée en Hors périmètre).
- Toute recette d'une tranche rejoue la partie connectée à deux appareils, comme la décision 11 du jalon Fin de partie.

## Points de revue

1. Un retour arrive alors que l'hôte tient encore l'ancienne connexion à moitié ouverte de ce joueur : l'hôte ferme
   l'ancienne, garde une seule place, aucun joueur en double dans l'état diffusé.
2. Un message (bande de 16 Mo, téléphone lent) met longtemps à passer : le joueur n'est pas déclaré déconnecté à tort ;
   le silence compte depuis le dernier octet reçu, pas depuis le début d'un message.
3. Messages adressés à un déconnecté, ou à tous pendant sa coupure : gardés, livrés une seule fois et dans l'ordre à son
   retour ; ceux qu'il envoie pendant sa coupure partent à son retour, une seule fois.
4. Appli relancée avec un ticket alors que l'hôte a fermé : refus ou hôte injoignable → ticket effacé, message « La partie
   de X est terminée… », la bande garde « en partie » (« Annuler la partie » reste possible).
5. Un second échange arrive pendant que la fenêtre d'un premier est ouverte : il attend son tour (« 1 sur 2 »), rien
   n'est perdu ni affiché deux fois.

---

## Tranche 1 : reconnexion automatique et présence

**À essayer :** en pleine partie connectée, couper le Wi-Fi du téléphone : chez les autres, bandeau « Marc est
déconnecté, en attente… » au bout de 45 s ; chez lui, « Reconnexion à la partie de Cyril… ». Rallumer : il reprend sa
place, reçoit l'offre de rançon envoyée entre-temps, « De retour dans la partie », « Marc est revenu » chez les autres.

**Risque :** élevé.

### Tâche 1 : protocole v2, présence et retour avec jeton (Core)

**Coutures :** `LobbyHost` / `LobbyClient` sur TCP local à travers `CuttableRelay` (integration).

**Fichiers :**
- Créer : `MordheimLedgerApp.Core/Lobby/LobbyTimings.cs`
- Modifier : `MordheimLedgerApp.Core/Lobby/LobbyProtocol.cs`, `LobbyHost.cs`, `LobbyClient.cs`
- Créer (test) : `MordheimLedgerApp.Tests/Lobby/CuttableRelay.cs`, `MordheimLedgerApp.Tests/Lobby/LobbyResilienceTests.cs`
- Modifier (test) : `MordheimLedgerApp.Tests/LobbyTests.cs` (signatures de `Start`/`JoinAsync`, rien d'autre)

**Interfaces :**
- Produit :
  - `public sealed record LobbyTimings(TimeSpan PingInterval, TimeSpan SilenceTimeout, TimeSpan RetryDelay) { public static LobbyTimings Default { get; } = new(10 s, 45 s, 3 s); }`
  - `LobbyPlayer(string Id, string Name, bool IsHost, LobbyWarbandSummary? Warband, bool Connected = true)`
  - `LobbyMessage.RejoinToken` (`string?`) ; types `ping` (dans les deux sens, ignoré à la lecture sauf pour le silence) ;
    `hello` avec `PlayerId` + `RejoinToken` = retour ; `welcome` porte `PlayerId` + `RejoinToken`.
  - `LobbyProtocol.Version = 2`
  - `public sealed record LobbyRejoinTicket(string Host, int Port, string Code, string PlayerId, string Token, string HostName, int WarbandId)`
    (défini ici, ses méthodes JSON en tâche 2)
  - `ILobbyConnection` gagne `bool IsConnected { get; }` et `event Action<bool>? ConnectionChanged` (l'hôte : toujours
    `true`, événement jamais levé).
  - `LobbyHost.Start(string hostName, bool announce = true, LobbyTimings? timings = null)`
  - `LobbyClient.JoinAsync(LobbyAddress address, string playerName, LobbyTimings? timings = null, CancellationToken cancellationToken = default)`
  - `LobbyClient.RejoinAsync(LobbyRejoinTicket ticket, LobbyTimings? timings = null, CancellationToken cancellationToken = default)` :
    lève `LobbyJoinException` si refusé ou injoignable au premier essai.
  - `LobbyClient.Ticket` (`LobbyRejoinTicket`, `WarbandId` = 0 tant que l'appli ne l'a pas fixé : `LobbyClient.WithWarband(int)` renvoie le ticket complété)
- Comportement : l'invité qui perd la connexion (erreur ou silence > `SilenceTimeout`) lève `ConnectionChanged(false)`,
  retente toutes les `RetryDelay` **sans limite** jusqu'au retour, à un refus (`Closed` avec la raison) ou à `LeaveAsync` ;
  ce qu'il envoie entre-temps est gardé et part à son retour. L'hôte garde la place (`Connected = false` dans l'état
  diffusé) et une file par joueur des messages `relay` qui lui étaient destinés (ou à tous) ; il la vide à son retour,
  après `welcome` et `state`. `Closed` n'est plus levé chez l'invité pour une simple coupure.

- [x] **Étape 1 : écrire `CuttableRelay`** (`CuttableRelay(int targetPort)`, `int Port`, `void Cut()` ferme les
  connexions en cours et refuse les nouvelles, `void Restore()`, `IAsyncDisposable`) et les tests qui échouent :
  - `CutGuest_IsShownDisconnected_ThenReturnsToSamePlace` : invité par le relais, `Cut()` → l'hôte voit
    `Connected == false` pour ce joueur (même `Id`), l'invité `IsConnected == false` ; `Restore()` → `Connected == true`,
    même `Id`, une seule entrée pour lui dans `State.Players`, sa bande toujours là.
  - `MessagesSentDuringCut_AreDeliveredOnReturn_BothWays` : pendant la coupure, l'hôte envoie 2 messages à l'invité et 1 à
    tous, l'invité en envoie 1 à l'hôte ; après `Restore()`, chacun reçoit exactement ces messages, dans l'ordre d'envoi.
  - `SilenceWithoutError_IsDetected` : relais qui garde la connexion ouverte mais ne transmet plus rien
    (`CuttableRelay.Freeze()`) → déconnecté après `SilenceTimeout`, des deux côtés.
  - `SlowLargeMessage_IsNotASilence` (point de revue 2) : relais à débit limité (`CuttableRelay.Throttle(bytesPerSecond)`),
    paquet de bande de 3 × `SilenceTimeout` de transfert → jamais `Connected == false`.
  - `Rejoin_WhileOldConnectionHalfOpen_KeepsOnePlace` (point de revue 1) : `Freeze()` puis retour par une seconde
    connexion directe avec le ticket → une seule place, l'ancienne connexion fermée par l'hôte.
  - `StartedGame_RefusesNewcomers_ButAcceptsRejoin` : après `StartGameAsync`, `JoinAsync` → `AlreadyStarted` ;
    `RejoinAsync(ticket)` → accepté.
  - `Rejoin_WithWrongToken_IsRefused` → `LobbyJoinException` `WrongCode`.
  - `HostCut_GuestsRetry_AndCatchUp` : deux invités par deux relais coupés en même temps ; l'hôte change sa bande pendant
    la coupure ; au retour, les deux ont le dernier état.
  - Tous avec `new LobbyTimings(50 ms, 300 ms, 50 ms)`.
- [x] **Étape 2 : lancer et constater l'échec** — `dotnet test MordheimLedgerApp.Tests --filter LobbyResilienceTests` : ne compile pas (`LobbyTimings`, `RejoinAsync` absents).
- [x] **Étape 3 : écrire le protocole v2, la présence et le retour** dans `LobbyProtocol.cs`, `LobbyHost.cs`, `LobbyClient.cs` aux signatures ci-dessus ; jeton = 32 caractères hexadécimaux aléatoires (`RandomNumberGenerator`).
- [x] **Étape 4 : lancer** `dotnet test MordheimLedgerApp.Tests --filter "LobbyResilienceTests|LobbyTests"` : tout vert, trois fois de suite (tests réseau : pas de test instable).
- [x] **Étape 5 : commiter**

### Tâche 2 : `LobbyPresence` et ticket (Core)

**Coutures :** `LobbyPresence` (unitaire), `LobbyRejoinTicket` (unitaire).

**Fichiers :**
- Créer : `MordheimLedgerApp.Core/Lobby/LobbyPresence.cs`
- Modifier : `MordheimLedgerApp.Core/Lobby/LobbyProtocol.cs` (méthodes du ticket)
- Test : `MordheimLedgerApp.Tests/Lobby/LobbyPresenceTests.cs`

**Interfaces :**
- Consomme : `LobbySnapshot`, `LobbyPlayer.Connected`, `LobbyRejoinTicket` (tâche 1).
- Produit :
  - `public enum PresenceChange { Disconnected, Returned, Left }`
  - `public sealed record PresenceNotice(string PlayerId, string Name, PresenceChange Change)`
  - `public static class LobbyPresence { IReadOnlyList<PresenceNotice> Compare(LobbySnapshot before, LobbySnapshot after, string selfId); IReadOnlyList<LobbyPlayer> Disconnected(LobbySnapshot state, string selfId); int GuestsStillIn(LobbySnapshot state); }`
    (`Left` = présent avant, absent après ; jamais de notice sur `selfId` ; `GuestsStillIn` compte les invités présents, connectés ou non).
  - `LobbyRejoinTicket.ToJson()` / `static LobbyRejoinTicket? FromJson(string? json)` (null si vide ou illisible), `bool IsFor(int warbandId)`.

- [x] **Étape 1 : tests** — `Compare_GuestGoesSilent_IsDisconnected`, `Compare_GuestBack_IsReturned`,
  `Compare_GuestGone_IsLeft`, `Compare_NewGuest_NoNotice`, `Compare_Self_NeverNotified`, `GuestsStillIn_CountsDisconnected`,
  `Ticket_RoundTrip`, `Ticket_Garbage_IsNull`, `Ticket_IsFor_ItsWarbandOnly`.
- [x] **Étape 2 : constater l'échec** (`dotnet test --filter LobbyPresenceTests`, ne compile pas).
- [x] **Étape 3 : écrire `LobbyPresence` et les méthodes du ticket.**
- [x] **Étape 4 : tests verts.**
- [x] **Étape 5 : commiter.**

### Tâche 3 : bandeaux dans l'appli

**Coutures :** aucune nouvelle (appli MAUI, hors de portée des tests) ; s'appuie sur `LobbyPresence` testé en tâche 2.

**Fichiers :**
- Modifier : `MordheimLedgerApp/Services/LobbySession.cs` — s'abonne à `ConnectionChanged` ; garde l'état précédent et
  publie `LobbyPresenceMessage(IReadOnlyList<PresenceNotice> Notices)` (WeakReferenceMessenger) ; « parti » vient
  désormais de `PresenceChange.Left` (remplace le calcul d'absence de `OnStateChanged`) pour `Captures.PlayerLeft` ;
  `JoinAsync` construit son client avec `LobbyTimings.Default` ; expose `bool IsReconnecting`, `IReadOnlyList<LobbyPlayer> DisconnectedPlayers`.
- Créer : `MordheimLedgerApp/Components/LobbyBanner/LobbyBannerView.xaml(.cs)` + `LobbyBannerViewModel.cs` — bandeau sous
  l'en-tête (maquette variante A) : ambre « {0} est déconnecté, en attente… » (un par déconnecté, durable), info avec
  roue « Reconnexion à la partie de {0}… » chez l'invité coupé, vert « {0} est revenu » / « De retour dans la partie »
  pendant 3 s ; invisible hors partie connectée.
- Modifier : `Features/Warbands/WarbandDetailPage.xaml`, `Features/Warbands/EndOfGame/EndOfGamePage.xaml`,
  `Features/Lobby/LobbyForm.xaml` : poser `LobbyBannerView` sous l'en-tête.
- Modifier : `Features/Lobby/OpponentRow.cs` + onglet Adversaires : point ambre « Déconnecté depuis {0} min » / vert « Connecté ».
- Modifier : `Resources/Strings/AppStrings.resx` et `.en.resx` — `LobbyPlayerDisconnected` « {0} est déconnecté, en
  attente… » / « {0} is disconnected, waiting… » ; `LobbyPlayerReturned` « {0} est revenu » / « {0} is back » ;
  `LobbyPlayerLeft` « {0} a quitté la partie » / « {0} left the game » ; `LobbyReconnecting` « Reconnexion à la partie de
  {0}… » / « Reconnecting to {0}'s game… » ; `LobbyReconnected` « De retour dans la partie. » / « Back in the game. » ;
  `LobbyDisconnectedSince` « Déconnecté depuis {0} min » / « Disconnected for {0} min » ; `LobbyConnected` « Connecté » / « Connected ».

- [x] **Étape 1 : brancher `LobbySession`, écrire le bandeau, le poser sur les trois écrans.**
- [x] **Étape 2 : build Windows avec `-p:MauiXamlInflator=XamlC` sans XC0045 ; `scripts/check.sh` vert.**
- [ ] **Étape 3 : recette à deux appareils** (PC hôte, téléphone invité) : coupure Wi-Fi 60 s pendant « Avant la partie »
  puis pendant la Fin de partie avec une offre de rançon envoyée pendant la coupure ; captures des bandeaux des deux côtés.
- [x] **Étape 4 : commiter.**

---

## Tranche 2 : chiffrement du protocole

**À essayer :** une partie connectée PC / téléphone se joue comme avant (rejoindre, bandes, résultat, rançon, coupure et
retour) ; une capture du trafic (Wireshark sur le PC, port de la partie) ne montre plus ni code, ni jeton, ni nom de bande.

**Risque :** élevé.

### Tâche 4 : échange de clés et messages chiffrés (Core)

**Coutures :** `LobbyHost` / `LobbyClient` sur TCP local à travers `CuttableRelay` (integration) ; `LobbyCipher` (unitaire).

**Fichiers :**
- Créer : `MordheimLedgerApp.Core/Lobby/LobbyCipher.cs`
- Modifier : `MordheimLedgerApp.Core/Lobby/LobbyProtocol.cs` (`Version = 3`, lecture/écriture par `LobbyCipher`), `LobbyLink.cs`, `LobbyHost.cs`, `LobbyClient.cs`
- Modifier (test) : `MordheimLedgerApp.Tests/Lobby/CuttableRelay.cs` (`byte[] Captured` : copie des octets transmis, pour les tests)
- Test : `MordheimLedgerApp.Tests/Lobby/LobbyCipherTests.cs`, `MordheimLedgerApp.Tests/Lobby/LobbyResilienceTests.cs`

**Interfaces :**
- Produit : `internal sealed class LobbyCipher : IDisposable` —
  `static async Task<LobbyCipher> HandshakeAsync(Stream stream, bool isHost, CancellationToken ct)` (chacun envoie sa clé
  publique ECDH P-256 éphémère en clair, préfixée de sa longueur ; secret partagé → HKDF-SHA256, info `"mordheim-ledger lobby v3"`,
  deux clés de 32 octets, une par sens) ; `byte[] Seal(ReadOnlySpan<byte> plain)` (AES-GCM, nonce = compteur 96 bits du sens
  d'envoi, étiquette de 16 octets) ; `byte[] Open(ReadOnlySpan<byte> sealedFrame)` (lève `CryptographicException` si
  l'étiquette est fausse ou le compteur rejoué/désordonné). La poignée de main a lieu à chaque connexion TCP, retour compris,
  avant `hello`. `LobbyProtocol.Version = 3`. L'annonce UDP ne change pas.
- Comportement : un message qui ne s'ouvre pas ferme la connexion (comme une coupure : l'invité retente).

- [x] **Étape 1 : tests** — `LobbyCipherTests` : `SealOpen_RoundTrip_BothDirections` (paire hôte/invité sur un `Stream` en
  mémoire duplex) ; `Open_TamperedFrame_Throws` ; `Open_ReplayedFrame_Throws` ; `TwoConnections_DifferentKeys` (le même texte
  scellé sur deux connexions donne deux trames différentes). `LobbyResilienceTests` : `Traffic_HidesCodeTokenAndWarband` (partie
  à travers le relais, `Captured` ne contient ni le code, ni le jeton du ticket, ni le nom de la bande, en UTF-8) ;
  `Rejoin_AfterCut_StillEncrypted_AndWorks` ; `WrongProtocolVersion_IsRefused` (un client v2 en clair → déconnecté sans planter l'hôte).
- [x] **Étape 2 : constater l'échec** (`dotnet test MordheimLedgerApp.Tests --filter "LobbyCipherTests|LobbyResilienceTests"`).
- [x] **Étape 3 : écrire `LobbyCipher` et le brancher** dans `LobbyLink`/`LobbyProtocol` ; tous les tests réseau existants restent verts sans changer leurs assertions.
- [ ] **Étape 4 : tests verts (trois passes) ; `scripts/check.sh` vert ; `AesGcm.IsSupported` vérifié sur le téléphone réel (build Android Debug, partie connectée jouée).**
- [x] **Étape 5 : commiter.**

---

## Tranche 3 : départs définitifs, Retirer, l'hôte qui attend les autres

**À essayer :** l'hôte retire un joueur déconnecté (confirmation) ; ce joueur, au retour, voit « L'hôte vous a retiré de
la partie » ; un joueur qui a quitté ne revient pas. L'hôte enregistre sa Fin de partie : sa fiche affiche « En attente des
autres joueurs (2) », les invités continuent leurs échanges ; quand le dernier a fini, la partie se ferme seule ;
« Quitter la partie » sur l'hôte demande confirmation puis la ferme pour tous.

**Risque :** élevé.

### Tâche 5 : Retirer et départ définitif (Core)

**Coutures :** `LobbyHost` / `LobbyClient` sur TCP local à travers `CuttableRelay` (integration).

**Fichiers :**
- Modifier : `MordheimLedgerApp.Core/Lobby/LobbyHost.cs`, `LobbyProtocol.cs` (`LobbyCloseReason.Removed`, `LobbyCloseReason.Left`)
- Test : `MordheimLedgerApp.Tests/Lobby/LobbyResilienceTests.cs`

**Interfaces :**
- Produit : `Task<bool> LobbyHost.RemoveAsync(string playerId)` — `false` si le joueur est connecté ou inconnu ; sinon le
  retire de l'état, oublie sa file et son jeton, rediffuse l'état. Un `hello` de retour d'un joueur retiré → `reject`
  `Removed` ; d'un joueur parti par `leave` → `reject` `Left`. `LobbyClient` lève alors `Closed(Removed|Left)` et cesse de retenter.

- [x] **Étape 1 : tests** — `Remove_DisconnectedGuest_IsGoneForEveryone_AndRefusedOnReturn` (`Closed(Removed)` chez lui) ;
  `Remove_ConnectedGuest_ReturnsFalse` ; `LeftGuest_CannotRejoinWithToken` (`RejoinAsync` → `LobbyJoinException(Left)`) ;
  `Remove_DropsQueuedMessages` (rien n'est livré après un retrait).
- [x] **Étape 2 : constater l'échec.**
- [x] **Étape 3 : écrire `RemoveAsync`, les deux raisons, l'arrêt des essais chez l'invité.**
- [x] **Étape 4 : tests verts (trois passes).**
- [x] **Étape 5 : commiter.**

### Tâche 6 : écrans de l'hôte et des départs

**Coutures :** aucune nouvelle ; « invités encore en jeu » vient de `LobbyPresence.GuestsStillIn` (tâche 2).

**Fichiers :**
- Modifier : `MordheimLedgerApp/Services/LobbySession.cs` — `Task<bool> RemovePlayerAsync(string playerId)` ;
  `bool LocalGameFinished` + `void FinishLocalGame()` : chez l'hôte, la partie reste ouverte ; à chaque état, si
  `LocalGameFinished && GuestsStillIn(state) == 0` → `LeaveAsync()` ; chez un invité, `FinishLocalGame()` = `LeaveAsync()` (comme aujourd'hui).
- Modifier : `Features/Warbands/WarbandDetailViewModel.cs:439` — `SyncConnectedGameAsync` appelle `_lobby.FinishLocalGame()` au
  lieu de `LeaveAsync()` ; bandeau « En attente des autres joueurs ({0}). Gardez l'appli ouverte. » sur la fiche de l'hôte tant
  que `LocalGameFinished` ; `LeaveConnectedGame` de l'hôte avec invités encore là : titre « Fermer la partie pour tous ? »,
  texte « {0} n'ont pas fini : leurs échanges en cours passeront à la table. », boutons Rester / Fermer (destructif).
- Modifier : `Features/Lobby/OpponentRow.cs` + onglet Adversaires + `LobbyForm.xaml` : bouton « Retirer » (rouge) sur un
  joueur déconnecté, chez l'hôte seulement ; confirmation « Retirer {0} ? » / « Il ne pourra pas revenir dans cette partie.
  Ses échanges en cours passeront à la table. » / Annuler / Retirer.
- Modifier : `Features/Lobby/LobbyTexts.cs` (`CloseReasonKey`) + resx FR/EN : `LobbyClosedRemoved` « L'hôte vous a retiré
  de la partie. Vos échanges se règlent à la table. » / « The host removed you from the game. Settle your exchanges at the
  table. » ; `LobbyClosedLeft` « Vous avez quitté cette partie. » / « You left this game. » ; `LobbyWaitingOthers`,
  `LobbyCloseForAllTitle`, `LobbyCloseForAllConfirm`, `LobbyStay`, `LobbyClose`, `LobbyRemove`, `LobbyRemoveTitle`,
  `LobbyRemoveConfirm` (textes ci-dessus, anglais équivalent).

- [x] **Étape 1 : écrire les écrans et le branchement.**
- [x] **Étape 2 : build XamlC sans XC0045 ; `scripts/check.sh` vert.**
- [x] **Étape 3 : recette à trois** (PC hôte, téléphone, `sim`) : Retirer `sim` coupé, retour refusé ; l'hôte enregistre en
  premier, le téléphone finit son échange de rançon ensuite, la partie se ferme seule ; « Quitter » de l'hôte avec un invité restant.
- [x] **Étape 4 : commiter.**

---

## Tranche 4 : reprise après relancement et notification Android

**À essayer :** fermer l'appli du téléphone pendant la partie, la relancer : « Reprendre » sur la bande dans la liste,
retour dans la partie à la même place ; si l'hôte a fermé entre-temps : « La partie de Cyril est terminée. Vos échanges se
règlent à la table. ». Sous Android, une notification « Partie connectée en cours · Chez Cyril · 3 joueurs » pendant la
partie ; écran éteint 10 min, la connexion tient (test de veille D3).

**Risque :** normal.

### Tâche 7 : ticket gardé et « Reprendre »

**Coutures :** `LobbyRejoinTicket` (unitaire, tâche 2) ; `LobbyClient.RejoinAsync` (integration, tâche 1) — ajouter
`Rejoin_FromTicket_InNewClient_AfterHostClosed_IsRefused` (point de revue 4 : `LobbyJoinException`, raison `ConnectionLost` ou `HostClosed`).

**Fichiers :**
- Modifier : `MordheimLedgerApp/Services/LobbySession.cs` — clé de préférence `lobby_rejoin` : écrite à l'arrivée d'un invité
  (`Ticket.WithWarband(warbandId)` en JSON), effacée à `LeaveAsync`, à `Closed` et à la fin ; `LobbyRejoinTicket? PendingRejoin`
  (lu au lancement) ; `Task<bool> ResumeAsync(int warbandId)` (`RejoinAsync`, puis `Attach`, `_started = true`,
  `LocalGameStarted = true`, partage de la bande ; en cas d'échec : ticket effacé, `false`).
- Modifier : `Features/Warbands/WarbandListViewModel.cs` + `WarbandListPage.xaml` — une bande pour laquelle
  `PendingRejoin.IsFor(id)` et `GameInProgress` : ligne ambre « Partie connectée chez {0} » et bouton « Reprendre » à la
  place de « Jouer » ; échec → message `LobbyResumeEnded`.
- Modifier : `Test/Lobby/LobbyResilienceTests.cs` (test ci-dessus) ; resx FR/EN : `LobbyResume` « Reprendre » / « Resume » ;
  `LobbyResumeWhere` « Partie connectée chez {0} » / « Connected game at {0}'s » ; `LobbyResumeEnded` « La partie de {0} est
  terminée. Vos échanges se règlent à la table. » / « {0}'s game is over. Settle your exchanges at the table. ».

- [x] **Étape 1 : écrire le test d'intégration, constater l'échec, le faire passer.**
- [x] **Étape 2 : écrire la reprise dans `LobbySession` et la liste des bandes.**
- [x] **Étape 3 : build XamlC ; `scripts/check.sh` vert.**
- [ ] **Étape 4 : recette** — téléphone invité, appli fermée (glissée) puis relancée : Reprendre ; idem après fermeture de
  l'hôte : message, bande toujours « en partie ».
- [x] **Étape 5 : commiter.**

### Tâche 8 : notification « Partie connectée en cours » (Android)

**Coutures :** aucune (plateforme) ; vérifiée par la recette de veille.

**Fichiers :**
- Créer : `MordheimLedgerApp/Services/IConnectedGameNotice.cs` (`void Show(string hostName, int players)`, `void Hide()`) +
  implémentation vide hors Android ; `MordheimLedgerApp/Platforms/Android/ConnectedGameService.cs` (service au premier plan,
  `ForegroundServiceType.ConnectedDevice`, canal « Partie connectée », notification qui rouvre l'appli) et son
  `AndroidConnectedGameNotice`.
- Modifier : `Platforms/Android/AndroidManifest.xml` — `FOREGROUND_SERVICE`, `FOREGROUND_SERVICE_CONNECTED_DEVICE`,
  `POST_NOTIFICATIONS` (demandée au premier lancement d'une partie connectée) ; déclaration du service.
- Modifier : `MauiProgram.cs` (enregistrement), `LobbySession.cs` (`Show` à `Attach`, mise à jour du nombre de joueurs à chaque
  état, `Hide` à `Detach`) ; resx FR/EN : `LobbyNoticeTitle` « Partie connectée en cours » / « Connected game in progress » ;
  `LobbyNoticeText` « Chez {0} · {1} joueurs » / « At {0}'s · {1} players ».
- Modifier : `MordheimLedgerApp/Platforms/Android/proguard_xamarin_obfuscate.cfg` si R8 retire le service (vérifier en Release).

- [ ] **Étape 1 : écrire le service, la permission et le branchement.**
- [ ] **Étape 2 : build Android Release (R8) ; `scripts/check.sh` vert.**
- [ ] **Étape 3 : recette de veille D3** — partie connectée PC hôte / téléphone invité, écran du téléphone éteint 10 min,
  puis l'inverse (téléphone hôte, écran éteint 10 min) : relever si un « déconnecté » apparaît, combien de temps, et si la
  partie survit ; même chose sans la notification (permission refusée) pour mesurer le gain.
- [ ] **Étape 4 : commiter.** Rappeler à l'utilisateur la déclaration Google Play du service au premier plan (vidéo) avant la release.

---

## Tranche 5 : fenêtre d'échange

**Prérequis :** les tranches 3 (Résultat) et 5 (Blessures) du jalon « Fin de partie en ViewModels d'étape » sont fusionnées
dans `master` et la branche de ce jalon est à jour. Au début de la tranche, relire `IConnectedGame` tel que la tranche 5
l'a laissé (membres de `CaptureLedger` : déclarer, proposer, payer/refuser, à la table) : les noms ci-dessous s'y ajoutent,
ils ne remplacent rien.

**À essayer :** Marc lance ses dés d'Exploration quand Cyril déclare Ulrike capturée : un dialog « Captif à négocier »
s'ouvre par-dessus, rançon ajustable, Proposer / À la table / Plus tard ; Cyril, au Recrutement, reçoit « Rançon proposée
1 sur 2 », Payer / Refuser / À la table / Plus tard, sans perdre ses recrues ; après « Plus tard », la puce « 2 échanges »
de l'en-tête rouvre la fenêtre ; Marc sur sa fiche (pas encore en Fin de partie) reçoit aussi le dialog.

**Risque :** élevé.

### Tâche 9 : file des échanges en attente (Core)

**Coutures :** `CaptureLedger` (unitaire).

**Fichiers :**
- Modifier : `MordheimLedgerApp.Core/Lobby/CaptureLedger.cs` — numéro d'arrivée sur chaque captif (`long Arrival`, croissant à chaque `Apply` qui crée ou fait avancer un échange).
- Test : `MordheimLedgerApp.Tests/CaptureLedgerTests.cs`

**Interfaces :**
- Produit : `public enum ExchangeAwaiting { RansomOffer, RansomAnswer }` ; `public sealed record AwaitingExchange(string CaptureId, ExchangeAwaiting Kind, long Arrival)` ;
  `IReadOnlyList<AwaitingExchange> CaptureLedger.AwaitingMe()` — chez le capteur, captifs déclarés sans offre envoyée ;
  chez le propriétaire, offres reçues sans réponse ; triés par `Arrival` ; un échange passé à la table ou réglé en sort.

- [ ] **Étape 1 : tests** — `AwaitingMe_Captor_DeclaredWithoutOffer`, `AwaitingMe_Owner_OfferWithoutAnswer`,
  `AwaitingMe_OrderedByArrival`, `AwaitingMe_ToTableOrSettled_Leaves`, `AwaitingMe_SecondArrivesWhileFirstPending_BothKept` (point de revue 5).
- [ ] **Étape 2 : constater l'échec.** **Étape 3 : écrire.** **Étape 4 : tests verts.** **Étape 5 : commiter.**

### Tâche 10 : `ExchangePromptViewModel` (Presentation)

**Coutures :** `ExchangePromptViewModel` (unitaire).

**Fichiers :**
- Créer : `MordheimLedgerApp.Presentation/Lobby/ExchangePromptViewModel.cs`
- Modifier : `MordheimLedgerApp.Presentation/EndOfGame/IConnectedGame.cs` — gagne `IReadOnlyList<AwaitingExchange> AwaitingMe()`
  et `string CaptiveSummary(string captureId)` (nom, rôle, propriétaire ou capteur, montant offert) ; `MordheimLedgerApp/Services/LobbyConnectedGame.cs` les implémente.
- Test : `MordheimLedgerApp.Tests/Presentation/ExchangePromptViewModelTests.cs` (faux `IConnectedGame`).

**Interfaces :**
- Produit : `ExchangePromptViewModel(IConnectedGame game, ILocalizer loc)` : `bool IsOpen`, `AwaitingExchange? Current`,
  `string PositionText` (« 1 sur 2 »), `int PendingCount`, `int RansomAmount` (pré-rempli à 0, pas de minimum), commandes
  `Propose`, `Pay`, `Refuse`, `ToTable`, `Later` (ferme, garde la file), `Reopen` ; s'ouvre seul quand `AwaitingMe()` gagne un
  échange et que rien n'est « remis à plus tard » depuis ; `Later` ne se rouvre seul qu'à l'arrivée d'un échange nouveau.

- [ ] **Étape 1 : tests** — `NewExchange_OpensOnCaptorSide`, `Offer_OpensOnOwnerSide_WithAmount`, `TwoPending_ShowOneOfTwo_InArrivalOrder`,
  `Later_ClosesAndKeeps_PendingCountUnchanged`, `Later_ThenNewExchange_Reopens`, `Answer_RemovesFromQueue_NextShows`,
  `ToTable_RemovesFromQueue`.
- [ ] **Étape 2 : constater l'échec.** **Étape 3 : écrire.** **Étape 4 : tests verts.** **Étape 5 : commiter.**

### Tâche 11 : dialog, puce et branchement

**Coutures :** aucune nouvelle (vues).

**Fichiers :**
- Créer : `MordheimLedgerApp/Features/Lobby/ExchangePromptDialog.xaml(.cs)` (dialog centré via `DialogPage`, maquette
  variante A : titre + « n sur N », texte du captif, ajusteur de rançon chez le capteur / trésorerie « 195 CO → 155 CO si vous
  payez » chez le propriétaire, boutons, lien « Plus tard »).
- Créer : `MordheimLedgerApp/Services/ExchangePromptHost.cs` — singleton qui tient l'`ExchangePromptViewModel` pendant la partie
  connectée et ouvre le dialog sur la page Shell courante (fiche, liste, Fin de partie), jamais deux fois.
- Modifier : en-tête de la Fin de partie (`FormPageLayout` de `EndOfGamePage.xaml`) — puce ambre « {0} échanges » qui appelle
  `Reopen` ; la ligne du jet 61 garde son rappel actuel.
- resx FR/EN : `ExchangeCaptiveTitle` « Captif à négocier » / « Captive to negotiate » ; `ExchangeCaptiveText` « {0}, {1} de
  {2}, est votre prisonnier. » ; `ExchangeOfferTitle` « Rançon proposée » / « Ransom offered » ; `ExchangeOfferText` « {0}
  propose de rendre {1} contre {2} CO. » ; `ExchangePropose` « Proposer » ; `ExchangeLater` « Plus tard » / « Later » ;
  `ExchangePosition` « {0} sur {1} » / « {0} of {1} » ; `ExchangePendingChip` « {0} échanges » / « {0} exchanges ».

- [ ] **Étape 1 : écrire le dialog, l'hôte du dialog et la puce.**
- [ ] **Étape 2 : build XamlC ; E2E « partie complète » vert sur l'émulateur ; `scripts/check.sh` vert.**
- [ ] **Étape 3 : recette à trois** — deux captifs déclarés vers le même capteur (« 1 sur 2 »), offre reçue pendant le
  Recrutement (saisie intacte), Plus tard puis puce, capteur sur sa fiche hors Fin de partie, échange pendant une coupure (tranche 1).
- [ ] **Étape 4 : commiter.**
