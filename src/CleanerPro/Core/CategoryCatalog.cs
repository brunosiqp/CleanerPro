namespace CleanerPro.Core;

/// <summary>
/// Catálogo de tudo o que pode ser limpo. Para adicionar um novo alvo,
/// basta incluir uma nova <see cref="CleanupCategory"/> aqui.
/// </summary>
public static class CategoryCatalog
{
    private static readonly string[] WindowsUpdateServices = ["wuauserv", "bits", "dosvc"];

    internal const string DismDuration =
        "Costuma levar de 5 a 20 minutos (em servidores, pode passar de 30). O DISM informa o avanço aos saltos, então a barra fica parada por vários minutos.";

    internal const string ServicesDuration =
        "Os serviços do Windows Update são pausados antes e religados no fim: cada um pode levar até 45 segundos.";

    private static readonly string[] ChromiumProfileCaches =
    [
        "Cache", "Code Cache", "GPUCache", "DawnCache", "DawnGraphiteCache", "DawnWebGPUCache",
        "Media Cache", @"Service Worker\CacheStorage", @"Service Worker\ScriptCache"
    ];

    private static readonly string[] ChromiumRootCaches = ["GrShaderCache", "ShaderCache", "GraphiteDawnCache"];

    private static string X(string path) => PathUtil.Expand(path);

    private static bool AnyDir(params string[] paths) => paths.Any(p => Directory.Exists(X(p)));

    private static Func<IEnumerable<string>> Subs(string root, params string[] subs) =>
        () => subs.Select(s => Path.Combine(X(root), s));

    /// <summary>Pastas de cache de todos os perfis de um navegador baseado em Chromium.</summary>
    private static IEnumerable<string> ChromiumCaches(string userDataRoot, bool rootIsProfile = false)
    {
        var root = X(userDataRoot);
        if (!Directory.Exists(root)) return [];

        var profiles = new List<string> { Path.Combine(root, "Default"), Path.Combine(root, "Guest Profile") };
        if (rootIsProfile) profiles.Add(root);
        try { profiles.AddRange(Directory.EnumerateDirectories(root, "Profile *")); } catch { /* ignorado */ }

        var result = new List<string>();
        foreach (var profile in profiles.Where(Directory.Exists))
            result.AddRange(ChromiumProfileCaches.Select(c => Path.Combine(profile, c)));
        result.AddRange(ChromiumRootCaches.Select(c => Path.Combine(root, c)));
        return result;
    }

    private static IEnumerable<string> FirefoxCaches()
    {
        var result = new List<string>();
        foreach (var baseDir in new[] { X(@"%LOCALAPPDATA%\Mozilla\Firefox\Profiles"), X(@"%LOCALAPPDATA%\Packages\Mozilla.Firefox_n80bbvh6b1yt2\LocalCache\Local\Mozilla\Firefox\Profiles") })
        {
            if (!Directory.Exists(baseDir)) continue;
            foreach (var profile in Directory.EnumerateDirectories(baseDir))
                result.AddRange(new[] { "cache2", "startupCache", "thumbnails", "jumpListCache", "OfflineCache" }
                    .Select(s => Path.Combine(profile, s)));
        }
        return result;
    }

    private static bool AnyVolume(Func<DiskVolume, IEnumerable<string>> foldersOf) =>
        VolumeCatalog.DetectCached().Any(v => foldersOf(v).Any());

    /// <summary>Cache de uma loja de jogos: pastas por conta e/ou do computador.</summary>
    private static CleanupCategory Launcher(string id, string name, string process, params string[] folders) => new()
    {
        Id = id,
        Name = name,
        Description = "Cache e páginas da loja de jogos. Jogos e saves não são afetados; a loja pode pedir login de novo.",
        Glyph = "\uE7FC",
        Group = CategoryGroup.Applications,
        Preset = PresetLevel.Complete,
        Targets = [new FolderTarget(folders)],
        LockingProcesses = [process],
        Detect = () => AnyDir(folders)
    };

    /// <summary>
    /// Caches de pacotes movidos para outro disco por variável de ambiente. Só entram as subpastas que a própria
    /// ferramenta cria (ou uma pasta chamada "cache"), nunca a pasta que a variável aponta sem conferir.
    /// </summary>
    internal static IEnumerable<string> RelocatedDevCaches(Func<string, string?> variable)
    {
        (string Variable, string[] Subfolders)[] tools =
        [
            ("npm_config_cache", ["_cacache"]),
            ("PIP_CACHE_DIR", ["http", "http-v2", "wheels"]),
            ("YARN_CACHE_FOLDER", ["v6"])
        ];
        foreach (var (name, subfolders) in tools)
        {
            var root = variable(name);
            if (string.IsNullOrWhiteSpace(root) || !Path.IsPathFullyQualified(root)) continue;
            foreach (var sub in subfolders) yield return Path.Combine(root, sub);
        }

        var nuget = variable("NUGET_HTTP_CACHE_PATH");
        if (!string.IsNullOrWhiteSpace(nuget) && Path.IsPathFullyQualified(nuget) &&
            Path.GetFileName(nuget.TrimEnd('\\', '/')).Contains("cache", StringComparison.OrdinalIgnoreCase))
            yield return nuget;
    }

    /// <summary>Cache ou logs de um aplicativo: o que some é recriado por ele.</summary>
    private static CleanupCategory AppCache(string id, string name, string description, string process, params string[] folders) => new()
    {
        Id = id,
        Name = name,
        Description = description,
        Glyph = "",
        Group = CategoryGroup.Applications,
        Preset = PresetLevel.Complete,
        Targets = [new FolderTarget(folders)],
        LockingProcesses = [process],
        Detect = () => AnyDir(folders)
    };

    private static CleanupCategory Chromium(string id, string name, string userData, string process, bool rootIsProfile = false,
        Func<string, IEnumerable<string>>? caches = null, string? description = null) => new()
    {
        Id = id,
        Name = name,
        Description = description ?? "Cache de páginas, scripts e shaders de todos os perfis. Senhas, histórico, cookies e favoritos são preservados.",
        Glyph = "",
        Group = CategoryGroup.Browsers,
        Targets = [new FolderTarget(() => caches is null ? ChromiumCaches(userData, rootIsProfile) : caches(X(userData)))],
        LockingProcesses = [process],
        Detect = () => AnyDir(userData)
    };

    public static IReadOnlyList<CleanupCategory> Build() =>
    [
        // ───────────────────────── SISTEMA ─────────────────────────
        new()
        {
            Id = "temp_user", Name = "Temporários dos usuários",
            Description = "Arquivos deixados por instaladores e programas na pasta TEMP de cada conta.",
            Glyph = "", Group = CategoryGroup.System,
            Targets = [new FolderTarget("%TEMP%", @"%LOCALAPPDATA%\Temp") { UseRecentFilter = true }]
        },
        new()
        {
            Id = "temp_windows", Name = "Temporários do Windows",
            Description = "Pasta Windows\\Temp, usada por serviços e atualizações do sistema.",
            Glyph = "", Group = CategoryGroup.System,
            Targets = [new FolderTarget(@"%WINDIR%\Temp") { UseRecentFilter = true }]
        },
        new()
        {
            Id = "thumbnails", Name = "Miniaturas e ícones",
            Description = "Cache de miniaturas do Explorador. É recriado automaticamente quando necessário.",
            Glyph = "", Group = CategoryGroup.System,
            Targets = [new FolderTarget(@"%LOCALAPPDATA%\Microsoft\Windows\Explorer") { Patterns = ["thumbcache_*.db", "iconcache_*.db"], Recursive = false }]
        },
        new()
        {
            Id = "inetcache", Name = "Cache de Internet do Windows",
            Description = "Arquivos temporários da Internet usados por componentes do Windows e apps legados.",
            Glyph = "", Group = CategoryGroup.System,
            Targets = [new FolderTarget(@"%LOCALAPPDATA%\Microsoft\Windows\INetCache")]
        },
        new()
        {
            Id = "d3dscache", Name = "Cache de shaders DirectX",
            Description = "Shaders compilados pelo DirectX. São gerados novamente quando necessário.",
            Glyph = "", Group = CategoryGroup.System,
            Targets = [new FolderTarget(@"%LOCALAPPDATA%\D3DSCache")]
        },
        new()
        {
            Id = "wer", Name = "Relatórios de erros",
            Description = "Relatórios do Windows Error Reporting e despejos de falhas de aplicativos.",
            Glyph = "", Group = CategoryGroup.System,
            Targets =
            [
                new FolderTarget(
                    @"%LOCALAPPDATA%\CrashDumps",
                    @"%LOCALAPPDATA%\Microsoft\Windows\WER\ReportArchive",
                    @"%LOCALAPPDATA%\Microsoft\Windows\WER\ReportQueue",
                    @"%LOCALAPPDATA%\Microsoft\Windows\WER\Temp",
                    @"%ProgramData%\Microsoft\Windows\WER\ReportArchive",
                    @"%ProgramData%\Microsoft\Windows\WER\ReportQueue",
                    @"%ProgramData%\Microsoft\Windows\WER\Temp")
            ]
        },
        new()
        {
            Id = "recycle", Name = "Lixeira",
            Description = "Esvazia a Lixeira de todas as unidades.",
            Glyph = "", Group = CategoryGroup.System, Risk = RiskLevel.Moderate,
            Targets = [new RecycleBinTarget()],
            Note = "Os itens da Lixeira serão excluídos permanentemente."
        },
        new()
        {
            Id = "dns", Name = "Cache DNS",
            Description = "Limpa a resolução de nomes em cache. Útil para resolver problemas de conexão.",
            Glyph = "", Group = CategoryGroup.System, IsAction = true,
            Targets = [new DnsFlushTarget()]
        },
        new()
        {
            Id = "syslogs", Name = "Logs antigos do sistema",
            Description = "Logs de CBS, DISM e Windows Update com mais de 7 dias.",
            Glyph = "", Group = CategoryGroup.System, Preset = PresetLevel.Complete,
            Targets =
            [
                new FolderTarget(@"%WINDIR%\Logs\CBS", @"%WINDIR%\Logs\DISM") { Patterns = ["*.log", "*.cab"], Recursive = false, MinimumAge = TimeSpan.FromDays(7) },
                new FolderTarget(@"%WINDIR%\Logs\WindowsUpdate") { Patterns = ["*.etl"], MinimumAge = TimeSpan.FromDays(7) },
                new FolderTarget(@"%WINDIR%\Panther") { Patterns = ["*.log", "*.etl"], Recursive = false, MinimumAge = TimeSpan.FromDays(30) }
            ]
        },
        new()
        {
            Id = "memdumps", Name = "Despejos de memória",
            Description = "MEMORY.DMP, minidumps e relatórios de kernel gerados após telas azuis.",
            Glyph = "", Group = CategoryGroup.System, Risk = RiskLevel.Moderate, Preset = PresetLevel.Complete,
            Targets =
            [
                new FileTarget(@"%WINDIR%\MEMORY.DMP"),
                new FolderTarget(@"%WINDIR%\Minidump"),
                new FolderTarget(@"%WINDIR%\LiveKernelReports") { Patterns = ["*.dmp"] }
            ],
            Note = "Remove os arquivos usados para diagnosticar telas azuis."
        },

        new()
        {
            Id = "disk_temp", Name = "Pastas Temp na raiz dos discos",
            Description = "Conteúdo de X:\\Temp e X:\\tmp parado há mais de 7 dias, em todos os discos marcados.",
            Glyph = "\uE8B7", Group = CategoryGroup.System, Risk = RiskLevel.Advanced, Preset = PresetLevel.Manual,
            Targets = [new VolumeFolderTarget(DiskLeftovers.RootTemp) { MinimumAge = TimeSpan.FromDays(7) }],
            Note = "Confira antes: algumas pessoas guardam arquivos próprios em pastas chamadas Temp.",
            Detect = () => AnyVolume(DiskLeftovers.RootTemp)
        },
        new()
        {
            Id = "other_windows", Name = "Outro Windows em outro disco",
            Description = "Temporários, downloads do Windows Update e despejos de uma instalação antiga ou dual boot.",
            Glyph = "\uE8B7", Group = CategoryGroup.System, Risk = RiskLevel.Advanced, Preset = PresetLevel.Manual,
            Targets = [new VolumeFolderTarget(DiskLeftovers.OtherWindows) { MinimumAge = TimeSpan.FromDays(7) }],
            Note = "Se você ainda usa esse outro Windows (dual boot), feche-o por completo antes (sem hibernar).",
            Detect = () => AnyVolume(DiskLeftovers.OtherWindows)
        },

        new()
        {
            Id = "iis_logs", Name = "Logs do IIS",
            Description = "Logs de sites, FTP, HTTPERR e rastreamento de falhas com mais de 14 dias, nos locais padrão e nos configurados no IIS.",
            Glyph = "", Group = CategoryGroup.System, Risk = RiskLevel.Moderate, Preset = PresetLevel.Complete,
            Targets = [new IisLogTarget()],
            Note = "Se a empresa precisa guardar logs por mais tempo (auditoria), desmarque este item.",
            Detect = () => IisLogs.SystemFolders().Any() || AnyVolume(IisLogs.DefaultFolders)
        },

        // ──────────────────── WINDOWS UPDATE ────────────────────
        new()
        {
            Id = "windows_leftovers", Name = "Sobras de instalações do Windows",
            Description = "Sistema antigo em Windows.old, arquivos de instalação ($WINDOWS.~BT) e fragmentos do CHKDSK, com mais de 10 dias. Documentos em Windows.old\\Users são preservados.",
            Glyph = "\uE74D", Group = CategoryGroup.WindowsUpdate, Risk = RiskLevel.Advanced, Preset = PresetLevel.Manual,
            Targets = [new VolumeFolderTarget(DiskLeftovers.WindowsLeftovers) { MinimumAge = TimeSpan.FromDays(10) }],
            Note = "Depois disso não dá para voltar à versão anterior do Windows.",
            ExpectedDuration = "Windows.old costuma ter centenas de milhares de arquivos: pode levar de 5 a 30 minutos.",
            Detect = () => AnyVolume(DiskLeftovers.WindowsLeftovers)
        },
        new()
        {
            Id = "wu_download", Name = "Downloads do Windows Update",
            Description = "Pacotes de atualização já instalados. Os serviços são pausados e religados automaticamente.",
            Glyph = "", Group = CategoryGroup.WindowsUpdate, Preset = PresetLevel.Complete,
            Targets = [new FolderTarget(@"%WINDIR%\SoftwareDistribution\Download")],
            RequiredStoppedServices = WindowsUpdateServices,
            ExpectedDuration = ServicesDuration
        },
        new()
        {
            Id = "delivery_opt", Name = "Otimização de Entrega",
            Description = "Cache de atualizações compartilhadas com outros PCs da rede (Delivery Optimization).",
            Glyph = "", Group = CategoryGroup.WindowsUpdate, Preset = PresetLevel.Complete,
            Targets =
            [
                new FolderTarget(
                    @"%WINDIR%\SoftwareDistribution\DeliveryOptimization",
                    @"%ProgramData%\Microsoft\Windows\DeliveryOptimization\Cache",
                    @"%WINDIR%\ServiceProfiles\NetworkService\AppData\Local\Microsoft\Windows\DeliveryOptimization\Cache")
            ],
            RequiredStoppedServices = WindowsUpdateServices,
            ExpectedDuration = ServicesDuration
        },
        new()
        {
            Id = "dism", Name = "Componentes antigos (DISM)",
            Description = "Remove versões substituídas de componentes do Windows (WinSxS).",
            Glyph = "", Group = CategoryGroup.WindowsUpdate, Risk = RiskLevel.Moderate, Preset = PresetLevel.Complete,
            SizeUnknown = true,
            Targets = [new DismTarget()],
            ExpectedDuration = DismDuration
        },
        new()
        {
            Id = "dism_resetbase", Name = "Compactar base de componentes",
            Description = "DISM /ResetBase: libera mais espaço, mas impede desinstalar atualizações já aplicadas.",
            Glyph = "", Group = CategoryGroup.WindowsUpdate, Risk = RiskLevel.Advanced, Preset = PresetLevel.Manual,
            SizeUnknown = true,
            Targets = [new DismTarget { ResetBase = true }],
            Note = "IRREVERSÍVEL: atualizações instaladas não poderão mais ser desinstaladas.",
            ExpectedDuration = DismDuration
        },

        // ─────────────────────── NAVEGADORES ───────────────────────
        Chromium("chrome", "Google Chrome", @"%LOCALAPPDATA%\Google\Chrome\User Data", "chrome"),
        Chromium("edge", "Microsoft Edge", @"%LOCALAPPDATA%\Microsoft\Edge\User Data", "msedge"),
        Chromium("brave", "Brave", @"%LOCALAPPDATA%\BraveSoftware\Brave-Browser\User Data", "brave"),
        Chromium("vivaldi", "Vivaldi", @"%LOCALAPPDATA%\Vivaldi\User Data", "vivaldi"),
        Chromium("opera", "Opera", @"%LOCALAPPDATA%\Opera Software\Opera Stable", "opera", rootIsProfile: true),
        Chromium("operagx", "Opera GX", @"%LOCALAPPDATA%\Opera Software\Opera GX Stable", "opera", rootIsProfile: true),
        // Bonnie guarda cofre, bancos de dados e sessão na mesma pasta: só as pastas de cache conhecidas entram.
        Chromium("bonnie", "Bonnie Browser", BonnieBrowser.DataRoot, BonnieBrowser.ProcessName,
            caches: BonnieBrowser.CacheFolders,
            description: "Cache de páginas, scripts e shaders de todos os perfis. Senhas, histórico, cookies, favoritos e a sessão salva são preservados."),
        new()
        {
            Id = "firefox", Name = "Mozilla Firefox",
            Description = "Cache de páginas e miniaturas de todos os perfis. Senhas, histórico e favoritos são preservados.",
            Glyph = "", Group = CategoryGroup.Browsers,
            Targets = [new FolderTarget(FirefoxCaches)],
            LockingProcesses = ["firefox"],
            Detect = () => FirefoxCaches().Any()
        },

        // ─────────────────────── APLICATIVOS ───────────────────────
        new()
        {
            Id = "discord", Name = "Discord",
            Description = "Cache de imagens, vídeos e código do Discord.",
            Glyph = "", Group = CategoryGroup.Applications, Preset = PresetLevel.Complete,
            Targets =
            [
                .. new[] { "discord", "discordptb", "discordcanary" }.Select(app => new FolderTarget(
                    Subs(@"%APPDATA%\" + app, "Cache", "Code Cache", "GPUCache", "DawnCache", "DawnGraphiteCache", "DawnWebGPUCache")))
            ],
            LockingProcesses = ["Discord", "DiscordPTB", "DiscordCanary"],
            Detect = () => AnyDir(@"%APPDATA%\discord", @"%APPDATA%\discordptb", @"%APPDATA%\discordcanary")
        },
        new()
        {
            Id = "teams", Name = "Microsoft Teams",
            Description = "Cache do Teams (clássico e novo). Conversas e arquivos ficam na nuvem.",
            Glyph = "", Group = CategoryGroup.Applications, Preset = PresetLevel.Complete,
            Targets =
            [
                new FolderTarget(Subs(@"%APPDATA%\Microsoft\Teams", "Cache", "Code Cache", "GPUCache", "tmp", @"Service Worker\CacheStorage")),
                new FolderTarget(() => ChromiumCaches(@"%LOCALAPPDATA%\Packages\MSTeams_8wekyb3d8bbwe\LocalCache\Microsoft\MSTeams\EBWebView"))
            ],
            LockingProcesses = ["ms-teams", "Teams"],
            Detect = () => AnyDir(@"%APPDATA%\Microsoft\Teams", @"%LOCALAPPDATA%\Packages\MSTeams_8wekyb3d8bbwe")
        },
        new()
        {
            Id = "spotify", Name = "Spotify",
            Description = "Músicas e imagens armazenadas em cache. Downloads offline não são afetados.",
            Glyph = "", Group = CategoryGroup.Applications, Preset = PresetLevel.Complete,
            Targets =
            [
                new FolderTarget(Subs(@"%LOCALAPPDATA%\Spotify", "Data", @"Browser\Cache", @"Browser\GPUCache")),
                new FolderTarget(@"%LOCALAPPDATA%\Packages\SpotifyAB.SpotifyMusic_zpdnekdrzrea0\LocalCache\Spotify\Data")
            ],
            LockingProcesses = ["Spotify"],
            Detect = () => AnyDir(@"%LOCALAPPDATA%\Spotify", @"%LOCALAPPDATA%\Packages\SpotifyAB.SpotifyMusic_zpdnekdrzrea0")
        },
        new()
        {
            Id = "steam", Name = "Steam",
            Description = "Cache do navegador interno, logs e despejos da Steam. Jogos, saves e login não são afetados.",
            Glyph = "", Group = CategoryGroup.Applications, Preset = PresetLevel.Complete,
            Targets = [new FolderTarget(@"%LOCALAPPDATA%\Steam\htmlcache"), new VolumeFolderTarget(DiskLeftovers.SteamClient)],
            LockingProcesses = ["steam", "steamwebhelper"],
            Detect = () => AnyDir(@"%LOCALAPPDATA%\Steam")
        },
        new()
        {
            Id = "steam_libraries", Name = "Steam: bibliotecas em todos os discos",
            Description = "Shaders compilados e temporários das bibliotecas de jogos de cada disco. A Steam recria o cache; jogos, saves e downloads em andamento não são afetados.",
            Glyph = "", Group = CategoryGroup.Applications, Preset = PresetLevel.Complete,
            Targets = [new VolumeFolderTarget(SteamLibraries.FoldersFor)],
            LockingProcesses = ["steam", "steamwebhelper"],
            Detect = () => SteamLibraries.Discover().Count > 0
        },
        Launcher("epic", "Epic Games Launcher", "EpicGamesLauncher",
            @"%LOCALAPPDATA%\EpicGamesLauncher\Saved\webcache", @"%LOCALAPPDATA%\EpicGamesLauncher\Saved\webcache_4147",
            @"%LOCALAPPDATA%\EpicGamesLauncher\Saved\webcache_4430", @"%LOCALAPPDATA%\EpicGamesLauncher\Saved\Logs"),
        Launcher("battlenet", "Battle.net", "Battle.net",
            @"%LOCALAPPDATA%\Battle.net\Cache", @"%ProgramData%\Blizzard Entertainment\Battle.net\Cache"),
        Launcher("ea", "EA app", "EADesktop",
            @"%LOCALAPPDATA%\Electronic Arts\EA Desktop\CEF\BrowserCache\EADesktop\Cache",
            @"%LOCALAPPDATA%\Electronic Arts\EA Desktop\CEF\BrowserCache\EADesktop\Code Cache",
            @"%LOCALAPPDATA%\Electronic Arts\EA Desktop\CEF\BrowserCache\EADesktop\GPUCache"),
        Launcher("gog", "GOG Galaxy", "GalaxyClient", @"%ProgramData%\GOG.com\Galaxy\webcache"),
        new()
        {
            Id = "ubisoft", Name = "Ubisoft Connect",
            Description = "Cache da loja em qualquer disco onde ela esteja instalada. Jogos e saves não são afetados.",
            Glyph = "\uE7FC", Group = CategoryGroup.Applications, Preset = PresetLevel.Complete,
            Targets = [new VolumeFolderTarget(DiskLeftovers.UbisoftCaches)],
            LockingProcesses = ["UbisoftConnect", "upc"],
            Detect = () => AnyVolume(DiskLeftovers.UbisoftCaches)
        },
        new()
        {
            Id = "riot", Name = "Riot Client e jogos da Riot",
            Description = "Logs do Riot Client, League of Legends e VALORANT. Login e configurações ficam em outras pastas.",
            Glyph = "", Group = CategoryGroup.Applications, Preset = PresetLevel.Complete,
            Targets =
            [
                new FolderTarget(@"%LOCALAPPDATA%\Riot Games\Riot Client\Logs", @"%LOCALAPPDATA%\VALORANT\Saved\Logs"),
                new VolumeFolderTarget(DiskLeftovers.RiotGameLogs)
            ],
            LockingProcesses = ["RiotClientServices"],
            Detect = () => AnyDir(@"%LOCALAPPDATA%\Riot Games\Riot Client\Logs", @"%LOCALAPPDATA%\VALORANT\Saved\Logs")
                || AnyVolume(DiskLeftovers.RiotGameLogs)
        },
        AppCache("roblox", "Roblox", "Logs do Roblox. Jogos, conta e configurações não são afetados.", "RobloxPlayerBeta",
            @"%LOCALAPPDATA%\Roblox\logs"),
        AppCache("minecraft", "Minecraft", "Logs, relatórios de falha e cache do lançador. Mundos, mods e configurações não são afetados.", "MinecraftLauncher",
            @"%APPDATA%\.minecraft\logs", @"%APPDATA%\.minecraft\crash-reports", @"%APPDATA%\.minecraft\webcache2"),
        AppCache("zoom", "Zoom", "Logs do Zoom. Gravações e configurações não são afetadas.", "Zoom",
            @"%APPDATA%\Zoom\logs"),
        AppCache("cursor", "Cursor", "Caches e logs do editor. Configurações e extensões são preservadas.", "Cursor",
            @"%APPDATA%\Cursor\Cache", @"%APPDATA%\Cursor\CachedData", @"%APPDATA%\Cursor\Code Cache",
            @"%APPDATA%\Cursor\GPUCache", @"%APPDATA%\Cursor\CachedExtensionVSIXs", @"%APPDATA%\Cursor\logs"),
        AppCache("postman", "Postman", "Caches e logs. Coleções, ambientes e login não são afetados.", "Postman",
            @"%APPDATA%\Postman\Cache", @"%APPDATA%\Postman\Code Cache", @"%APPDATA%\Postman\GPUCache", @"%APPDATA%\Postman\logs"),
        new()
        {
            Id = "adobe_media", Name = "Cache de mídia Adobe",
            Description = "Arquivos de pré-visualização do Premiere e After Effects. Projetos e mídias originais não são afetados.",
            Glyph = "", Group = CategoryGroup.Applications, Risk = RiskLevel.Advanced, Preset = PresetLevel.Manual,
            Targets = [new FolderTarget(@"%APPDATA%\Adobe\Common\Media Cache Files", @"%APPDATA%\Adobe\Common\Media Cache", @"%APPDATA%\Adobe\Common\Peak Files")],
            LockingProcesses = ["Adobe Premiere Pro", "AfterFX"],
            Note = "Ao reabrir um projeto, o programa recria os arquivos e pode demorar.",
            Detect = () => AnyDir(@"%APPDATA%\Adobe\Common\Media Cache Files", @"%APPDATA%\Adobe\Common\Media Cache")
        },
        new()
        {
            Id = "vscode", Name = "Visual Studio Code",
            Description = "Caches, logs e pacotes de extensões já instaladas. Configurações são preservadas.",
            Glyph = "", Group = CategoryGroup.Applications, Preset = PresetLevel.Complete,
            Targets = [new FolderTarget(Subs(@"%APPDATA%\Code", "Cache", "CachedData", "Code Cache", "GPUCache", "CachedExtensionVSIXs", "logs"))],
            LockingProcesses = ["Code"],
            Detect = () => AnyDir(@"%APPDATA%\Code")
        },
        new()
        {
            Id = "slack", Name = "Slack",
            Description = "Cache de mídia e código do Slack.",
            Glyph = "", Group = CategoryGroup.Applications, Preset = PresetLevel.Complete,
            Targets = [new FolderTarget(Subs(@"%APPDATA%\Slack", "Cache", "Code Cache", "GPUCache", @"Service Worker\CacheStorage", "logs"))],
            LockingProcesses = ["slack"],
            Detect = () => AnyDir(@"%APPDATA%\Slack")
        },

        // ───────────────────── PLACA DE VÍDEO ─────────────────────
        new()
        {
            Id = "nvidia", Name = "Cache de shaders NVIDIA",
            Description = "Shaders compilados pelo driver NVIDIA. Jogos podem demorar um pouco mais no primeiro carregamento.",
            Glyph = "", Group = CategoryGroup.Graphics, Preset = PresetLevel.Complete,
            Targets =
            [
                new FolderTarget(
                    @"%LOCALAPPDATA%\NVIDIA\DXCache", @"%LOCALAPPDATA%\NVIDIA\GLCache",
                    @"%USERPROFILE%\AppData\LocalLow\NVIDIA\PerDriverVersion\DXCache",
                    @"%USERPROFILE%\AppData\LocalLow\NVIDIA\PerDriverVersion\GLCache",
                    @"%ProgramData%\NVIDIA Corporation\NV_Cache")
            ],
            Detect = () => AnyDir(@"%LOCALAPPDATA%\NVIDIA", @"%ProgramData%\NVIDIA Corporation\NV_Cache")
        },
        new()
        {
            Id = "amd", Name = "Cache de shaders AMD",
            Description = "Shaders DirectX, OpenGL e Vulkan compilados pelo driver AMD.",
            Glyph = "", Group = CategoryGroup.Graphics, Preset = PresetLevel.Complete,
            Targets = [new FolderTarget(Subs(@"%LOCALAPPDATA%\AMD", "DxCache", "DxcCache", "GLCache", "VkCache", "OglCache"))],
            Detect = () => AnyDir(@"%LOCALAPPDATA%\AMD")
        },
        new()
        {
            Id = "intel", Name = "Cache de shaders Intel",
            Description = "Shaders compilados pelo driver gráfico Intel.",
            Glyph = "", Group = CategoryGroup.Graphics, Preset = PresetLevel.Complete,
            Targets = [new FolderTarget(@"%LOCALAPPDATA%\Intel\ShaderCache", @"%USERPROFILE%\AppData\LocalLow\Intel\ShaderCache")],
            Detect = () => AnyDir(@"%LOCALAPPDATA%\Intel\ShaderCache", @"%USERPROFILE%\AppData\LocalLow\Intel\ShaderCache")
        },

        // ────────────────────── DESENVOLVEDOR ──────────────────────
        new()
        {
            Id = "devcaches", Name = "Caches de pacotes",
            Description = "Caches HTTP do NuGet, npm, pip e Yarn. Os pacotes são baixados novamente quando necessário.",
            Glyph = "", Group = CategoryGroup.Developer, Risk = RiskLevel.Advanced, Preset = PresetLevel.Manual,
            Targets =
            [
                new FolderTarget(
                    @"%LOCALAPPDATA%\NuGet\v3-cache", @"%LOCALAPPDATA%\NuGet\plugins-cache",
                    @"%LOCALAPPDATA%\npm-cache\_cacache", @"%LOCALAPPDATA%\pip\cache", @"%LOCALAPPDATA%\Yarn\Cache"),
                new FolderTarget(() => RelocatedDevCaches(Environment.GetEnvironmentVariable))
            ],
            Detect = () => AnyDir(@"%LOCALAPPDATA%\NuGet\v3-cache", @"%LOCALAPPDATA%\npm-cache", @"%LOCALAPPDATA%\pip\cache", @"%LOCALAPPDATA%\Yarn\Cache")
                || RelocatedDevCaches(Environment.GetEnvironmentVariable).Any(Directory.Exists)
        }
    ];
}
