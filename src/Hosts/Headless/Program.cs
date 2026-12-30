using Maritime;
using Maritime.Headless;
using Maritime.Simulation;
using Maritime.Simulation.World;

var allowFixture = args is ["--fixture", ..];
if (allowFixture) args = args[1..];
try
{
    switch (args)
    {
        case ["replay", var scenario, var script]:
            Play(scenario, script);
            return 0;
        case ["replay", var scenario, var script, "--via-save", var minute, var folder] when long.TryParse(minute, out var at) && at >= 0 && folder.Length > 0:
            Play(scenario, script, at, folder);
            return 0;
        case ["replay", var scenario, var script, "--via-save", var minute, var folder, "--reports", var observer] when long.TryParse(minute, out var at) && at >= 0 && folder.Length > 0:
            Play(scenario, script, at, folder, observer);
            return 0;
        case ["replay", var scenario, var script, "--reports", var observer]:
            Play(scenario, script, observer: observer);
            return 0;
        case ["replay", var scenario, var script, "--state"]:
            Play(scenario, script, showState: true);
            return 0;
        case ["compare", var scenario, var save, var reload, var folder, .. { Length: > 0 and <= 26 } scripts]
            when long.TryParse(reload, out var reloadAt) && folder.Length > 0:
            return Compare.Run(LoadScenario(scenario), scenario, save, reloadAt, folder, scripts);
        case ["resume", var scenario, var folder, var until] when long.TryParse(until, out var end) && folder.Length > 0:
            Resume(scenario, folder, end);
            return 0;
        case ["resume", var scenario, var folder, var until, var script, .. var rest] when long.TryParse(until, out var end) && folder.Length > 0 && rest is [] or ["--state"]:
            Resume(scenario, folder, end, script, rest.Length > 0);
            return 0;
        case ["bench", var escorts, var days] when int.TryParse(escorts, out var count) && int.TryParse(days, out var length)
            && count > 0 && length > 0:
            Bench.Run(count, length);
            return 0;
        case ["world", var path]:
            using (var file = File.OpenRead(path)) Console.WriteLine(WorldCheck.Inspect(JsonWorldSource.Load(file)));
            return 0;
        case ["figures", var kind, var root] when Figures.Print(kind, root):
            return 0;
        case [var path] when path is not ("replay" or "resume" or "bench" or "compare" or "world" or "figures"):
            Console.WriteLine(ScenarioCheck.Inspect(LoadScenario(path)));
            return 0;
        default:
            Console.Error.WriteLine("""
                Usage: Headless <scenario.json>
                       Headless replay <scenario.json> <script.json>
                       Headless replay <scenario.json> <script.json> --via-save <minute> <folder> [--reports <post, office or person>]
                       Headless replay <scenario.json> <script.json> --reports <post, office or person>
                       Headless replay <scenario.json> <script.json> --state
                       Headless compare <scenario.json> <save.json> <reload minute> <new folder> <script.json>...
                       Headless resume <scenario.json> <folder> <until minute> [<script.json> [--state]]
                       Headless bench <escorts> <days>
                       Headless world <world.json>
                       Headless figures <runs | save | idle | records | length | world | leader> <checkout>
                       Headless figures leader <scenario.json>
                Put --fixture first to allow scripted test data in the scenario.
                """);
            return 2;
    }
}
catch (InvalidDataException error)
{
    Console.Error.WriteLine(error.Message);
    return 1;
}
catch (Exception error) when (error is IOException or UnauthorizedAccessException)
{
    Console.Error.WriteLine("INPUT_UNAVAILABLE");
    return 2;
}

void Play(string scenarioPath, string scriptPath, long? saveAt = null, string folder = "", string? observer = null, bool showState = false)
{
    using var scriptFile = File.OpenRead(scriptPath);
    var script = JsonReplaySource.Load(scriptFile);
    var scenario = LoadScenario(scenarioPath);
    var replay = new Replay(Campaign.Start(scenario, script.Seed), script);
    var archive = new FileHistoryArchive(Path.Combine(folder, "history"));
    if (saveAt is { } minute)
    {
        replay.Campaign.KeepsHistory = true;
        replay.StepTo(minute);
        replay.Reload(scenario, new FileCampaignStore(folder), "replay", archive);
    }
    replay.StepTo(script.UntilMinute);
    if (showState) Console.WriteLine(Compare.Json(Observed.Of(replay.Campaign, scenario)));
    else if (observer is null) Print(replay.Campaign);
    else if (saveAt is not null) PrintAll(replay.Campaign, archive, observer);
    else
    {
        // A reader must not take what is left for all there was.
        if (Describe.History(replay.Campaign.View()) is { } kept) Console.WriteLine($"{kept} {replay.Campaign.ReportCount(observer)} reports in all.");
        foreach (var report in replay.Campaign.Reports(observer)) Console.WriteLine(Describe.Report(report));
    }
}

void Resume(string scenarioPath, string folder, long until, string? scriptPath = null, bool showState = false)
{
    var scenario = LoadScenario(scenarioPath);
    var campaign = Campaign.Load(scenario, new FileCampaignStore(folder).Read("replay"));
    var script = new ReplayScript(0, [], until);
    if (scriptPath is not null)
    {
        using var file = File.OpenRead(scriptPath);
        script = JsonReplaySource.Load(file);
    }
    if (until < campaign.Now.Minutes || until > script.UntilMinute) throw new InvalidDataException("REPLAY_TIME");
    var replay = Replay.Resume(campaign, script);
    replay.StepTo(until);
    if (showState) Console.WriteLine(Compare.Json(Observed.Of(replay.Campaign, scenario)));
    else Print(replay.Campaign);
}

Scenario LoadScenario(string path)
{
    using var file = File.OpenRead(path);
    return new JsonScenarioSource(allowFixture).Load(file);
}

// The reports of days that were cut as well, as if they were still kept.
static void PrintAll(Campaign campaign, IHistoryArchive archive, string observer)
{
    var reports = campaign.Reports(observer).ToList();
    for (ReportPlace? place = null; ;)
    {
        var page = campaign.Earlier(archive, observer, place);
        reports.AddRange(page.Reports);
        if (page.LostBefore is { } day) Console.WriteLine($"What happened before Day {day} cannot be shown. A part of the archive is missing or damaged.");
        if ((place = page.Next) is null) break;
    }
    foreach (var report in reports.OrderBy(x => x.Number)) Console.WriteLine(Describe.Report(report));
}

static void Print(Campaign campaign)
{
    if (Describe.History(campaign.View()) is { } kept) Console.WriteLine(kept);
    foreach (var entry in campaign.View().Log) Console.WriteLine(Describe.Entry(entry));
    Console.WriteLine($"CHECKSUM {campaign.Checksum()} at minute {campaign.Now.Minutes}");
}
