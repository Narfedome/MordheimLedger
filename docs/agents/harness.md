# Harnais de test

Le contrat de vérification de ce projet. Le script `check-contract.sh` du plugin Izanagi, que lance `/izanagi:init`, compare ce fichier à `scripts/check.sh`, à la CI et à `scripts/dev.sh`.

- **Type** : mobile.
- **Systèmes cibles** : windows.
- **Test manuel** : `dotnet build MordheimLedgerApp/MordheimLedgerApp.csproj -t:Run -f net10.0-android`.
- **Déploiement** : à préciser.

## Composants

| Nom | Chemin | Pile | Lancement |
| --- | --- | --- | --- |
| csharp | `.` | csharp | `dotnet build MordheimLedgerApp/MordheimLedgerApp.csproj -t:Run -f net10.0-android` |

- composant : csharp | . | csharp | dotnet build MordheimLedgerApp/MordheimLedgerApp.csproj -t:Run -f net10.0-android

## Couches de test

`scripts/check.sh` lance les couches unitaire et intégration de chaque composant. `scripts/check.sh --complet` lance en plus les couches fonctionnelles, puis l'entrée fonctionnelle du projet.

| Composant | Couche | Dossier | Commande |
| --- | --- | --- | --- |
| csharp | unitaire | `MordheimLedgerApp.Tests` | `dotnet test MordheimLedgerApp.Tests/MordheimLedgerApp.Tests.csproj --filter "FullyQualifiedName~RulesTests\|FullyQualifiedName~EntityMappingTests\|FullyQualifiedName~HistoryTextTests\|FullyQualifiedName~WhatsNewTests\|FullyQualifiedName~LobbyPresenceTests\|FullyQualifiedName~CaptureLedgerTests\|FullyQualifiedName~GameResultAgreementTests\|FullyQualifiedName~LobbyCipherTests\|FullyQualifiedName~LobbyResumeTests\|FullyQualifiedName~Tests.Presentation"` |
| csharp | intégration | `MordheimLedgerApp.Tests` | `dotnet test MordheimLedgerApp.Tests/MordheimLedgerApp.Tests.csproj --filter "FullyQualifiedName!~RulesTests&FullyQualifiedName!~EntityMappingTests&FullyQualifiedName!~HistoryTextTests&FullyQualifiedName!~WhatsNewTests&FullyQualifiedName!~LobbyPresenceTests&FullyQualifiedName!~CaptureLedgerTests&FullyQualifiedName!~GameResultAgreementTests&FullyQualifiedName!~LobbyCipherTests&FullyQualifiedName!~LobbyResumeTests&FullyQualifiedName!~Tests.Presentation"` |
| csharp | fonctionnelle | sans objet | sans objet |

- couche : csharp | unitaire | MordheimLedgerApp.Tests | dotnet test MordheimLedgerApp.Tests/MordheimLedgerApp.Tests.csproj --filter "FullyQualifiedName~RulesTests|FullyQualifiedName~EntityMappingTests|FullyQualifiedName~HistoryTextTests|FullyQualifiedName~WhatsNewTests|FullyQualifiedName~LobbyPresenceTests|FullyQualifiedName~CaptureLedgerTests|FullyQualifiedName~GameResultAgreementTests|FullyQualifiedName~LobbyCipherTests|FullyQualifiedName~LobbyResumeTests|FullyQualifiedName~Tests.Presentation"
- couche : csharp | integration | MordheimLedgerApp.Tests | dotnet test MordheimLedgerApp.Tests/MordheimLedgerApp.Tests.csproj --filter "FullyQualifiedName!~RulesTests&FullyQualifiedName!~EntityMappingTests&FullyQualifiedName!~HistoryTextTests&FullyQualifiedName!~WhatsNewTests&FullyQualifiedName!~LobbyPresenceTests&FullyQualifiedName!~CaptureLedgerTests&FullyQualifiedName!~GameResultAgreementTests&FullyQualifiedName!~LobbyCipherTests&FullyQualifiedName!~LobbyResumeTests&FullyQualifiedName!~Tests.Presentation"
