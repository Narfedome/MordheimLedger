namespace MordheimLedgerApp.Tests.Presentation;

/// <summary>Tests qui changent la langue d'AppText (singleton) : jamais en même temps qu'un autre test.</summary>
[CollectionDefinition(Name, DisableParallelization = true)]
public sealed class AppTextCollection
{
    public const string Name = "AppText";
}
