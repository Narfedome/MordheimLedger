# Test harness

The verification contract of this project. The `check-contract.sh` script of the Izanagi plugin, run by `/izanagi:init`, compares this file with `scripts/check.sh`, the CI and `scripts/dev.sh`.

- **Type**: mobile.
- **Target systems**: windows.
- **Manual test**: `dotnet build MordheimLedgerApp/MordheimLedgerApp.csproj -t:Run -f net10.0-android`.
- **Deployment**: to define.
- **Security domains**: supply-chain.

## Components

| Name | Path | Stack | Launch |
| --- | --- | --- | --- |
| csharp | `.` | csharp | `dotnet build MordheimLedgerApp/MordheimLedgerApp.csproj -t:Run -f net10.0-android` |

- component: csharp | . | csharp | dotnet build MordheimLedgerApp/MordheimLedgerApp.csproj -t:Run -f net10.0-android

## Test layers

`scripts/check.sh` runs the unit and integration layers of each component. `scripts/check.sh --full` also runs the functional layers, then the project's functional entry.

| Component | Layer | Folder | Command |
| --- | --- | --- | --- |
| csharp | unit | `MordheimLedgerApp.Tests` | `dotnet test MordheimLedgerApp.Tests/MordheimLedgerApp.Tests.csproj --filter "FullyQualifiedName~RulesTests\|FullyQualifiedName~EntityMappingTests\|FullyQualifiedName~HistoryTextTests\|FullyQualifiedName~WhatsNewTests\|FullyQualifiedName~LobbyPresenceTests\|FullyQualifiedName~CaptureLedgerTests\|FullyQualifiedName~GameResultAgreementTests\|FullyQualifiedName~LobbyCipherTests\|FullyQualifiedName~LobbyResumeTests\|FullyQualifiedName~Tests.Presentation"` |
| csharp | integration | `MordheimLedgerApp.Tests` | `dotnet test MordheimLedgerApp.Tests/MordheimLedgerApp.Tests.csproj --filter "FullyQualifiedName!~RulesTests&FullyQualifiedName!~EntityMappingTests&FullyQualifiedName!~HistoryTextTests&FullyQualifiedName!~WhatsNewTests&FullyQualifiedName!~LobbyPresenceTests&FullyQualifiedName!~CaptureLedgerTests&FullyQualifiedName!~GameResultAgreementTests&FullyQualifiedName!~LobbyCipherTests&FullyQualifiedName!~LobbyResumeTests&FullyQualifiedName!~Tests.Presentation"` |
| csharp | functional | not applicable | not applicable |

- layer: csharp | unit | MordheimLedgerApp.Tests | dotnet test MordheimLedgerApp.Tests/MordheimLedgerApp.Tests.csproj --filter "FullyQualifiedName~RulesTests|FullyQualifiedName~EntityMappingTests|FullyQualifiedName~HistoryTextTests|FullyQualifiedName~WhatsNewTests|FullyQualifiedName~LobbyPresenceTests|FullyQualifiedName~CaptureLedgerTests|FullyQualifiedName~GameResultAgreementTests|FullyQualifiedName~LobbyCipherTests|FullyQualifiedName~LobbyResumeTests|FullyQualifiedName~Tests.Presentation"
- layer: csharp | integration | MordheimLedgerApp.Tests | dotnet test MordheimLedgerApp.Tests/MordheimLedgerApp.Tests.csproj --filter "FullyQualifiedName!~RulesTests&FullyQualifiedName!~EntityMappingTests&FullyQualifiedName!~HistoryTextTests&FullyQualifiedName!~WhatsNewTests&FullyQualifiedName!~LobbyPresenceTests&FullyQualifiedName!~CaptureLedgerTests&FullyQualifiedName!~GameResultAgreementTests&FullyQualifiedName!~LobbyCipherTests&FullyQualifiedName!~LobbyResumeTests&FullyQualifiedName!~Tests.Presentation"
