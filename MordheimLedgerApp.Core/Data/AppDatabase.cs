// Stryker disable all : requêtes sqlite-net (arbres d'expression) - un mutant y empêche la traduction SQL et fausse les tests de mutation (voir MordheimLedgerApp.Tests/stryker-config.json).
using System.Collections.Concurrent;
using System.Reflection;
using System.Text.Json;
using MordheimLedgerApp.Core.Data.Entities;
using MordheimLedgerApp.Core.Data.Entities.Library;
using MordheimLedgerApp.Core.Models.Library;
using SQLite;

namespace MordheimLedgerApp.Core.Data;

public partial class AppDatabase
{

    private readonly SQLiteAsyncConnection _db;

    public SQLiteAsyncConnection Connection => _db;

    /// <summary>
    /// Table creation, run at construction. Data services must await this before their first query:
    /// SQLiteAsyncConnection does not guarantee ordering between operations, so a query issued before
    /// init completes could hit "no such table" on first launch.
    /// </summary>
    public Task Initialization { get; }

    /// <param name="officialSeed">Ouvre la seed.db3 embarquée dans l'appli (null en tests/outils) : si elle est
    /// fournie, l'initialisation synchronise le contenu officiel dès que l'empreinte des JSON embarqués diffère
    /// de celle enregistrée en base - voir SeedContent, SyncOfficialContentAsync, StartupSyncReport.</param>
    public AppDatabase(string path, Func<Task<Stream>>? officialSeed = null)
    {
        _officialSeed = officialSeed;
        _db = new SQLiteAsyncConnection(path);
        // Toute écriture ORM (Insert/Update/Delete, d'où qu'elle vienne) évince la table concernée du
        // cache - les DELETE en SQL brut ne déclenchent pas cet événement, voir InvalidateCachedTable.
        _db.GetConnection().TableChanged += (_, e) => InvalidateCachedTable(e.Table.MappedType);
        Initialization = InitializeAsync();
    }

    // --- Cache de lecture (2026-09-24) -------------------------------------------------------------
    // Le catalogue (Library) est relu en entier à chaque Get*Async - et chaque Get*Async en rappelle
    // d'autres (GetEquipmentItemsAsync -> GetSpecialRulesAsync, GetDramatisPersonaeAsync -> équipement +
    // compétences + règles...), si bien que l'ouverture du wizard Fin de Partie relisait la même table
    // d'équipement ~5 fois et les règles spéciales ~10 fois. On ne cache que les LIGNES BRUTES (entités)
    // et les traductions, jamais les modèles : chaque appel reconstruit des modèles neufs, donc aucun
    // écran ne partage d'instance mutable avec un autre. Les listes renvoyées ne doivent pas être
    // modifiées (IReadOnlyList), ni les entités qu'elles contiennent (les Save* relisent via FindAsync).
    private readonly ConcurrentDictionary<Type, Task<object>> _tableCache = new();

    private int _dataVersion;

    /// <summary>Change à chaque écriture en base (toute table, voir InvalidateCachedTable) - un écran
    /// qui note cette valeur à son chargement sait, en revenant dessus, si quelque chose a pu changer
    /// depuis, sans tout relire (2026-11-03 : le Codex relisait et redessinait toute la section Bandes à
    /// chaque retour sur l'onglet).</summary>
    public int DataVersion => Volatile.Read(ref _dataVersion);

    private List<Action>? _afterCommit;

    /// <summary>Contenu complet de la table T, lu une fois puis servi depuis la mémoire jusqu'à la
    /// prochaine écriture sur T. Réservé aux tables du catalogue et aux traductions (petites, lues bien
    /// plus souvent qu'écrites).</summary>
    internal async Task<IReadOnlyList<T>> CachedTableAsync<T>() where T : new()
    {
        var task = _tableCache.GetOrAdd(typeof(T), async _ => (object)await _db.Table<T>().ToListAsync());
        try
        {
            return (IReadOnlyList<T>)await task;
        }
        catch
        {
            // Ne pas garder une lecture en échec en cache pour toujours.
            _tableCache.TryRemove(new KeyValuePair<Type, Task<object>>(typeof(T), task));
            throw;
        }
    }

    /// <summary>À appeler après tout DELETE/UPDATE en SQL brut (ExecuteAsync) sur une table cachée -
    /// seules les écritures ORM passent par TableChanged.</summary>
    internal void InvalidateCachedTable(Type entityType)
    {
        _tableCache.TryRemove(entityType, out _);
        Interlocked.Increment(ref _dataVersion);
    }

    internal void InvalidateCachedTable<T>() => InvalidateCachedTable(typeof(T));

    private void InvalidateAllCachedTables()
    {
        _tableCache.Clear();
        Interlocked.Increment(ref _dataVersion);
    }

    /// <summary>Effet hors base (ex. suppression d'un fichier photo) : tout de suite hors transaction, sinon
    /// seulement si la transaction en cours est validée - un ROLLBACK ne peut pas ramener un fichier effacé.</summary>
    internal void RunAfterCommit(Action action)
    {
        if (_afterCommit is { } pending) pending.Add(action);
        else action();
    }

    private async Task InitializeAsync()
    {
        await CreateAllTablesAsync();

        // Chaque étape dans une transaction : sans elle, chaque Insert/Update/Delete est sa propre
        // transaction implicite, donc un flush disque par ligne - mesuré le 2026-09-24 : ~45 s au premier
        // lancement et ~4,5 s à CHAQUE lancement (quasi tout dans ResyncExplorationResultsAsync, ~200 lignes
        // supprimées/réinsérées une à une), que tout service attend via Initialization avant sa première
        // requête. Trois temps, dans cet ordre :
        // 1. seed (base vide) ou identification des entrées officielles d'une base d'avant les ids stables ;
        // 2. synchro du contenu officiel (sa propre transaction) - elle a remplacé les anciens Backfill* du
        //    catalogue (race des bandes, profil racial, nouveaux objets, Dramatis Personae...) ;
        // 3. réparation des parties jouées, que la synchro ne touche jamais - APRÈS elle, pour s'appuyer sur un
        //    catalogue déjà à jour (ex. les maximums raciaux d'un guerrier viennent du profil de son archétype).
        await RunInTransactionAsync(SeedOrIdentifyOfficialContentAsync);
        await SyncOfficialContentOnStartupAsync();
        await RunInTransactionAsync(RepairPlayedDataAsync);
    }

    /// <summary>BEGIN/COMMIT explicites plutôt que SQLiteAsyncConnection.RunInTransactionAsync, qui
    /// n'accepte qu'un callback synchrone sur SQLiteConnection - tout le pipeline de seed est écrit en
    /// async contre _db. Sûr ici : SQLiteAsyncConnection sérialise tout sur une seule connexion par
    /// chemin, et aucun appelant n'écrit en parallèle (tous les services attendent Initialization,
    /// ResetAsync aussi). Ne pas appeler d'InsertAllAsync/RunInTransactionAsync à l'intérieur : sqlite-
    /// net ouvrirait son propre BEGIN, refusé dans une transaction déjà ouverte.
    /// Public pour l'enregistrement de la Fin de partie (IWarbandService.RunInTransactionAsync) : une
    /// vingtaine d'écritures qui doivent passer toutes ou pas du tout.</summary>
    public async Task RunInTransactionAsync(Func<Task> work)
    {
        await _db.ExecuteAsync("BEGIN TRANSACTION");
        _afterCommit = [];
        try
        {
            await work();
            await _db.ExecuteAsync("COMMIT");
            var actions = _afterCommit;
            _afterCommit = null;
            foreach (var action in actions) action();
        }
        catch
        {
            _afterCommit = null;
            await _db.ExecuteAsync("ROLLBACK");
            throw;
        }
        finally
        {
            // Seed/backfill/reset écrivent aussi en SQL brut (DROP, DELETE) - invisible pour
            // TableChanged, et un ROLLBACK annulerait des lignes éventuellement déjà cachées.
            InvalidateAllCachedTables();
        }
    }

    private async Task SeedOrIdentifyOfficialContentAsync()
    {
        // First-launch only: if the archetype catalog is empty, nothing has been seeded yet (and
        // nothing the player made is at risk of being duplicated).
        if (await _db.Table<WarbandArchetypeEntity>().CountAsync() == 0)
            await SeedOfficialContentAsync();

        await AssignOfficialIdsOnceAsync();
    }

    /// <summary>Wipes every table (all campaign data AND Library edits/custom content) and recreates +
    /// reseeds from the bundled JSON - lets the Settings "Réinitialiser" button re-run the seed after a
    /// Core schema/data change without the user manually deleting the db file. Also clears the
    /// find-or-create caches (SpecialRule/Mutation/MagicSchool) since an id resolved during a previous
    /// seeding pass is meaningless against the fresh tables.</summary>
    public async Task ResetAsync()
    {
        await Initialization;
        await DropAllTablesAsync();
        InvalidateAllCachedTables();
        ClearSeedLookups();
        await CreateAllTablesAsync();
        await RunInTransactionAsync(async () =>
        {
            await SeedOfficialContentAsync();

            // Pas dans SeedOfficialContentAsync (voir ResyncExplorationResultsAsync, appelée à chaque
            // lancement plutôt que gardée derrière son garde-fou "catalogue vide") - après un DropTableAsync
            // complet ci-dessus, la table est garantie vide, un seed direct suffit ici (pas besoin du
            // nettoyage préalable que fait ResyncExplorationResultsAsync sur une base déjà peuplée).
            await SeedExplorationResultsAsync();
        });
    }
}
