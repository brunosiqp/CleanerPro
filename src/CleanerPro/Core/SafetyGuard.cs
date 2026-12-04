namespace CleanerPro.Core;

/// <summary>
/// Última linha de defesa: impede que qualquer alvo aponte para a raiz de um disco,
/// pasta do sistema, pasta pessoal ou um diretório que contenha alguma delas.
/// </summary>
public static class SafetyGuard
{
    private static readonly Lazy<string[]> Protected = new(BuildProtectedList);

    private static string[] BuildProtectedList()
    {
        var set = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        void Add(string? path)
        {
            if (string.IsNullOrWhiteSpace(path)) return;
            try { set.Add(PathUtil.Normalize(path)); } catch { /* ignorado */ }
        }

        Environment.SpecialFolder[] folders =
        [
            Environment.SpecialFolder.Windows, Environment.SpecialFolder.System, Environment.SpecialFolder.SystemX86,
            Environment.SpecialFolder.ProgramFiles, Environment.SpecialFolder.ProgramFilesX86,
            Environment.SpecialFolder.CommonProgramFiles, Environment.SpecialFolder.CommonProgramFilesX86,
            Environment.SpecialFolder.UserProfile, Environment.SpecialFolder.LocalApplicationData,
            Environment.SpecialFolder.ApplicationData, Environment.SpecialFolder.CommonApplicationData,
            Environment.SpecialFolder.MyDocuments, Environment.SpecialFolder.Desktop,
            Environment.SpecialFolder.DesktopDirectory, Environment.SpecialFolder.MyPictures,
            Environment.SpecialFolder.MyMusic, Environment.SpecialFolder.MyVideos,
            Environment.SpecialFolder.Favorites, Environment.SpecialFolder.StartMenu,
            Environment.SpecialFolder.Fonts, Environment.SpecialFolder.CommonDocuments,
            Environment.SpecialFolder.CommonDesktopDirectory
        ];
        foreach (var f in folders) Add(Environment.GetFolderPath(f));

        var profile = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        Add(Path.Combine(profile, "Downloads"));
        Add(Path.Combine(profile, "OneDrive"));
        Add(Path.Combine(profile, "AppData"));
        Add(Path.Combine(profile, "AppData", "LocalLow"));
        Add(PathUtil.UsersRoot);
        foreach (var other in PathUtil.OtherProfiles())
        {
            Add(other.Root);
            Add(Path.Combine(other.Root, "AppData"));
            Add(other.LocalAppData);
            Add(other.RoamingAppData);
            Add(Path.Combine(other.Root, "AppData", "LocalLow"));
            foreach (var personal in new[] { "Desktop", "Documents", "Downloads", "Pictures", "Music", "Videos", "OneDrive" })
                Add(Path.Combine(other.Root, personal));
        }

        return [.. set];
    }

    private static readonly HashSet<string> ProtectedTopLevel = new(StringComparer.OrdinalIgnoreCase)
    {
        "Windows", "Program Files", "Program Files (x86)", "ProgramData", "Users", "Documents and Settings",
        "System Volume Information", "$Recycle.Bin", "Recovery", "Boot", "EFI", "PerfLogs", "Windows.old"
    };

    private static readonly HashSet<string> ProtectedUnderWindows = new(StringComparer.OrdinalIgnoreCase)
    {
        "System32", "SysWOW64", "WinSxS", "servicing", "Fonts", "Boot"
    };

    /// <summary>
    /// Verdadeiro para X:\Windows, X:\Program Files, X:\Users etc. (e X:\Windows\System32…) em qualquer unidade.
    /// Subpastas como X:\Users\ana\AppData\Local\Temp continuam permitidas: quem decide é a lista de alvos.
    /// </summary>
    internal static bool IsProtectedOnAnyVolume(string root, string normalized)
    {
        if (normalized.Length <= root.Length) return false;
        var parts = normalized[root.Length..].Split(['\\', '/'], StringSplitOptions.RemoveEmptyEntries);
        if (parts.Length == 1) return ProtectedTopLevel.Contains(parts[0]);
        if (parts.Length == 2 && parts[0].Equals("Windows", StringComparison.OrdinalIgnoreCase))
            return ProtectedUnderWindows.Contains(parts[1]);
        return false;
    }

    public static bool IsAllowedRoot(string path)
    {
        string normalized;
        try { normalized = PathUtil.Normalize(path); }
        catch { return false; }

        var root = Path.GetPathRoot(normalized);
        if (root is null || string.Equals(root.TrimEnd('\\'), normalized.TrimEnd('\\'), StringComparison.OrdinalIgnoreCase))
            return false;

        // Discos que não são o do sistema (ou outra instalação do Windows em outro disco) não aparecem
        // na lista fixa acima; por isso as pastas de nível superior mais sensíveis são barradas em qualquer unidade.
        if (IsProtectedOnAnyVolume(root, normalized)) return false;

        foreach (var p in Protected.Value)
        {
            if (string.Equals(p, normalized, StringComparison.OrdinalIgnoreCase)) return false;
            // Bloqueia também qualquer pasta "acima" de uma pasta protegida.
            if (p.StartsWith(normalized + "\\", StringComparison.OrdinalIgnoreCase)) return false;
        }
        return true;
    }
}
