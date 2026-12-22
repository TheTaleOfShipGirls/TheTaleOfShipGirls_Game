using Maritime;
using Maritime.Headless;
using Maritime.Simulation;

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
        case ["resume", var scenario, var folder, var until] when long.TryParse(until, out var end) && folder.Length > 0:
            Resume(scenario, folder, end);
            return 0;
        case ["bench", var escorts, var days] when int.TryParse(escorts, out var count) && int.TryParse(days, out var length)
            && count > 0 && length > 0:
            Bench.Run(count, length);
            return 0;
        case [var path] when path is not ("replay" or "resume" or "bench"):
            Console.WriteLine(ScenarioCheck.Inspect(LoadScenario(path)));
            return 0;
        case ["--fixture", var path]:
            Console.WriteLine(ScenarioCheck.Inspect(LoadScenario(path, allowFixture: true)));
            return 0;
        default:
            Console.Error.WriteLine("""
                Usage: Headless <scenario.json>
                       Headless --fixture <scenario.json>
                       Headless replay <scenario.json> <script.json>
                       Headless replay <scenario.json> <script.json> --via-save <minute> <folder>
                       Headless resume <scenario.json> <folder> <until minute>
                       Headless bench <escorts> <days>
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

static void Play(string scenarioPath, string scriptPath, long? saveAt = null, string folder = "")
{
    using var scriptFile = File.OpenRead(scriptPath);
    var script = JsonReplaySource.Load(scriptFile);
    var scenario = LoadScenario(scenarioPath);
    var replay = new Replay(Campaign.Start(scenario, script.Seed), script);
    if (saveAt is { } minute)
    {
        replay.StepTo(minute);
        var store = new FileCampaignStore(folder);
        store.Write("replay", replay.Campaign.Save());
        replay.ContinueWith(Campaign.Load(scenario, store.Read("replay")));
    }
    replay.StepTo(script.UntilMinute);
    Print(replay.Campaign);
}

static void Resume(string scenarioPath, string folder, long until)
{
    var campaign = Campaign.Load(LoadScenario(scenarioPath), new FileCampaignStore(folder).Read("replay"));
    if (until < campaign.Now.Minutes || until > SimTime.Limit.Minutes) throw new InvalidDataException("REPLAY_TIME");
    campaign.AdvanceTo(new(until));
    Print(campaign);
}

static Scenario LoadScenario(string path, bool allowFixture = false)
{
    using var file = File.OpenRead(path);
    return new JsonScenarioSource(allowFixture).Load(file);
}

static void Print(Campaign campaign)
{
    foreach (var entry in campaign.View().Log) Console.WriteLine(Describe.Entry(entry));
    Console.WriteLine($"CHECKSUM {campaign.Checksum()} at minute {campaign.Now.Minutes}");
}
