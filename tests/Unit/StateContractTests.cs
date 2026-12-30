using System.Reflection;
using System.Text.RegularExpressions;
using Maritime.Simulation;
using Xunit;

namespace Maritime.Tests;

/// <summary>The codes that contracts/README.md promises to readers of the state output. tests/check.py compares the fields.</summary>
public sealed partial class StateContractTests
{
    private static readonly string Readme = File.ReadAllText(Repo.PathTo("contracts/README.md"));

    [GeneratedRegex("`([A-Z_]+)`")]
    private static partial Regex Codes { get; }

    [Theory]
    [InlineData("commitments[].kind", typeof(CommitmentKind), null)]
    [InlineData("commitments[].outcome", typeof(Outcome), nameof(Outcome.PartlyKept))]
    [InlineData("promises[].outcome", typeof(Outcome), nameof(Outcome.Lapsed))]
    [InlineData("letters[].answer", typeof(LetterAnswer), null)]
    [InlineData("orders[].decidedBy", typeof(Decider), null)]
    public void The_contract_lists_every_code(string field, Type codes, string? never)
    {
        Assert.Equal(
            Enum.GetValues(codes).Cast<Enum>().Where(x => x.ToString() != never).Select(PeopleRules.Code).Order(StringComparer.Ordinal),
            Listed(field).Order(StringComparer.Ordinal));
    }

    /// <summary>
    /// Compares both ways, in the two paragraphs that list them. The four numbering errors stop a program that hands in
    /// orders. A script cannot cause them.
    /// </summary>
    [Fact]
    public void The_contract_lists_every_refusal_and_no_other()
    {
        var all = typeof(OrderCodes).GetFields(BindingFlags.Public | BindingFlags.Static).Select(x => (string)x.GetRawConstantValue()!);
        string[] numbering = [OrderCodes.Duplicate, OrderCodes.Conflict, OrderCodes.Stale, OrderCodes.Gap];
        // The other codes of the economy belong to its file, its days or orders that do not exist yet.
        string[] station = [EconomyCodes.UnknownGood, EconomyCodes.UnknownHullClass, EconomyCodes.NoYard, EconomyCodes.YardBusy, EconomyCodes.ForeignFleet, EconomyCodes.NoProject, EconomyCodes.ProjectTaken,
            EconomyCodes.NoShipping, EconomyCodes.ShippingCapacity, EconomyCodes.ShippingBusy, EconomyCodes.CargoReserve];
        var lines = Readme.Split('\n');
        var listed = new[] { "Exit 1 reports `INVALID_REPLAY`", "Reasons in v2: " }
            .SelectMany(start => Codes.Matches(lines.Single(line => line.StartsWith(start, StringComparison.Ordinal)))).Select(x => x.Groups[1].Value);
        Assert.Equal(all.Except(numbering).Concat(station).Concat(["INVALID_REPLAY", "REPLAY_TIME"]).Order(StringComparer.Ordinal), listed.Distinct().Order(StringComparer.Ordinal));
    }

    [Fact]
    public void The_contract_lists_the_results_of_orders_that_were_not_refused()
    {
        var scenario = ComparisonTests.Sample();
        var campaign = Campaign.Start(scenario, 7);
        foreach (var ships in new[] { new[] { "sh-a1", "sh-a2" }, ["sh-a2"] })
            campaign.Submit(new("po-af", campaign.NextNumber("po-af"), new SailConvoy(new("cv-1"), [.. ships.Select(x => new EscortId(x))])));
        campaign.AdvanceTo(new(1));
        Assert.Equal(Observed.Of(campaign, scenario).Orders.Select(x => x.Result).Order(StringComparer.Ordinal), Listed("orders[].result").Order(StringComparer.Ordinal));
    }

    [Fact]
    public void The_contract_names_the_version_that_is_written()
    {
        var scenario = ComparisonTests.Sample();
        var version = Observed.Of(Campaign.Start(scenario, 7), scenario).StateVersion;
        Assert.Contains($"| `stateVersion` | number | {version} |\n", Readme, StringComparison.Ordinal);
        Assert.Contains($"`stateVersion` is {version}.", Readme, StringComparison.Ordinal);
    }

    private static IEnumerable<string> Listed(string field) =>
        Codes.Matches(Readme.Split('\n').Single(line => line.StartsWith($"| `{field}` |", StringComparison.Ordinal))).Select(x => x.Groups[1].Value);
}
