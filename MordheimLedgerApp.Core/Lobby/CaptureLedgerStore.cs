namespace MordheimLedgerApp.Core.Lobby;

/// <summary>Registre des captifs d'un invité, gardé dans « &lt;racine&gt;/lobby/captures.json » pour une appli relancée. Un
/// fichier et non une préférence : Windows limite une préférence à 8 Ko. Aucune méthode ne lève : garder le registre ne
/// doit jamais empêcher la partie de continuer.</summary>
/// <param name="rootDirectory">Dossier des données de l'appli (un dossier temporaire en test).</param>
/// <param name="onError">Écriture, lecture ou suppression ratée : l'opération et son erreur, à journaliser.</param>
public sealed class CaptureLedgerStore(string rootDirectory, Action<string, Exception> onError)
{
    private readonly string _folder = Path.Combine(rootDirectory, "lobby");

    private string FilePath => Path.Combine(_folder, "captures.json");
    private string PartialPath => FilePath + ".tmp";

    /// <summary>Écrit à côté puis remplace : une appli tuée pendant l'écriture laisse le registre précédent entier.</summary>
    public void Save(CaptureLedger ledger) => Try(nameof(Save), () =>
    {
        Directory.CreateDirectory(_folder);
        File.WriteAllText(PartialPath, ledger.ToJson());
        File.Move(PartialPath, FilePath, overwrite: true);
    });

    /// <summary>Registre gardé pour ce joueur ; vide s'il n'y en a pas ou s'il est illisible (CaptureLedger.FromJson).</summary>
    public CaptureLedger Load(string me)
    {
        string? json = null;
        Try(nameof(Load), () =>
        {
            try
            {
                json = File.ReadAllText(FilePath);
            }
            catch (Exception ex) when (ex is FileNotFoundException or DirectoryNotFoundException)
            {
                // Rien de gardé.
            }
        });
        return CaptureLedger.FromJson(json, me);
    }

    public void Delete() => Try(nameof(Delete), () =>
    {
        if (!Directory.Exists(_folder)) return;
        File.Delete(PartialPath);
        File.Delete(FilePath);
    });

    private void Try(string operation, Action action)
    {
        try
        {
            action();
        }
        catch (Exception ex)
        {
            onError(operation, ex);
        }
    }
}
