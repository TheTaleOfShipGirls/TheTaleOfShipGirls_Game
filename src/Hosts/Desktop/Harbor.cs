using Godot;
using Maritime;

public partial class Harbor : Label
{
    public override void _Ready()
    {
        using var input = typeof(Harbor).Assembly.GetManifestResourceStream("harbor.json")
            ?? throw new InvalidDataException("MISSING_SAMPLE");
        var world = new JsonScenarioSource().Load(input);
        var summary = ScenarioCheck.Inspect(world);
        var route = world.Routes[0];
        Text = $"Harbor Check\n{route.From} → {route.To}  ·  {route.DistanceNm} NM\n{summary}";
        GD.Print("SCENARIO_OK ", summary);
    }
}
