using System.Security.Cryptography;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Serialization;
using Maritime.Simulation;

namespace Maritime.Headless;

/// <summary>Plays eight runs for each script from one save and writes what every run did. See contracts/README.md.</summary>
internal static class Compare
{
    private static readonly JsonSerializerOptions Options = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        WriteIndented = true,
        NewLine = "\n",
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
        DefaultIgnoreCondition = JsonIgnoreCondition.Never
    };

    public static string Json(object value) => JsonSerializer.Serialize(value, Options);

    public static int Run(Scenario scenario, string scenarioPath, string savePath, long reloadAt, string folder, string[] scripts)
    {
        if (Directory.Exists(folder) && Directory.EnumerateFileSystemEntries(folder).Any()) throw new InvalidDataException("FOLDER_NOT_EMPTY");
        Directory.CreateDirectory(folder);
        var comparison = new Comparison(scenario, File.ReadAllBytes(savePath), new FileCampaignStore(Path.Combine(folder, "saves")));
        var branches = scripts.Select((path, index) => (Name: $"{(char)('A' + index)}", Path: path)).ToList();
        var plans = branches.SelectMany(branch =>
        {
            using var file = File.OpenRead(branch.Path);
            return RunPlan.For(branch.Name, JsonReplaySource.Load(file), reloadAt);
        }).ToList();
        var played = plans.Select(plan => (Plan: plan, Result: comparison.Play(plan))).ToList();

        var differences = comparison.Differences(played);
        File.WriteAllText(Path.Combine(folder, "runs.json"), Json(new
        {
            FormatVersion = 1,
            Scenario = Input(scenarioPath),
            Save = Input(savePath),
            Scripts = branches.Select(branch => new { Branch = branch.Name, File = Path.GetFileName(branch.Path), Sha256 = Hash(branch.Path) }),
            Runs = played.Select(run => run.Result),
            Differences = differences
        }) + "\n");
        Console.WriteLine($"RUNS {played.Count}, stopped early {played.Count(run => run.Result.Error is not null)}, differences {differences.Count}");
        return differences.Count == 0 && played.TrueForAll(run => run.Result.Error is null) ? 0 : 1;
    }

    private static object Input(string path) => new { File = Path.GetFileName(path), Sha256 = Hash(path) };
    private static string Hash(string path) => Convert.ToHexStringLower(SHA256.HashData(File.ReadAllBytes(path)));
}
