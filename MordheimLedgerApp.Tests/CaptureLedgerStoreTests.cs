using MordheimLedgerApp.Core.Lobby;

namespace MordheimLedgerApp.Tests;

/// <summary>Registre des captifs gardé dans un fichier pour une appli relancée : relu, effacé, et jamais une erreur pour la
/// partie en cours.</summary>
public sealed class CaptureLedgerStoreTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), $"mordheimledger-lobby-{Guid.NewGuid()}");
    private readonly List<string> _errors = [];
    private readonly CaptureLedgerStore _store;

    public CaptureLedgerStoreTests()
    {
        Directory.CreateDirectory(_root);
        _store = Store();
    }

    public void Dispose() => Directory.Delete(_root, recursive: true);

    private CaptureLedgerStore Store() => new(_root, (operation, _) => _errors.Add(operation));

    private string FilePath => Path.Combine(_root, "lobby", "captures.json");

    private static CaptureLedger LedgerWith(params int[] warriorIds)
    {
        var ledger = new CaptureLedger("cyril");
        foreach (var id in warriorIds) ledger.Declare(id, "marc", $"Guerrier {id}", "Champion", "Les Roses Sanglantes");
        return ledger;
    }

    [Fact]
    public void Save_ThenLoad_AfterARelaunch_LastSaveWins()
    {
        _store.Save(LedgerWith(1));
        var ledger = LedgerWith(1, 2);
        _store.Save(ledger);

        Assert.Equal(ledger.Mine, Store().Load("cyril").Mine);
        Assert.Equal(["Guerrier 1", "Guerrier 2"], Store().Load("cyril").Mine.Select(c => c.WarriorName));
        Assert.Equal([FilePath], Directory.GetFiles(_root, "*", SearchOption.AllDirectories));
        Assert.Empty(_errors);
    }

    /// <summary>Plus de captifs que n'en tenait une préférence de Windows (8 Ko).</summary>
    [Fact]
    public void Save_LargeLedger_IsKept()
    {
        _store.Save(LedgerWith([.. Enumerable.Range(1, 100)]));

        Assert.True(new FileInfo(FilePath).Length > 8 * 1024);
        Assert.Equal(100, _store.Load("cyril").Mine.Count);
    }

    [Fact]
    public void Load_NothingKept_IsEmpty_WithoutError()
    {
        Assert.Empty(_store.Load("cyril").Mine);
        Assert.Empty(_errors);
    }

    /// <summary>Fichier coupé au milieu : rien n'est repris à moitié.</summary>
    [Fact]
    public void Load_HalfWrittenFile_IsEmpty()
    {
        _store.Save(LedgerWith(1, 2));
        var json = File.ReadAllText(FilePath);
        File.WriteAllText(FilePath, json[..(json.Length / 2)]);

        Assert.Empty(_store.Load("cyril").Mine);
    }

    [Fact]
    public void Delete_ForgetsTheLedger_AndCanBeRepeated()
    {
        _store.Delete();
        _store.Save(LedgerWith(1));

        _store.Delete();
        _store.Delete();

        Assert.Empty(_store.Load("cyril").Mine);
        Assert.Empty(Directory.GetFiles(_root, "*", SearchOption.AllDirectories));
        Assert.Empty(_errors);
    }

    /// <summary>Un dossier à la place du fichier fait échouer les trois opérations : signalé, jamais levé.</summary>
    [Fact]
    public void Failures_AreReported_NeverThrown()
    {
        Directory.CreateDirectory(FilePath);

        _store.Save(LedgerWith(1));
        var loaded = _store.Load("cyril");
        _store.Delete();

        Assert.Equal("cyril", loaded.Me);
        Assert.Empty(loaded.Mine);
        Assert.Equal(["Save", "Load", "Delete"], _errors);
    }
}
