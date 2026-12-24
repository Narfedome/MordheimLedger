using System.Text.RegularExpressions;

namespace MordheimLedgerApp.Tests;

/// <summary>Lit les sources de l'appli, que ce projet ne peut pas référencer. Le générateur XAML de MAUI
/// (MauiXamlInflator=SourceGen) ne voit pas la propriété produite par [ObservableProperty] : si une interface ou une base de
/// la classe déclare le même nom, il prend celle-là, en lecture seule, et la saisie n'est jamais écrite. Le build passe,
/// XamlC compris.</summary>
public class ObservablePropertyNamesTests
{
    private sealed class DeclaredType
    {
        public HashSet<string> Ancestors { get; } = new();
        public HashSet<string> Properties { get; } = new();
        public HashSet<string> ObservableProperties { get; } = new();
    }

    private static readonly Regex CommentsAndLiterals = new("""
        "{3}[\s\S]*?"{3}|@"(?:""|[^"])*"|"(?:\\.|[^"\\\n])*"|'(?:\\.|[^'\\\n])+'|//[^\n]*|/\*[\s\S]*?\*/
        """.Trim());

    private static readonly Regex Declarations = new(
        @"\b(?:class|interface|record|struct)\s+(?<type>[A-Z]\w*)(?<header>[^{;]*)"
        + @"|\[ObservableProperty\](?:\s*\[[^\]]*\])*\s*(?:public|protected|internal|private)\b[^=;{]*?(?<observable>\w+)\s*(?=[=;{])"
        + @"|\b(?<property>[A-Z]\w*)\s*(?==>|\{\s*(?:get|set|init)\b)"
        + @"|(?<open>\{)|(?<close>\})|(?<end>;)");

    private static string Root()
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);
        while (!Directory.Exists(Path.Combine(directory.FullName, "MordheimLedgerApp.Presentation"))) directory = directory.Parent!;
        return directory.FullName;
    }

    /// <summary>Types déclarés dans ce projet, morceaux partiels réunis.</summary>
    private static Dictionary<string, DeclaredType> Read(string project)
    {
        var types = new Dictionary<string, DeclaredType>();
        var files = Directory.EnumerateFiles(Path.Combine(Root(), project), "*.cs", SearchOption.AllDirectories)
            .Where(f => !Regex.IsMatch(f, @"[\\/](?:obj|bin)[\\/]"));
        foreach (var file in files)
        {
            // Une accolade ouverte hors d'un type (méthode, initialiseur) empile null.
            var scopes = new Stack<DeclaredType?>();
            DeclaredType? opening = null;
            foreach (Match m in Declarations.Matches(CommentsAndLiterals.Replace(File.ReadAllText(file), " ")))
            {
                if (m.Groups["type"] is { Success: true, Value: var name })
                {
                    if (!types.TryGetValue(name, out opening)) types[name] = opening = new DeclaredType();
                    var bases = Regex.Replace(m.Groups["header"].Value, @"\([^()]*\)|<(?>[^<>]|(?<nested><)|(?<-nested>>))*>|\bwhere\b[\s\S]*", " ").Split(':', 2);
                    if (bases.Length == 2) opening.Ancestors.UnionWith(Regex.Matches(bases[1], @"\w+").Select(b => b.Value));
                }
                else if (m.Groups["open"].Success)
                {
                    scopes.Push(opening);
                    opening = null;
                }
                else if (m.Groups["close"].Success) scopes.Pop();
                else if (m.Groups["end"].Success) opening = null;
                else if (scopes.TryPeek(out var type) && type is not null)
                {
                    if (m.Groups["property"].Success) type.Properties.Add(m.Groups["property"].Value);
                    else
                    {
                        var field = m.Groups["observable"].Value.TrimStart('_');
                        type.ObservableProperties.Add(char.ToUpperInvariant(field[0]) + field[1..]);
                    }
                }
            }
            Assert.True(scopes.Count == 0, $"{file} : accolades mal lues.");
        }
        return types;
    }

    private static IEnumerable<string> AncestorsOf(string name, Dictionary<string, DeclaredType> types) =>
        types.TryGetValue(name, out var type) ? type.Ancestors.Where(a => a != name).SelectMany(a => AncestorsOf(a, types).Prepend(a)).Distinct() : [];

    [Fact]
    public void ObservableProperty_NeverNamedLikeAnInheritedMember()
    {
        var app = Read("MordheimLedgerApp");
        var types = new Dictionary<string, DeclaredType>(app);
        foreach (var (name, type) in Read("MordheimLedgerApp.Presentation").Concat(Read("MordheimLedgerApp.Core"))) types.TryAdd(name, type);

        // La lecture voit bien ce qu'elle doit comparer.
        Assert.Contains("Name", app["WarriorNameSlot"].ObservableProperties);
        Assert.Contains("Archetype", types["IRecruitedHero"].Properties);
        Assert.Contains("IRecruitedHero", AncestorsOf("WarriorNameSlot", types));

        var hidden = (from type in app
                      from ancestor in AncestorsOf(type.Key, types)
                      where types.ContainsKey(ancestor)
                      from property in type.Value.ObservableProperties.Intersect(types[ancestor].Properties)
                      select $"{type.Key}.{property} (déclaré aussi par {ancestor})").ToList();

        Assert.True(hidden.Count == 0, string.Join(", ", hidden));
    }
}
