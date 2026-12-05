namespace PS5NorModifier.Core.Config;

/// <summary>Where the app keeps its settings, error database, layouts and skeletons.</summary>
public static class AppPaths
{
    private static string? _root;

    /// <summary>
    /// The data folder. A folder named "data" next to the executable wins (portable mode), otherwise the
    /// per-user application data folder is used.
    /// </summary>
    public static string Root
    {
        get
        {
            if (_root is not null) return _root;
            var portable = Path.Combine(AppContext.BaseDirectory, "data");
            _root = Directory.Exists(portable)
                ? portable
                : Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData, Environment.SpecialFolderOption.Create), "PS5NorModifier");
            Directory.CreateDirectory(_root);
            return _root;
        }
        set { _root = value; Directory.CreateDirectory(value); }
    }

    public static string Settings => Path.Combine(Root, "settings.json");
    public static string ErrorDatabase => Path.Combine(Root, "errorDB.xml");
    public static string Layouts => Path.Combine(Root, "layouts.json");
    public static string SkeletonProfiles => Path.Combine(Root, "skeletons.json");

    public static string SkeletonsFolder
    {
        get
        {
            var dir = Path.Combine(Root, "skeletons");
            Directory.CreateDirectory(dir);
            return dir;
        }
    }
}
