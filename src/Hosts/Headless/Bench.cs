using System.Diagnostics;
using Maritime.Simulation;

namespace Maritime.Headless;

/// <summary>Escorts shuttle around a ring of stations. A synthetic load, recorded and never a pass or fail gate.</summary>
internal static class Bench
{
    private const int Stations = 50;

    public static void Run(int escorts, int days)
    {
        static string Station(int index) => $"Station {index % Stations:D2}";
        var scenario = new Scenario(Scenario.SupportedVersion,
            [.. Enumerable.Range(0, Stations).Select(Station)],
            [.. Enumerable.Range(0, Stations).Select(i => new Route(Station(i), Station(i + 1), 60 + i * 7))],
            [.. Enumerable.Range(0, escorts).Select(i => new Escort($"Escort {i:D6}", Station(i), 12 + i % 20))]);
        var campaign = Campaign.Start(scenario, 1);
        var place = Enumerable.Range(0, escorts).ToArray();
        var ids = scenario.Escorts.Select(escort => new EscortId(escort.Id)).ToArray();
        var watch = Stopwatch.StartNew();
        for (var hour = 0L; hour < days * 24L; hour++)
        {
            for (var i = (int)(hour % 6); i < escorts; i += 6)
            {
                var order = new DispatchEscort(ids[i], new(Station(place[i] + 1)));
                if (campaign.Preview(order) is not null) continue;
                campaign.Submit(new("bench", campaign.NextNumber("bench"), order));
                place[i]++;
            }
            campaign.AdvanceTo(campaign.Now.Plus(60));
        }
        watch.Stop();
        var events = 2 * (campaign.NextNumber("bench") - 1);
        var live = GC.GetTotalMemory(true) / 1048576.0;
        Console.WriteLine($"escorts={escorts} days={days} events={events} seconds={watch.Elapsed.TotalSeconds:F2} "
            + $"events/s={events / watch.Elapsed.TotalSeconds:F0} days/s={days / watch.Elapsed.TotalSeconds:F1} "
            + $"liveMiB={live:F1} allocatedMiB={GC.GetTotalAllocatedBytes() / 1048576.0:F0}");
        watch.Restart();
        var save = campaign.Save();
        var saving = watch.Elapsed;
        watch.Restart();
        Campaign.Load(scenario, save);
        Console.WriteLine($"saveMiB={save.Length / 1048576.0:F1} saveSeconds={saving.TotalSeconds:F2} loadSeconds={watch.Elapsed.TotalSeconds:F2}");
    }
}
