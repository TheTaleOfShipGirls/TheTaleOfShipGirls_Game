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
    [InlineData("promises[].outcome", typeof(Outcome), null)]
    [InlineData("letters[].answer", typeof(LetterAnswer), null)]
    [InlineData("orders[].decidedBy", typeof(Decider), null)]
    public void The_contract_lists_every_code(string field, Type codes, string? never)
    {
        var row = Readme.Split('\n').Single(line => line.StartsWith($"| `{field}` |", StringComparison.Ordinal));
        Assert.Equal(
            Enum.GetValues(codes).Cast<Enum>().Where(x => x.ToString() != never).Select(PeopleRules.Code).Order(StringComparer.Ordinal),
            Codes.Matches(row).Select(x => x.Groups[1].Value).Order(StringComparer.Ordinal));
    }

    /// <summary>The four numbering errors stop a program that hands in orders. A script cannot cause them.</summary>
    [Fact]
    public void The_contract_lists_every_refusal()
    {
        var all = typeof(OrderCodes).GetFields(BindingFlags.Public | BindingFlags.Static).Select(x => (string)x.GetRawConstantValue()!);
        string[] numbering = [OrderCodes.Duplicate, OrderCodes.Conflict, OrderCodes.Stale, OrderCodes.Gap];
        var listed = Codes.Matches(Readme).Select(x => x.Groups[1].Value).ToHashSet();
        Assert.Equal([], all.Except(numbering).Except(listed));
    }
}
