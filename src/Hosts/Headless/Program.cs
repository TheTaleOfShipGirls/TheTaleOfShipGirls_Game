using Maritime;

if (args.Length != 1)
{
    Console.Error.WriteLine("Usage: Headless <scenario.json>");
    return 2;
}
try
{
    using var input = File.OpenRead(args[0]);
    Console.WriteLine(ScenarioCheck.Inspect(new JsonScenarioSource().Load(input)));
    return 0;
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
