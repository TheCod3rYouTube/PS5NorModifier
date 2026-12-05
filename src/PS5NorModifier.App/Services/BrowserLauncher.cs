using System.Diagnostics;

namespace PS5NorModifier.App.Services;

/// <summary>A Chromium-based browser found on this computer.</summary>
public sealed record InstalledBrowser(string Name, string Path, bool IsMacApp = false);

/// <summary>
/// Finds browsers that support WebHID (Chrome, Edge, Brave) and opens a URL in one of them. Firefox and Safari don't
/// support WebHID, so the default browser may not be able to talk to a controller.
/// </summary>
public static class BrowserLauncher
{
    public static IReadOnlyList<InstalledBrowser> FindWebHidBrowsers()
    {
        var found = new List<InstalledBrowser>();
        try
        {
            if (OperatingSystem.IsWindows()) FindWindows(found);
            else if (OperatingSystem.IsMacOS()) FindMac(found);
            else FindLinux(found);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { /* show what was found */ }
        return found;
    }

    private static void FindWindows(List<InstalledBrowser> found)
    {
        var roots = new[]
        {
            Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles),
            Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86),
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
        }.Where(r => r.Length > 0).Distinct().ToArray();
        (string Name, string Relative)[] candidates =
        [
            ("Google Chrome", @"Google\Chrome\Application\chrome.exe"),
            ("Microsoft Edge", @"Microsoft\Edge\Application\msedge.exe"),
            ("Brave", @"BraveSoftware\Brave-Browser\Application\brave.exe"),
        ];
        foreach (var (name, rel) in candidates)
            if (roots.Select(r => System.IO.Path.Combine(r, rel)).FirstOrDefault(File.Exists) is { } path)
                found.Add(new(name, path));
    }

    private static void FindMac(List<InstalledBrowser> found)
    {
        var home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        foreach (var (name, app) in new[] { ("Google Chrome", "Google Chrome.app"), ("Microsoft Edge", "Microsoft Edge.app"), ("Brave", "Brave Browser.app") })
            if (new[] { "/Applications", System.IO.Path.Combine(home, "Applications") }.Select(d => System.IO.Path.Combine(d, app)).FirstOrDefault(Directory.Exists) is { } path)
                found.Add(new(name, path, IsMacApp: true));
    }

    private static void FindLinux(List<InstalledBrowser> found)
    {
        // Snap and Flatpak browsers are sandboxed and block WebHID, so only native installs are offered.
        var dirs = (Environment.GetEnvironmentVariable("PATH") ?? "/usr/bin").Split(':', StringSplitOptions.RemoveEmptyEntries)
            .Where(d => !d.StartsWith("/snap", StringComparison.Ordinal) && !d.Contains("flatpak", StringComparison.Ordinal)).ToArray();
        (string Name, string[] Commands)[] candidates =
        [
            ("Google Chrome", ["google-chrome-stable", "google-chrome"]),
            ("Chromium", ["chromium", "chromium-browser"]),
            ("Microsoft Edge", ["microsoft-edge-stable", "microsoft-edge"]),
            ("Brave", ["brave-browser", "brave"]),
        ];
        foreach (var (name, commands) in candidates)
        {
            var path = commands.SelectMany(c => dirs.Select(d => System.IO.Path.Combine(d, c))).FirstOrDefault(File.Exists);
            if (path is null) continue;
            // /usr/bin/chromium-browser on Ubuntu is often a wrapper that installs the snap.
            var real = new FileInfo(path).ResolveLinkTarget(true)?.FullName ?? path;
            if (!real.StartsWith("/snap", StringComparison.Ordinal)) found.Add(new(name, path));
        }
    }

    public static void Open(InstalledBrowser browser, string url)
    {
        var psi = browser.IsMacApp
            ? new ProcessStartInfo("open") { ArgumentList = { "-a", browser.Path, url } }
            : new ProcessStartInfo(browser.Path) { ArgumentList = { url } };
        psi.UseShellExecute = false;
        Process.Start(psi);
    }
}
