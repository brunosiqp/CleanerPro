namespace CleanerPro.Core;

/// <summary>
/// Pastas de cache do Bonnie Browser. A pasta de dados dele (<c>%APPDATA%\Bonnie</c>) guarda também cofre,
/// bancos de dados, sessão salva, cookies e extensões; por isso só entram pastas com nome de cache conhecido,
/// e só nos lugares em que o navegador as cria. Todo o resto fica intocado.
/// </summary>
public static class BonnieBrowser
{
    /// <summary>Pasta de dados por conta.</summary>
    public const string DataRoot = @"%APPDATA%\Bonnie";

    /// <summary>Nome do processo (Bonnie.exe).</summary>
    public const string ProcessName = "Bonnie";

    /// <summary>Caches de páginas, código e shaders: valem na raiz e em cada sessão.</summary>
    internal static readonly string[] CacheNames =
    [
        "Cache", "Code Cache", "GPUCache", "DawnGraphiteCache", "DawnWebGPUCache",
        "GrShaderCache", "GraphiteDawnCache", "ShaderCache"
    ];

    /// <summary>Caches de service workers: só dentro de uma sessão (partição ou perfil), não na raiz.</summary>
    internal static readonly string[] SessionOnlyCacheNames = [@"Service Worker\CacheStorage", @"Service Worker\ScriptCache"];

    /// <summary>
    /// Pastas de cache existentes sob <paramref name="dataRoot"/>:
    /// a raiz; <c>Partitions\*</c>; <c>Profiles\*</c> e <c>Profiles\*\Partitions\*</c> (estrutura da versão 1.0);
    /// e <c>UserProfiles\*\Session</c> (estrutura da versão 1.1). Links e junções nunca são seguidos.
    /// </summary>
    public static IEnumerable<string> CacheFolders(string dataRoot)
    {
        if (!IsRealDirectory(dataRoot)) return [];

        var result = new List<string>();
        AddExisting(result, dataRoot, CacheNames);

        var sessions = new List<string>();
        sessions.AddRange(Children(Path.Combine(dataRoot, "Partitions")));
        foreach (var profile in Children(Path.Combine(dataRoot, "Profiles")))
        {
            sessions.Add(profile);
            sessions.AddRange(Children(Path.Combine(profile, "Partitions")));
        }
        foreach (var user in Children(Path.Combine(dataRoot, "UserProfiles")))
            sessions.Add(Path.Combine(user, "Session"));

        foreach (var session in sessions.Where(IsRealDirectory))
        {
            AddExisting(result, session, CacheNames);
            AddExisting(result, session, SessionOnlyCacheNames);
        }
        return result;
    }

    private static void AddExisting(List<string> result, string parent, string[] relativeNames)
    {
        foreach (var name in relativeNames)
        {
            var current = parent;
            var ok = true;
            foreach (var part in name.Split('\\'))
            {
                current = Path.Combine(current, part);
                if (!IsRealDirectory(current)) { ok = false; break; }
            }
            if (ok) result.Add(current);
        }
    }

    /// <summary>Subpastas reais (sem links) de uma pasta; vazio se ela não existir ou não puder ser lida.</summary>
    private static IEnumerable<string> Children(string parent)
    {
        if (!IsRealDirectory(parent)) return [];
        try
        {
            return new DirectoryInfo(parent).GetDirectories()
                .Where(d => !PathUtil.IsReparsePoint(d))
                .Select(d => d.FullName)
                .ToList();
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return [];
        }
    }

    private static bool IsRealDirectory(string path)
    {
        try
        {
            var info = new DirectoryInfo(path);
            return info.Exists && !PathUtil.IsReparsePoint(info);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException)
        {
            return false;
        }
    }
}
