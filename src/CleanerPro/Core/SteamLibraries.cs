using System.Text.RegularExpressions;

namespace CleanerPro.Core;

/// <summary>
/// Encontra as bibliotecas de jogos da Steam em todos os discos. Só devolve pastas onde existe
/// <c>steamapps</c>; o que é limpo dentro delas (shaders compilados e temporários) é regenerado pela Steam.
/// </summary>
public static partial class SteamLibraries
{
    /// <summary>Subpastas de cada biblioteca que podem ser apagadas. Jogos, saves e downloads em andamento ficam de fora.</summary>
    public static readonly string[] CleanableSubfolders = [@"steamapps\shadercache", @"steamapps\temp"];

    [GeneratedRegex("\"path\"\\s+\"([^\"]+)\"", RegexOptions.IgnoreCase)]
    private static partial Regex PathEntry();

    /// <summary>Lê os caminhos de <c>libraryfolders.vdf</c> (no arquivo as barras invertidas vêm duplicadas).</summary>
    public static IReadOnlyList<string> ParseLibraryPaths(string vdf) =>
        PathEntry().Matches(vdf).Select(m => m.Groups[1].Value.Replace(@"\\", @"\")).ToList();

    private static readonly string[] ConventionalNames =
        [@"SteamLibrary", @"Steam", @"Games\Steam", @"Games\SteamLibrary", @"Program Files (x86)\Steam", @"Program Files\Steam"];

    private static readonly object CacheLock = new();
    private static DateTime _cachedAt = DateTime.MinValue;
    private static IReadOnlyList<string> _cached = [];

    /// <summary>Bibliotecas existentes (cache de 30 s: a detecção é chamada várias vezes por conta).</summary>
    public static IReadOnlyList<string> Discover()
    {
        lock (CacheLock)
        {
            if (DateTime.UtcNow - _cachedAt < TimeSpan.FromSeconds(30)) return _cached;
            _cached = DiscoverCore(VolumeCatalog.Detect().Select(v => v.Root));
            _cachedAt = DateTime.UtcNow;
            return _cached;
        }
    }

    internal static IReadOnlyList<string> DiscoverCore(IEnumerable<string> volumeRoots)
    {
        var candidates = new List<string>();
        foreach (var root in volumeRoots)
            foreach (var name in ConventionalNames)
                candidates.Add(Path.Combine(root, name));

        foreach (var installDir in SteamInstallDirs()) candidates.Add(installDir);

        var libraries = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var pending = new Queue<string>(candidates);
        var visited = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        while (pending.Count > 0)
        {
            var dir = pending.Dequeue().TrimEnd('\\', '/');
            if (dir.Length == 0 || !visited.Add(dir)) continue;

            var steamapps = Path.Combine(dir, "steamapps");
            if (!Directory.Exists(steamapps)) continue;
            libraries.Add(dir);

            // libraryfolders.vdf lista as demais bibliotecas, inclusive as de outros discos.
            var vdf = Path.Combine(steamapps, "libraryfolders.vdf");
            try
            {
                if (File.Exists(vdf))
                    foreach (var p in ParseLibraryPaths(File.ReadAllText(vdf))) pending.Enqueue(p);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { /* ignora */ }
        }
        return [.. libraries.OrderBy(p => p, StringComparer.OrdinalIgnoreCase)];
    }

    private static IEnumerable<string> SteamInstallDirs()
    {
        if (!OperatingSystem.IsWindows()) yield break;
        var found = new List<string>();
        try
        {
            using var key = Microsoft.Win32.Registry.LocalMachine.OpenSubKey(@"SOFTWARE\WOW6432Node\Valve\Steam");
            if (key?.GetValue("InstallPath") is string p) found.Add(p);
        }
        catch { /* sem acesso ao registro */ }
        try
        {
            using var key = Microsoft.Win32.Registry.CurrentUser.OpenSubKey(@"Software\Valve\Steam");
            if (key?.GetValue("SteamPath") is string p) found.Add(p.Replace('/', '\\'));
        }
        catch { /* sem acesso ao registro */ }
        foreach (var f in found) yield return f;
    }

    /// <summary>Pastas limpáveis das bibliotecas que ficam no volume informado.</summary>
    public static IEnumerable<string> FoldersFor(DiskVolume volume)
    {
        foreach (var lib in Discover())
        {
            if (!string.Equals(VolumeCatalog.RootOf(lib), volume.Root, StringComparison.OrdinalIgnoreCase)) continue;
            foreach (var sub in CleanableSubfolders) yield return Path.Combine(lib, sub);
        }
    }
}
