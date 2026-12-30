namespace Maritime.Desktop;

/// <summary>A scenario that lies beside the saves opens without any option.</summary>
internal sealed partial class ConvoyCheck
{
    private async Task OwnFile(string folder)
    {
        byKeyboard = false;
        var own = Path.Combine(folder, "own.json");
        var named = Path.Combine(folder, "scenario.json");
        void Load(string? path, string? government = null)
        {
            scene.LoadScenario(path, government, own);
            scene.GoToStart();
        }

        Load(null);
        Expect(!Has("scenario-open"), "a player who keeps no scenario reads nothing of one");
        Load(null, "gov-3");
        Expect(IsOff("scenario-open") && Says("but no scenario"), "a government alone is still refused");

        File.Copy(named, own);
        Load(null, "gov-3");
        Expect(!IsOff("scenario-open") && Says(own), "the player's own scenario can be opened, and the page says where it is");
        await Look("scenario-own");
        await Use("scenario-open");
        Expect(TextOf("you") == "Third Nation of the Long Coast", "with the government that was named");
        await Use("menu");

        // One that was named comes first, also if it cannot be used.
        Load(named);
        Expect(!IsOff("scenario-open") && !Says(own), "a named scenario takes the place of the player's own");
        Load(Path.Combine(folder, "none.json"));
        Expect(IsOff("scenario-open") && Says("The file could not be read.") && !Says(own), "a named scenario that is missing is not replaced");

        File.WriteAllText(own, "{");
        Load(null);
        Expect(IsOff("scenario-open") && Says("The scenario cannot be used.") && Says(own), "a damaged one is refused, and the page says which file");
        Expect(!IsOff("calm") && !IsOff("world-open"), "and the rest of the first page still works");
        await Look("scenario-own-refused");
        File.Delete(own);
        Directory.CreateDirectory(own);
        Load(null);
        Expect(IsOff("scenario-open") && Says(own), "so is a folder of that name");
        Directory.Delete(own);
    }
}
