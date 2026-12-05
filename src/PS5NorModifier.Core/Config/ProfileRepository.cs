using System.Text.Json;
using PS5NorModifier.Core.Nor;

namespace PS5NorModifier.Core.Config;

/// <summary>
/// Loads NOR layouts and skeleton profiles: the built-in ones plus any in layouts.json / skeletons.json,
/// where an entry with the same id replaces the built-in one.
/// </summary>
public sealed class ProfileRepository
{
    public IReadOnlyList<NorLayout> Layouts { get; }
    public IReadOnlyList<SkeletonProfile> Skeletons { get; }
    public IReadOnlyList<string> LoadErrors { get; }

    public ProfileRepository(string? layoutsPath = null, string? skeletonsPath = null)
    {
        var errors = new List<string>();
        Layouts = Merge(BuiltInLayouts(), LoadList<NorLayout>(layoutsPath ?? AppPaths.Layouts, errors), l => l.Id);
        Skeletons = Merge(SkeletonProfile.BuiltIn, LoadList<SkeletonProfile>(skeletonsPath ?? AppPaths.SkeletonProfiles, errors), s => s.Id);
        LoadErrors = errors;
    }

    public NorLayout Layout(string id) => Layouts.FirstOrDefault(l => l.Id == id) ?? NorLayout.Standard;

    /// <summary>Finds the skeleton .bin for a profile: an absolute path as given, otherwise inside the skeletons folder.</summary>
    public static string ResolveSkeletonPath(SkeletonProfile p)
    {
        if (Path.IsPathRooted(p.SkeletonFile)) return p.SkeletonFile;
        var path = Path.Combine(AppPaths.SkeletonsFolder, p.SkeletonFile);
        try { SkeletonLibrary.EnsureExtracted(path); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { /* reported as missing */ }
        return path;
    }

    public static IReadOnlyList<NorLayout> BuiltInLayouts() => [NorLayout.Standard];

    /// <summary>
    /// Writes layouts.example.json / skeletons.example.json showing the built-in profiles. They are refreshed on every
    /// start and never loaded: copy one to layouts.json / skeletons.json and keep only the entries you change.
    /// </summary>
    public static void WriteExamples()
    {
        try
        {
            File.WriteAllText(Path.ChangeExtension(AppPaths.Layouts, ".example.json"), JsonSerializer.Serialize(BuiltInLayouts(), NorLayout.JsonOptions));
            File.WriteAllText(Path.ChangeExtension(AppPaths.SkeletonProfiles, ".example.json"), JsonSerializer.Serialize(SkeletonProfile.BuiltIn, NorLayout.JsonOptions));
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { /* examples are only a convenience */ }
    }

    private static List<T> LoadList<T>(string path, List<string> errors)
    {
        if (!File.Exists(path)) return [];
        try
        {
            return JsonSerializer.Deserialize<List<T>>(File.ReadAllText(path), NorLayout.JsonOptions) ?? [];
        }
        catch (Exception ex) when (ex is JsonException or NotSupportedException)
        {
            errors.Add($"{Path.GetFileName(path)}: {ex.Message}");
            return [];
        }
    }

    private static IReadOnlyList<T> Merge<T>(IEnumerable<T> builtIn, IEnumerable<T> custom, Func<T, string> id)
    {
        var result = builtIn.ToList();
        foreach (var c in custom)
        {
            var i = result.FindIndex(x => id(x) == id(c));
            if (i >= 0) result[i] = c; else result.Add(c);
        }
        return result;
    }
}
