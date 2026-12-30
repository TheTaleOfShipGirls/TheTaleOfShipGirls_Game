using System.Reflection;
using System.Text.RegularExpressions;
using System.Xml.Linq;
using Xunit;

namespace Maritime.Tests;

public class ArchitectureTests
{
    [Theory]
    [InlineData("src/Contracts/Contracts.csproj", "")]
    [InlineData("src/Simulation/Simulation.csproj", "Contracts")]
    [InlineData("src/Adapters/Adapters.csproj", "Contracts")]
    [InlineData("src/Hosts/Desk/Desk.csproj", "Simulation")]
    [InlineData("src/Hosts/Headless/Headless.csproj", "Adapters Simulation")]
    [InlineData("src/Hosts/Desktop/Desktop.csproj", "Adapters Desk Simulation")]
    public void Projects_reference_only_their_permitted_projects(string project, string permitted)
    {
        var actual = Items(project, "ProjectReference").Select(path => Path.GetFileNameWithoutExtension(path)).Order();
        Assert.Equal(permitted.Split(' ', StringSplitOptions.RemoveEmptyEntries), actual);
    }

    [Fact]
    public void Every_source_project_is_covered_by_the_dependency_rule()
    {
        var projects = Directory.GetFiles(Repo.PathTo("src"), "*.csproj", SearchOption.AllDirectories);
        Assert.Equal(6, projects.Length);
    }

    [Theory]
    [InlineData("src/Contracts/Contracts.csproj")]
    [InlineData("src/Simulation/Simulation.csproj")]
    [InlineData("src/Hosts/Desk/Desk.csproj")]
    public void Core_projects_and_the_desk_ship_no_packages_and_ban_nondeterministic_calls(string project)
    {
        Assert.Equal(["Microsoft.CodeAnalysis.BannedApiAnalyzers"], Items(project, "PackageReference"));
        Assert.Contains(Items(project, "AdditionalFiles"), path => path.EndsWith("BannedSymbols.txt"));
    }

    [Fact]
    public void Only_the_desktop_host_uses_the_engine()
    {
        foreach (var path in Directory.GetFiles(Repo.PathTo("src"), "*.csproj", SearchOption.AllDirectories))
        {
            var sdk = (string?)XDocument.Load(path).Root!.Attribute("Sdk");
            Assert.Empty(Items(path, "Reference"));
            Assert.Equal(path.EndsWith("Desktop.csproj") ? "Godot.NET.Sdk/4.8.0" : "Microsoft.NET.Sdk", sdk);
        }
        foreach (var project in new[] { "Adapters/Adapters", "Hosts/Headless/Headless", "Hosts/Desktop/Desktop" })
            Assert.Empty(Items($"src/{project}.csproj", "PackageReference"));
    }

    [Fact]
    public void Core_types_hold_no_floating_point_values()
    {
        const BindingFlags all = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public
            | BindingFlags.NonPublic | BindingFlags.DeclaredOnly;
        var offenders = new[] { typeof(Scenario).Assembly, typeof(ScenarioCheck).Assembly }
            .SelectMany(assembly => assembly.GetTypes())
            .SelectMany(type => type.GetFields(all))
            .Where(field => HasFloat(field.FieldType))
            .Select(field => $"{field.DeclaringType}.{field.Name}");
        Assert.Empty(offenders);
    }

    [Theory]
    [InlineData("Battle")]
    [InlineData("Economy")]
    [InlineData("Government")]
    [InlineData("Intelligence")]
    [InlineData("Kernel")]
    [InlineData("Narrative")]
    [InlineData("Operations")]
    [InlineData("People")]
    [InlineData("Planning")]
    [InlineData("World")]
    public void Modules_do_not_mention_other_modules(string module)
    {
        Assert.Contains(module, Modules);
        // Its types are out of reach without its namespace. A property may be called Government.
        var forbidden = string.Join('|', Modules.Where(x => x != module).Select(x => $@"Simulation\.{x}|(?<!\.){x}\."));
        // The parent folder composes modules, so no module may name its types.
        var composition = string.Join('|', Directory.GetFiles(Repo.PathTo("src/Simulation"), "*.cs")
            .SelectMany(File.ReadLines)
            .Select(line => Regex.Match(line, @"^(?:public|internal) .*?\b(?:class|record|struct) (\w+)").Groups[1].Value)
            .Where(name => name.Length > 0).Distinct());
        Assert.Contains("CampaignState", composition);
        var files = Directory.GetFiles(Repo.PathTo($"src/Simulation/{module}"), "*.cs", SearchOption.AllDirectories);
        Assert.NotEmpty(files);
        var code = files.SelectMany(File.ReadLines).Where(line => !line.TrimStart().StartsWith("//"));
        Assert.DoesNotContain(code, line => Regex.IsMatch(line, $@"\b(?:{forbidden}|(?:{composition})\b)"));
    }

    private static string[] Modules => [.. Directory.GetDirectories(Repo.PathTo("src/Simulation")).Select(path => Path.GetFileName(path)).Where(name => name is not ("bin" or "obj")).Order(StringComparer.Ordinal)];

    /// <summary>The rules above and below read names in the source. A namespace that comes from elsewhere, or under another name, would pass them.</summary>
    [Fact]
    public void No_namespace_is_hidden()
    {
        var projects = Directory.GetFiles(Repo.PathTo("."), "*.*", SearchOption.AllDirectories)
            .Where(path => Path.GetExtension(path) is ".csproj" or ".props" or ".targets" && !path.Contains($"{Path.DirectorySeparatorChar}obj{Path.DirectorySeparatorChar}"));
        Assert.DoesNotContain(projects, path => XDocument.Load(path).Descendants().Any(item => item.Name.LocalName == "Using"));
        var code = Directory.GetFiles(Repo.PathTo("src"), "*.cs", SearchOption.AllDirectories)
            .Where(path => !path.Contains($"{Path.DirectorySeparatorChar}obj{Path.DirectorySeparatorChar}") && !path.Contains(".godot"));
        // A file in the simulation's namespace could name its modules without the word Simulation.
        Assert.DoesNotContain(code.Where(path => !path.StartsWith(Repo.PathTo("src/Simulation") + Path.DirectorySeparatorChar)).SelectMany(File.ReadLines),
            line => Regex.IsMatch(line, @"^\s*namespace\s+Maritime\.Simulation\b"));
        Assert.DoesNotContain(code.SelectMany(File.ReadLines), line => Regex.IsMatch(line, @"^\s*(?:global\s+using\b|using\s+@?\w+\s*=)"));
    }

    /// <summary>
    /// The files above the modules make a change atomic. A new rule belongs into the module that owns its state, so a
    /// new file here needs a reason and a line in this list. See ADR-0009.
    /// </summary>
    [Fact]
    public void No_new_rules_gather_above_the_modules() => Assert.Equal(
        // A sailing of cargo takes from one module, measures its way in a second and asks a third who may know.
        ["Campaign.cs", "CampaignState.cs", "CargoRules.cs", "Comparison.cs", "Describe.cs",
            // Abilities belong to people, who holds a post to governments, and what may be loaded to the economy.
            "DutyRules.cs",
            // An order that somebody thinks of is checked by the rules for orders and played on the stocks that supply knows of.
            "ForecastRules.cs",
            // Reads what the cut wrote, for screens. It puts events and those who heard of them together again.
            "HistoryPages.cs", "HistoryRules.cs",
            // What needs a leader is told by stocks, by reports and by ships together.
            "LeaderRules.cs", "NewsRules.cs", "Observed.cs", "OrderRules.cs", "PeopleCheck.cs", "PeopleRules.cs",
            "Replay.cs", "ScenarioCheck.cs", "ScenarioV2Check.cs", "StateCodec.cs", "StateReader.cs",
            // Coming to some waters or being called back moves ships, writes events and can save a meeting.
            "StayRules.cs",
            // The close of a day changes stocks, writes events and asks who holds an office.
            "SupplyRules.cs",
            // What a war changes on the day it begins, for ships, agreements and the record together.
            "WarRules.cs",
            // Words in a file become commands of several modules, and all or none of them are carried out.
            "WrittenOrders.cs",
            // A battle is told who is in a zone, and what it leaves changes ships, guns, posts and promises in one minute.
            "ZoneRules.cs"],
        Directory.GetFiles(Repo.PathTo("src/Simulation"), "*.cs").Select(path => Path.GetFileName(path)).Order(StringComparer.Ordinal));

    /// <summary>Its rules belong to three modules. It can only get shorter: lower the number with it.</summary>
    [Fact]
    public void The_shared_people_rules_do_not_grow() => Assert.InRange(File.ReadLines(Repo.PathTo("src/Simulation/PeopleRules.cs")).Count(), 1, 398);

    /// <summary>A host goes through Campaign and Contracts. These are the only calls past them, and each is a pure function.</summary>
    [Fact]
    public void Hosts_do_not_reach_into_modules()
    {
        const string module = @"\b(?:Kernel|World|Operations|Government|People|Economy|Battle|Intelligence|Narrative|Planning)\b";
        var reaches = Directory.GetFiles(Repo.PathTo("src"), "*.cs", SearchOption.AllDirectories)
            .Where(path => !path.Contains($"{Path.DirectorySeparatorChar}obj{Path.DirectorySeparatorChar}") && !path.StartsWith(Repo.PathTo("src/Simulation") + Path.DirectorySeparatorChar))
            .SelectMany(path => File.ReadLines(path).Select(line => Regex.Match(line, $@"\bSimulation\.({module})")).Where(match => match.Success)
                .Select(match => $"{Path.GetFileName(path)} {match.Groups[1].Value}"))
            .Distinct().Order(StringComparer.Ordinal);
        // The travel time of a planned voyage, and the check of a world file.
        Assert.Equal(["Board.cs Operations", "Program.cs World", "WorldChart.cs World"], reaches);
    }

    [Fact]
    public void Every_simulation_module_is_covered_by_the_module_rule() =>
        Assert.Equal(["Battle", "Economy", "Government", "Intelligence", "Kernel", "Narrative", "Operations", "People", "Planning", "World"], Modules);

    private static bool HasFloat(Type type) =>
        type == typeof(float) || type == typeof(double) || type == typeof(Half) || type == typeof(decimal)
        || (type.HasElementType && HasFloat(type.GetElementType()!))
        || type.GetGenericArguments().Any(HasFloat);

    private static IEnumerable<string> Items(string project, string name) =>
        XDocument.Load(Repo.PathTo(project)).Descendants(name).Select(item => (string)item.Attribute("Include")!);

    /// <summary>The convoy scene draws what the desk hands out. See ADR-0008.</summary>
    [Fact]
    public void Only_the_harbour_scene_uses_the_simulation()
    {
        string[] Users(string banned) => [.. Directory.GetFiles(Repo.PathTo("src/Hosts/Desktop"), "*.cs").Where(file => File.ReadLines(file)
            .Any(line => !line.TrimStart().StartsWith("//") && Regex.IsMatch(line, $@"\b({banned})\b"))).Select(file => Path.GetFileName(file)).Order()];
        Assert.Equal(["Harbor.cs", "UiCheck.cs"], Users("Simulation|Campaign|SailConvoy|DispatchEscort"));
        // What the script of a run still has in store is not for the screen either.
        Assert.Equal(["Harbor.cs"], Users("Interruption|InterruptAfter|DecideBefore|Scenario"));
        // Only the check may compare a run with its pinned end.
        Assert.Equal(["ConvoyCheck.cs", "Harbor.cs", "UiCheck.cs"], Users("Checksum"));
    }

    /// <summary>What a leader is shown has to pass through one class. See ADR-0007.</summary>
    [Fact]
    public void Only_one_class_of_the_desk_reads_the_campaign()
    {
        var folder = Repo.PathTo("src/Hosts/Desk");
        // The class has other names for these, so any receiver counts.
        string[] reads = [".View(", ".Reports(", ".Forecast(", ".Preview(", ".State."];
        var readers = Directory.GetFiles(folder, "*.cs").Where(file => reads.Any(read => File.ReadAllText(file).Contains(read, StringComparison.Ordinal)));
        Assert.Equal(["LeaderFacts.cs"], readers.Select(Path.GetFileName));
    }
}
