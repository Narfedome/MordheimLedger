using System.Text.RegularExpressions;

namespace MordheimLedgerApp.Tests;

/// <summary>Lit les sources de l'appli, que ce projet ne peut pas référencer, et celles de Presentation. Le générateur XAML de MAUI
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
    private static Dictionary<string, DeclaredType> Read(string project) =>
        Parse(Directory.EnumerateFiles(Path.Combine(Root(), project), "*.cs", SearchOption.AllDirectories)
            .Where(f => !Regex.IsMatch(f, @"[\\/](?:obj|bin)[\\/]")).Select(f => (f, File.ReadAllText(f))));

    private static Dictionary<string, DeclaredType> Parse(IEnumerable<(string File, string Text)> sources)
    {
        var types = new Dictionary<string, DeclaredType>();
        foreach (var (file, text) in sources)
        {
            // Une accolade ouverte hors d'un type (méthode, initialiseur) empile null.
            var scopes = new Stack<DeclaredType?>();
            DeclaredType? opening = null;
            foreach (Match m in Declarations.Matches(CommentsAndLiterals.Replace(text, " ")))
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

    /// <summary>[ObservableProperty] d'un type de ce projet, masquées par un ancêtre du projet ou d'un projet qu'il référence.</summary>
    private static List<string> Hidden(Dictionary<string, DeclaredType> project, params Dictionary<string, DeclaredType>[] references)
    {
        var types = new Dictionary<string, DeclaredType>(project);
        foreach (var (name, type) in references.SelectMany(r => r)) types.TryAdd(name, type);

        return (from type in project
                from ancestor in AncestorsOf(type.Key, types)
                where types.ContainsKey(ancestor)
                from property in type.Value.ObservableProperties.Intersect(types[ancestor].Properties)
                select $"{type.Key}.{property} (déclaré aussi par {ancestor})").ToList();
    }

    [Fact]
    public void ObservableProperty_NeverNamedLikeAnInheritedMember()
    {
        var app = Read("MordheimLedgerApp");
        var presentation = Read("MordheimLedgerApp.Presentation");
        var core = Read("MordheimLedgerApp.Core");

        // La lecture voit bien ce qu'elle doit comparer.
        Assert.Contains("IsRecruited", app["HiredSwordRecruitRow"].ObservableProperties);
        Assert.Contains("Name", presentation["WarriorNameSlot"].ObservableProperties);
        Assert.Contains("Equipment", presentation["RecruitSlot"].Properties);
        Assert.Contains("RecruitSlot", AncestorsOf("WarriorNameSlot", presentation));

        // Seul nom partagé admis : la vue du duel lie cette interface, dont la propriété est modifiable.
        var writable = Hidden(presentation, core).Where(h => h.EndsWith(".WonPitFight (déclaré aussi par IPitFightOutcome)"));
        var hidden = Hidden(app, presentation, core).Concat(Hidden(presentation, core).Except(writable)).ToList();

        Assert.True(hidden.Count == 0, string.Join(", ", hidden));
    }

    /// <summary>Le défaut d'origine : le nom d'une recrue, déclaré en lecture seule par une interface d'un autre projet.</summary>
    [Fact]
    public void ObservableProperty_NamedLikeAMemberOfAnInheritedInterface_IsFound()
    {
        var presentation = Parse([("IRecruit.cs", "public interface IRecruit { string Name { get; } string TypeLabel { get; } }")]);
        var app = Parse(
        [
            ("Slot.cs", "public abstract partial class Slot<T> : ObservableObject, IRecruit { }"),
            ("HeroSlot.cs", """
                public partial class HeroSlot : Slot<Hero>
                {
                    [ObservableProperty]
                    [NotifyPropertyChangedFor(nameof(Label))]
                    private string name = string.Empty;

                    [ObservableProperty]
                    private int count;
                }
                """),
        ]);

        Assert.Equal(["HeroSlot.Name (déclaré aussi par IRecruit)"], Hidden(app, presentation));
    }
}
