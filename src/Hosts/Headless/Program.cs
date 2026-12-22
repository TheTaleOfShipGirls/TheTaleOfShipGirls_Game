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
        case ["bench", var escorts, var days] when int.TryParse(escorts, out var count) && int.TryParse(days, out var length)
            && count > 0 && length > 0:
            Bench.Run(count, length);
            return 0;
        case [var path] when path is not ("replay" or "bench"):
            using (var input = File.OpenRead(path))
                Console.WriteLine(ScenarioCheck.Inspect(new JsonScenarioSource().Load(input)));
            return 0;
        default:
            Console.Error.WriteLine("""
                Usage: Headless <scenario.json>
                       Headless replay <scenario.json> <script.json>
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

static void Play(string scenarioPath, string scriptPath)
{
    using var scenarioFile = File.OpenRead(scenarioPath);
    using var scriptFile = File.OpenRead(scriptPath);
    var script = JsonReplaySource.Load(scriptFile);
    var replay = new Replay(Campaign.Start(new JsonScenarioSource().Load(scenarioFile), script.Seed), script);
    replay.StepTo(script.UntilMinute);
    foreach (var entry in replay.Campaign.View().Log) Console.WriteLine(Describe.Entry(entry));
    Console.WriteLine($"CHECKSUM {replay.Campaign.Checksum()} at minute {replay.Campaign.Now.Minutes}");
}
