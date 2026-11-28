namespace Annotator.NET.Services;

public static class ManualContent
{
    public static string Load()
    {
        var path = Path.Combine(AppContext.BaseDirectory, "Assets", "USER_MANUAL.md");
        return File.Exists(path) ? File.ReadAllText(path) : "User manual file was not found.";
    }
}
