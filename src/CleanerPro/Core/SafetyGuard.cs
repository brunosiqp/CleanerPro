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

    public static bool IsAllowedRoot(string path)
    {
        string normalized;
        try { normalized = PathUtil.Normalize(path); }
        catch { return false; }

        var root = Path.GetPathRoot(normalized);
        if (root is null || string.Equals(root.TrimEnd('\\'), normalized.TrimEnd('\\'), StringComparison.OrdinalIgnoreCase))
            return false;

        foreach (var p in Protected.Value)
        {
            if (string.Equals(p, normalized, StringComparison.OrdinalIgnoreCase)) return false;
            // Bloqueia também qualquer pasta "acima" de uma pasta protegida.
            if (p.StartsWith(normalized + "\\", StringComparison.OrdinalIgnoreCase)) return false;
        }
        return true;
    }
}
