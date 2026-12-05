using System.Reflection;

namespace PS5NorModifier.Core.Nor;

/// <summary>
/// Skeleton NORs bundled inside the app, one per board. They are copied into the skeletons folder the first time
/// they're needed, so a user's own file with the same name always wins.
/// </summary>
public static class SkeletonLibrary
{
    private const string Prefix = "skeletons/";

    public static IReadOnlyList<string> Bundled { get; } =
        typeof(SkeletonLibrary).Assembly.GetManifestResourceNames()
            .Where(n => n.StartsWith(Prefix, StringComparison.Ordinal))
            .Select(n => n[Prefix.Length..])
            .ToList();

    public static bool IsBundled(string fileName) => Bundled.Contains(fileName, StringComparer.OrdinalIgnoreCase);

    /// <summary>Makes sure <paramref name="path"/> exists, extracting the bundled skeleton of that name if needed.</summary>
    /// <returns>True if the file exists afterwards.</returns>
    public static bool EnsureExtracted(string path)
    {
        if (File.Exists(path)) return true;
        var name = Bundled.FirstOrDefault(b => string.Equals(b, Path.GetFileName(path), StringComparison.OrdinalIgnoreCase));
        if (name is null) return false;
        using var stream = typeof(SkeletonLibrary).Assembly.GetManifestResourceStream(Prefix + name);
        if (stream is null) return false;
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        var tmp = path + ".tmp";
        using (var fs = File.Create(tmp)) stream.CopyTo(fs);
        File.Move(tmp, path, overwrite: true);
        return true;
    }
}
