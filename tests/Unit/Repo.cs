namespace Maritime.Tests;

internal static class Repo
{
    public static string Root { get; } = Find();

    public static string PathTo(string relative) => Path.Combine(Root, relative);

    private static string Find()
    {
        for (var folder = new DirectoryInfo(AppContext.BaseDirectory); folder is not null; folder = folder.Parent)
        {
            if (File.Exists(Path.Combine(folder.FullName, "Maritime.slnx"))) return folder.FullName;
        }
        throw new InvalidOperationException("Run the tests from inside a checkout.");
    }
}
