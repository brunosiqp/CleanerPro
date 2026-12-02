using System.Text.RegularExpressions;

namespace CleanerPro.Core;

/// <summary>Uma conta de usuário local e suas pastas de dados.</summary>
public sealed record UserProfileInfo(string Name, string Root, bool IsCurrent, string? Sid = null)
{
    public string LocalAppData => IsCurrent
        ? Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData)
        : Path.Combine(Root, "AppData", "Local");

    public string RoamingAppData => IsCurrent
        ? Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData)
        : Path.Combine(Root, "AppData", "Roaming");

    public string Temp => IsCurrent
        ? Path.GetTempPath().TrimEnd('\\', '/')
        : Path.Combine(Root, "AppData", "Local", "Temp");
}

public static partial class PathUtil
{
    [ThreadStatic] private static UserProfileInfo? _activeProfile;

    /// <summary>
    /// Durante o escopo, %LOCALAPPDATA%, %APPDATA%, %USERPROFILE% e %TEMP% apontam para as pastas da conta informada.
    /// </summary>
    public static IDisposable UseProfile(UserProfileInfo profile)
    {
        var previous = _activeProfile;
        _activeProfile = profile;
        return new Scope(() => _activeProfile = previous);
    }

    private sealed class Scope(Action onDispose) : IDisposable
    {
        public void Dispose() => onDispose();
    }

    [GeneratedRegex(@"%(LOCALAPPDATA|APPDATA|USERPROFILE|TEMP|TMP|USERNAME)%", RegexOptions.IgnoreCase)]
    private static partial Regex UserVariables();

    public static string Expand(string path)
    {
        if (_activeProfile is { IsCurrent: false } p)
        {
            path = UserVariables().Replace(path, m => m.Groups[1].Value.ToUpperInvariant() switch
            {
                "LOCALAPPDATA" => p.LocalAppData,
                "APPDATA" => p.RoamingAppData,
                "USERPROFILE" => p.Root,
                "USERNAME" => p.Name,
                _ => p.Temp
            });
        }
        return Environment.ExpandEnvironmentVariables(path);
    }

    /// <summary>Conta atual (+ as demais contas locais, se <paramref name="allUsers"/>).</summary>
    public static IReadOnlyList<UserProfileInfo> Profiles(bool allUsers)
    {
        var current = CurrentProfile;
        return allUsers ? [current, .. OtherProfiles()] : [current];
    }

    public static UserProfileInfo CurrentProfile => new(
        Environment.UserName,
        Environment.GetFolderPath(Environment.SpecialFolder.UserProfile),
        IsCurrent: true);

    public static string Normalize(string path)
    {
        var full = Path.GetFullPath(Expand(path));
        var root = Path.GetPathRoot(full);
        return full.Length > (root?.Length ?? 0) ? full.TrimEnd('\\', '/') : full;
    }

    public static bool IsReparsePoint(FileSystemInfo info)
    {
        try { return info.Attributes.HasFlag(FileAttributes.ReparsePoint); }
        catch { return true; }
    }

    /// <summary>Resolve, normaliza e remove duplicados, mantendo apenas pastas existentes.</summary>
    public static IEnumerable<string> DistinctExistingDirectories(IEnumerable<string> paths)
    {
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var raw in paths)
        {
            if (string.IsNullOrWhiteSpace(raw)) continue;
            string normalized;
            try { normalized = Normalize(raw); }
            catch { continue; }
            if (!seen.Add(normalized)) continue;
            if (Directory.Exists(normalized)) yield return normalized;
        }
    }

    public static string UsersRoot =>
        Path.GetDirectoryName(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile))
        ?? Path.Combine(Path.GetPathRoot(Environment.SystemDirectory) ?? @"C:\", "Users");

    private static readonly HashSet<string> SpecialProfiles = new(StringComparer.OrdinalIgnoreCase)
    {
        "Public", "Default", "Default User", "All Users", "defaultuser0", "WDAGUtilityAccount"
    };

    /// <summary>
    /// Demais contas locais (exceto a atual). Usa a lista oficial do Windows (ProfileList no registro),
    /// que inclui perfis fora de C:\Users; se não for possível, varre a pasta de usuários.
    /// </summary>
    public static IReadOnlyList<UserProfileInfo> OtherProfiles()
    {
        var current = Normalize(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile));
        var result = new List<UserProfileInfo>();
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { current };

        void Add(string root, string? sid)
        {
            try
            {
                var dir = new DirectoryInfo(Environment.ExpandEnvironmentVariables(root));
                if (!dir.Exists || IsReparsePoint(dir) || !IsRealUserProfile(dir)) return;
                if (!seen.Add(Normalize(dir.FullName))) return;
                result.Add(new UserProfileInfo(dir.Name, dir.FullName, IsCurrent: false, sid));
            }
            catch { /* perfil inacessível */ }
        }

        var fromRegistry = false;
        if (OperatingSystem.IsWindows())
        {
            try
            {
                using var list = Microsoft.Win32.Registry.LocalMachine.OpenSubKey(
                    @"SOFTWARE\Microsoft\Windows NT\CurrentVersion\ProfileList");
                if (list is not null)
                {
                    fromRegistry = true;
                    foreach (var sid in list.GetSubKeyNames())
                    {
                        // Só contas reais (S-1-5-21-…); ".bak" são perfis corrompidos/substituídos.
                        if (!sid.StartsWith("S-1-5-21-", StringComparison.Ordinal) ||
                            sid.EndsWith(".bak", StringComparison.OrdinalIgnoreCase)) continue;
                        using var key = list.OpenSubKey(sid);
                        if (key?.GetValue("ProfileImagePath") is string path) Add(path, sid);
                    }
                }
            }
            catch { fromRegistry = false; }
        }

        // A lista do registro é a fonte oficial. A varredura de pastas só é usada se ela não estiver
        // disponível, porque C:\Users costuma ter sobras (perfis TEMP.*, pools do IIS, etc.).
        if (!fromRegistry)
        {
            try
            {
                foreach (var dir in new DirectoryInfo(UsersRoot).GetDirectories()) Add(dir.FullName, null);
            }
            catch { /* ignorado */ }
        }

        return result;
    }

    /// <summary>
    /// Descarta perfis que não são de pessoas: especiais do Windows, perfis temporários
    /// (TEMP, TEMP.DOMINIO.001…), contas de pools do IIS (.NET v4.5, Classic .NET AppPool)
    /// e pastas sem AppData.
    /// </summary>
    internal static bool IsRealUserProfile(DirectoryInfo dir)
    {
        var name = dir.Name;
        if (SpecialProfiles.Contains(name)) return false;
        if (name.Equals("TEMP", StringComparison.OrdinalIgnoreCase) ||
            name.StartsWith("TEMP.", StringComparison.OrdinalIgnoreCase)) return false;
        if (name.StartsWith('.') || name.Contains("AppPool", StringComparison.OrdinalIgnoreCase)) return false;
        if (name.StartsWith("defaultuser", StringComparison.OrdinalIgnoreCase)) return false;
        return Directory.Exists(Path.Combine(dir.FullName, "AppData"));
    }

    /// <summary>Raízes das demais contas (compatibilidade).</summary>
    public static IEnumerable<string> OtherUserProfiles() => OtherProfiles().Select(p => p.Root);
}
