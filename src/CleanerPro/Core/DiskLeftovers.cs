namespace CleanerPro.Core;

/// <summary>
/// Pastas bem identificadas que podem existir em qualquer disco. Cada função recebe um volume e devolve só
/// pastas reais (nunca links/junções, para não limpar o destino de um atalho colocado com um desses nomes).
/// </summary>
public static class DiskLeftovers
{
    /// <summary>X:\Temp e X:\tmp.</summary>
    public static IEnumerable<string> RootTemp(DiskVolume v) => Real(v.Root, "Temp", "tmp");

    /// <summary>
    /// Sobras de instalação e atualização do Windows e fragmentos do CHKDSK. De <c>Windows.old</c> saem apenas
    /// os arquivos do sistema antigo: <c>Windows.old\Users</c> (documentos de quem usava o PC) nunca é incluído.
    /// </summary>
    public static IEnumerable<string> WindowsLeftovers(DiskVolume v)
    {
        var fixedNames = Real(v.Root,
            @"Windows.old\Windows", @"Windows.old\Program Files", @"Windows.old\Program Files (x86)",
            @"Windows.old\ProgramData", "$WINDOWS.~BT", "$WINDOWS.~WS", "$GetCurrent");

        string[] found;
        try { found = Directory.GetDirectories(v.Root, "found.*"); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { found = []; }

        // Só o formato do CHKDSK: found.000, found.001…
        var chkdsk = found.Select(Path.GetFileName)
            .Where(n => n is { Length: 9 } && n[6..].All(char.IsAsciiDigit));
        return fixedNames.Concat(Real(v.Root, chkdsk.ToArray()!));
    }

    /// <summary>
    /// Outra instalação do Windows em um disco que não é o do sistema (disco antigo, dual boot):
    /// temporários, downloads do Windows Update e despejos, dela e das contas dela.
    /// </summary>
    public static IEnumerable<string> OtherWindows(DiskVolume v)
    {
        if (v.Kind == VolumeKind.System || !Directory.Exists(Path.Combine(v.Root, "Windows", "System32")))
            return [];

        var names = new List<string> { @"Windows\Temp", @"Windows\SoftwareDistribution\Download", @"Windows\Minidump" };
        try
        {
            foreach (var dir in new DirectoryInfo(Path.Combine(v.Root, "Users")).GetDirectories())
            {
                if (PathUtil.IsReparsePoint(dir) || !PathUtil.IsRealUserProfile(dir)) continue;
                names.Add(Path.Combine("Users", dir.Name, "AppData", "Local", "Temp"));
                names.Add(Path.Combine("Users", dir.Name, "AppData", "Local", "CrashDumps"));
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { /* sem pasta Users */ }
        return Real(v.Root, names.ToArray());
    }

    /// <summary>Cache do Ubisoft Connect instalado em qualquer disco.</summary>
    public static IEnumerable<string> UbisoftCaches(DiskVolume v) => Real(v.Root,
        @"Program Files (x86)\Ubisoft\Ubisoft Game Launcher\cache",
        @"Program Files\Ubisoft\Ubisoft Game Launcher\cache",
        @"Ubisoft\Ubisoft Game Launcher\cache",
        @"Ubisoft Game Launcher\cache",
        @"Games\Ubisoft Game Launcher\cache");

    /// <summary>
    /// Cache de páginas, logs e despejos do programa Steam. Só vale para uma pasta que tenha o steam.exe;
    /// jogos, saves, configurações e o cache de manifestos (usado nas atualizações) ficam de fora.
    /// </summary>
    internal static IEnumerable<string> SteamClientFolders(string installDir) =>
        File.Exists(Path.Combine(installDir, "steam.exe"))
            ? Real(installDir, @"appcache\httpcache", "logs", "dumps")
            : [];

    public static IEnumerable<string> SteamClient(DiskVolume v) => SteamLibraries.Discover()
        .Where(dir => string.Equals(VolumeCatalog.RootOf(dir), v.Root, StringComparison.OrdinalIgnoreCase))
        .SelectMany(SteamClientFolders);

    /// <summary>Logs dos jogos da Riot instalados em qualquer disco.</summary>
    public static IEnumerable<string> RiotGameLogs(DiskVolume v) => Real(v.Root,
        @"Riot Games\League of Legends\Logs",
        @"Games\Riot Games\League of Legends\Logs");

    /// <summary>Pastas que existem e em que nenhum trecho abaixo da raiz é um link.</summary>
    private static IEnumerable<string> Real(string root, params string[] relative)
    {
        foreach (var name in relative)
        {
            var current = root;
            var ok = true;
            foreach (var part in name.Split(['\\', '/'], StringSplitOptions.RemoveEmptyEntries))
            {
                current = Path.Combine(current, part);
                var info = new DirectoryInfo(current);
                if (!info.Exists || PathUtil.IsReparsePoint(info)) { ok = false; break; }
            }
            if (ok) yield return current;
        }
    }
}
