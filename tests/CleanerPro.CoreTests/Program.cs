using System.Net.Http;
using CleanerPro.Core;
int fail = 0;
void Check(bool ok, string name) { Console.WriteLine($"{(ok ? "PASS" : "FAIL")}  {name}"); if (!ok) fail++; }

var baseDir = Path.Combine(Path.GetTempPath(), "wcp_test_" + Guid.NewGuid().ToString("N"));
var root = Path.Combine(baseDir, "cache");
var outside = Path.Combine(baseDir, "precious");
Directory.CreateDirectory(Path.Combine(root, "sub", "deep"));
Directory.CreateDirectory(outside);
File.WriteAllText(Path.Combine(outside, "keep.txt"), "do not delete");
File.WriteAllText(Path.Combine(root, "a.tmp"), new string('x', 1000));
File.WriteAllText(Path.Combine(root, "sub", "deep", "b.tmp"), new string('x', 500));
var recent = Path.Combine(root, "recent.tmp"); File.WriteAllText(recent, "new");
foreach (var f in new[] { Path.Combine(root, "a.tmp"), Path.Combine(root, "sub", "deep", "b.tmp") })
{ File.SetCreationTimeUtc(f, DateTime.UtcNow.AddDays(-3)); File.SetLastWriteTimeUtc(f, DateTime.UtcNow.AddDays(-3)); }
// Criar links simbólicos exige privilégio (admin ou Modo de Desenvolvedor). Sem ele, os testes de link são pulados.
bool canLink = true;
try
{
    Directory.CreateSymbolicLink(Path.Combine(root, "link_to_precious"), outside);
    File.CreateSymbolicLink(Path.Combine(root, "filelink"), Path.Combine(outside, "keep.txt"));
}
catch (IOException) { canLink = false; Console.WriteLine("SKIP  symlink tests (sem privilégio para criar links simbólicos)"); }
catch (UnauthorizedAccessException) { canLink = false; Console.WriteLine("SKIP  symlink tests (sem privilégio para criar links simbólicos)"); }

var log = new AppLogger(Path.Combine(baseDir, "logs"));
var target = new FolderTarget(root) { UseRecentFilter = true };
var opts = new CleanupOptions { SkipRecentFiles = true };

var scan = target.Execute(new CleanupContext { Options = opts, Log = log, DryRun = true }, default);
Check(scan.Bytes >= 1500 && scan.SkippedRecent >= 1, $"scan measures old files only (bytes={scan.Bytes}, recent={scan.SkippedRecent})");
Check(File.Exists(Path.Combine(root, "a.tmp")), "dry-run deletes nothing");

var run = target.Execute(new CleanupContext { Options = opts, Log = log, DryRun = false }, default);
Check(!File.Exists(Path.Combine(root, "a.tmp")) && !File.Exists(Path.Combine(root, "sub", "deep", "b.tmp")), "old files deleted");
Check(File.Exists(recent), "recent file preserved (24h filter)");
Check(Directory.Exists(root), "root folder preserved");
var run2 = target.Execute(new CleanupContext { Options = new CleanupOptions { SkipRecentFiles = false }, Log = log }, default);
Check(!File.Exists(recent), "filter off: recent file deleted");
Check(!Directory.Exists(Path.Combine(root, "sub")), "empty subfolders removed");
Check(File.Exists(Path.Combine(outside, "keep.txt")), "symlink target NOT touched");
if (canLink)
    Check(!Directory.Exists(Path.Combine(root, "link_to_precious")) && !File.Exists(Path.Combine(root, "link_to_precious")), "directory link itself removed");
Console.WriteLine($"      freed={run.Bytes} files={run.Files} folders={run.Folders}");

// Patterns, non recursive
var pdir = Path.Combine(baseDir, "explorer"); Directory.CreateDirectory(Path.Combine(pdir, "nested"));
foreach (var n in new[] { "thumbcache_32.db", "iconcache_16.db", "other.db" }) File.WriteAllText(Path.Combine(pdir, n), "x");
File.WriteAllText(Path.Combine(pdir, "nested", "thumbcache_1.db"), "x");
new FolderTarget(pdir) { Patterns = ["thumbcache_*.db", "iconcache_*.db"], Recursive = false }
    .Execute(new CleanupContext { Options = opts, Log = log }, default);
Check(!File.Exists(Path.Combine(pdir, "thumbcache_32.db")) && !File.Exists(Path.Combine(pdir, "iconcache_16.db")), "pattern files deleted");
Check(File.Exists(Path.Combine(pdir, "other.db")) && File.Exists(Path.Combine(pdir, "nested", "thumbcache_1.db")), "non-matching / nested preserved");

// Safety guard
var home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
Check(!SafetyGuard.IsAllowedRoot("/"), "drive root blocked");
Check(!SafetyGuard.IsAllowedRoot(home), "user profile blocked");
Check(!SafetyGuard.IsAllowedRoot(Path.GetDirectoryName(home)!), "parent of profile blocked");
Check(SafetyGuard.IsAllowedRoot(Path.Combine(home, "somecache")), "subfolder allowed");

// Per-user path resolution
var other = new UserProfileInfo("maria", "/x/Users/maria", IsCurrent: false);
using (PathUtil.UseProfile(other))
{
    var local = PathUtil.Expand(@"%LOCALAPPDATA%\Google");
    var roaming = PathUtil.Expand(@"%APPDATA%\discord");
    var temp = PathUtil.Expand("%TEMP%");
    Check(local.StartsWith(Path.Combine("/x/Users/maria", "AppData", "Local")), $"LOCALAPPDATA maps to other profile ({local})");
    Check(roaming.StartsWith(Path.Combine("/x/Users/maria", "AppData", "Roaming")), $"APPDATA maps to other profile ({roaming})");
    Check(temp == Path.Combine("/x/Users/maria", "AppData", "Local", "Temp"), $"TEMP maps to other profile ({temp})");
}
var cur = PathUtil.Expand("%LOCALAPPDATA%");
Check(!cur.Contains("maria"), "scope restored after profile");
using (PathUtil.UseProfile(PathUtil.CurrentProfile))
    Check(!PathUtil.Expand("%TEMP%").Contains("maria"), "current profile uses real env vars");

// AllUsers on/off: a fake second profile root with a temp file is only cleaned via the profile loop
var fakeHome = Path.Combine(baseDir, "fakeuser");
var fakeTemp = Path.Combine(fakeHome, "AppData", "Local", "Temp");
Directory.CreateDirectory(fakeTemp);
File.WriteAllText(Path.Combine(fakeTemp, "x.tmp"), "x");
var fakeProfile = new UserProfileInfo("fake", fakeHome, IsCurrent: false);
var perUser = new FolderTarget(() => new[] { PathUtil.Expand("%TEMP%") });
using (PathUtil.UseProfile(fakeProfile))
{
    // resolver chamado dentro do escopo devolve a pasta TEMP da conta "fake"
    var resolved = PathUtil.Expand("%TEMP%");
    Check(resolved == fakeTemp, "resolver inside scope targets that account's TEMP");
}

// Profile filter (padrões vistos num servidor RDS real)
var pr = Path.Combine(baseDir, "profiles");
bool Real(string name, bool withAppData = true)
{
    var d = Directory.CreateDirectory(Path.Combine(pr, name));
    if (withAppData) Directory.CreateDirectory(Path.Combine(d.FullName, "AppData"));
    return PathUtil.IsRealUserProfile(d);
}
Check(Real("joao.silva"), "real user accepted");
Check(Real("Administrator"), "admin accepted");
Check(!Real("TEMP"), "TEMP rejected");
Check(!Real("TEMP.EMPRESA.073"), "TEMP.DOMAIN.nnn rejected");
Check(!Real(".NET v4.5"), ".NET v4.5 rejected");
Check(!Real("Classic .NET AppPool"), "AppPool rejected");
Check(!Real("Public"), "Public rejected");
Check(!Real("semappdata", withAppData: false), "folder without AppData rejected");

// Catalog sanity
var cats = CategoryCatalog.Build();
Check(cats.Select(c => c.Id).Distinct().Count() == cats.Count, $"catalog ids unique ({cats.Count} categories)");
Check(cats.All(c => c.Targets.Count > 0), "every category has targets");
Check(cats.All(c => c.Id != "temp_profiles"), "old per-profile TEMP category removed (covered by AllUsers)");
Check(new CleanupOptions().AllUsers, "AllUsers is on by default");

// ── Vários discos ──
// Quais unidades entram na lista
Check(VolumeCatalog.Classify(DriveType.Fixed, true, false) == VolumeKind.Fixed, "fixed drive listed");
Check(VolumeCatalog.Classify(DriveType.Fixed, true, true) == VolumeKind.System, "system drive flagged as system");
Check(VolumeCatalog.Classify(DriveType.Removable, true, false) == VolumeKind.Removable, "removable listed as removable");
Check(VolumeCatalog.Classify(DriveType.Network, true, false) is null, "network drive excluded");
Check(VolumeCatalog.Classify(DriveType.CDRom, true, false) is null, "optical drive excluded");
Check(VolumeCatalog.Classify(DriveType.Fixed, false, false) is null, "drive not ready excluded");

// Filtro por disco nas opções
var onlyD = new CleanupOptions { SelectedDrives = CleanupOptions.RootSet([@"D:\"]) };
Check(onlyD.IncludesDrive(@"D:\") && onlyD.IncludesDrive("d:") && !onlyD.IncludesDrive(@"E:\"), "drive selection is case/slash tolerant");
Check(new CleanupOptions().IncludesPath(@"Z:\any"), "no selection = no filter (legacy behavior)");
if (OperatingSystem.IsWindows())
{
    Check(onlyD.IncludesPath(@"D:\Cache\x") && !onlyD.IncludesPath(@"C:\Cache\x"), "paths filtered by selected drive");
    Check(onlyD.IncludesPath(@"\\srv\share\x"), "UNC paths follow the old rule");

    // Pastas sensíveis de qualquer disco
    foreach (var p in new[] { @"D:\Windows", @"E:\Program Files", @"E:\Program Files (x86)", @"D:\Users", @"D:\ProgramData",
                              @"D:\System Volume Information", @"D:\Windows\System32", @"D:\Windows\WinSxS" })
        Check(!SafetyGuard.IsAllowedRoot(p), $"protected on any drive: {p}");
    Check(SafetyGuard.IsAllowedRoot(@"D:\Windows\Temp"), @"D:\Windows\Temp is allowed");
    Check(SafetyGuard.IsAllowedRoot(@"D:\SteamLibrary\steamapps\shadercache"), "steam shader cache on D: allowed");
    Check(!SafetyGuard.IsAllowedRoot(@"D:\"), "other drive root blocked");

    // Só a pasta de cada disco marcado é limpa
    var vol = Path.Combine(baseDir, "vol");
    Directory.CreateDirectory(Path.Combine(vol, "cache"));
    File.WriteAllText(Path.Combine(vol, "cache", "z.tmp"), "x");
    var drive = VolumeCatalog.RootOf(vol)!;
    var otherDrive = drive.StartsWith("C", StringComparison.OrdinalIgnoreCase) ? @"Z:\" : @"C:\";
    var excluded = new CleanupOptions { SkipRecentFiles = false, SelectedDrives = CleanupOptions.RootSet([otherDrive]) };
    var included = new CleanupOptions { SkipRecentFiles = false, SelectedDrives = CleanupOptions.RootSet([drive]) };
    var folder = new FolderTarget(Path.Combine(vol, "cache"));
    folder.Execute(new CleanupContext { Options = excluded, Log = log }, default);
    Check(File.Exists(Path.Combine(vol, "cache", "z.tmp")), "unselected drive: folder left untouched");
    folder.Execute(new CleanupContext { Options = included, Log = log }, default);
    Check(!File.Exists(Path.Combine(vol, "cache", "z.tmp")), "selected drive: folder cleaned");
}

// Bibliotecas Steam
var vdf = "\"libraryfolders\"\n{\n\t\"0\"\n\t{\n\t\t\"path\"\t\t\"C:\\\\Program Files (x86)\\\\Steam\"\n\t}\n\t\"1\"\n\t{\n\t\t\"path\"\t\t\"D:\\\\Games\\\\SteamLibrary\"\n\t}\n}";
var libs = SteamLibraries.ParseLibraryPaths(vdf);
Check(libs.Count == 2 && libs[1] == @"D:\Games\SteamLibrary", $"libraryfolders.vdf parsed ({string.Join(" | ", libs)})");
var steamRoot = Path.Combine(baseDir, "steamdisk");
Directory.CreateDirectory(Path.Combine(steamRoot, "SteamLibrary", "steamapps", "shadercache"));
File.WriteAllText(Path.Combine(steamRoot, "SteamLibrary", "steamapps", "shadercache", "s.bin"), "x");
var found = SteamLibraries.DiscoverCore([steamRoot]);
Check(found.Count == 1 && found[0].EndsWith("SteamLibrary"), "steam library discovered on another disk");
Check(!SteamLibraries.DiscoverCore([Path.Combine(baseDir, "nada")]).Any(), "no steamapps = no library");
Check(cats.Any(c => c.Id == "steam_libraries"), "steam libraries category in catalog");

// Relatórios antigos (sem lista de discos) continuam abrindo
var oldJson = "{\"Date\":\"2026-11-30T10:00:00\",\"Mode\":\"Rápida\",\"BytesFreed\":123}";
var oldReport = System.Text.Json.JsonSerializer.Deserialize<CleanupReport>(oldJson);
Check(oldReport is { Disks.Count: 0, BytesFreed: 123 }, "old report without Disks still loads");

// Verificação de atualização (releases do GitHub)
var curV = new Version(5, 2, 0, 0);
Check(UpdateChecker.ParseTag("v5.3.0") == new Version(5, 3, 0) && UpdateChecker.ParseTag("5.3") == new Version(5, 3, 0), "update: tag parsing (v prefix, 2 parts)");
Check(UpdateChecker.ParseTag("v5.3.0-beta.1") == new Version(5, 3, 0) && UpdateChecker.ParseTag("abc") is null && UpdateChecker.ParseTag(null) is null, "update: suffix ignored, garbage rejected");
Check(UpdateChecker.IsNewer(curV, new Version(5, 2, 1)) && UpdateChecker.IsNewer(curV, new Version(6, 0, 0)), "update: newer detected");
Check(!UpdateChecker.IsNewer(curV, new Version(5, 2, 0)) && !UpdateChecker.IsNewer(curV, new Version(5, 1, 3)), "update: same or older is not an update");
Check(UpdateChecker.IsNewer(new Version(5, 2), new Version(5, 2, 1)) && !UpdateChecker.IsNewer(new Version(5, 2), new Version(5, 2, 0)), "update: 2-part assembly version compares correctly");
string Rel(string tag, string extra = "") => "{\"tag_name\":\"" + tag + "\",\"html_url\":\"https://github.com/brunosiqp/CleanerPro/releases/tag/" + tag + "\",\"body\":\"notas\"" + extra + "}";
var up = UpdateChecker.FromJson(Rel("v5.3.0"), curV);
Check(up is { Tag: "v5.3.0", Notes: "notas" } && up.Version == new Version(5, 3, 0) && up.PageUrl.EndsWith("/tag/v5.3.0"), "update: newer release parsed");
Check(UpdateChecker.FromJson(Rel("v5.2.0"), curV) is null, "update: same version -> no update");
Check(UpdateChecker.FromJson(Rel("v5.3.0", ",\"draft\":true"), curV) is null && UpdateChecker.FromJson(Rel("v5.3.0", ",\"prerelease\":true"), curV) is null, "update: drafts and pre-releases ignored");
Check(UpdateChecker.FromJson("{\"tag_name\":\"v9.0.0\",\"html_url\":\"https://evil.example/x\"}", curV)?.PageUrl == UpdateChecker.ReleasesPageUrl, "update: foreign link replaced by the releases page");
Check(UpdateChecker.FromJson("not json", curV) is null && UpdateChecker.FromJson("[]", curV) is null && UpdateChecker.FromJson("{}", curV) is null, "update: bad json is harmless");
var fake = new FakeHttp(System.Net.HttpStatusCode.OK, Rel("v5.3.0"));
Check((await UpdateChecker.CheckAsync(curV, default, fake))?.Tag == "v5.3.0" && fake.LastUrl == UpdateChecker.LatestApiUrl && fake.UserAgent.StartsWith("CleanerPro/5.2.0"), "update: CheckAsync calls the latest-release API with a User-Agent");
Check(await UpdateChecker.CheckAsync(curV, default, new FakeHttp(System.Net.HttpStatusCode.Forbidden, "{}")) is null, "update: API limit (403) -> no update, no crash");
Check(await UpdateChecker.CheckAsync(curV, default, new FakeHttp(null, "")) is null, "update: no internet -> no update, no crash");

// Sobras em qualquer disco (um "disco" simulado dentro da pasta de teste)
var vroot = Path.Combine(baseDir, "disco") + Path.DirectorySeparatorChar;
string Mk(string relative, int ageDays)
{
    var file = Path.Combine([vroot, .. relative.Split('/')]);
    Directory.CreateDirectory(Path.GetDirectoryName(file)!);
    File.WriteAllText(file, "x");
    File.SetCreationTimeUtc(file, DateTime.UtcNow.AddDays(-ageDays));
    File.SetLastWriteTimeUtc(file, DateTime.UtcNow.AddDays(-ageDays));
    return file;
}
var oldTemp = Mk("Temp/velho.tmp", 30); var newTemp = Mk("Temp/novo.tmp", 1);
var oldSys = Mk("Windows.old/Windows/sistema.dll", 30); var oldDoc = Mk("Windows.old/Users/ana/Documents/tese.docx", 300);
var chk = Mk("found.000/FILE0000.CHK", 30); var notChk = Mk("found.fotos/foto.jpg", 300);
var otherTemp = Mk("Windows/Temp/a.tmp", 30); var sys32 = Mk("Windows/System32/kernel.dll", 300);
var userTemp = Mk("Users/ana/AppData/Local/Temp/b.tmp", 30); var userDoc = Mk("Users/ana/Documents/c.docx", 300);
var fakeVol = new DiskVolume(vroot, "Dados", 100, 50, VolumeKind.Fixed);
SweepStats Sweep(Func<DiskVolume, IEnumerable<string>> f, int days, bool dry) =>
    new VolumeFolderTarget(f) { MinimumAge = TimeSpan.FromDays(days), Volumes = _ => [fakeVol] }
        .Execute(new CleanupContext { Options = new CleanupOptions(), Log = log, DryRun = dry }, default);

Check(Sweep(DiskLeftovers.RootTemp, 7, true).Files == 1 && File.Exists(oldTemp), "disks: root Temp analysis finds only old files and deletes nothing");
Sweep(DiskLeftovers.RootTemp, 7, false);
Check(!File.Exists(oldTemp) && File.Exists(newTemp), "disks: root Temp removes old files, keeps recent ones");
Sweep(DiskLeftovers.WindowsLeftovers, 10, false);
Check(!File.Exists(oldSys) && !File.Exists(chk), "disks: Windows.old system files and chkdsk fragments removed");
Check(File.Exists(oldDoc), "disks: documents inside Windows.old\\Users are never touched");
Check(File.Exists(notChk), "disks: a user folder named found.* is not mistaken for chkdsk");
Sweep(DiskLeftovers.OtherWindows, 7, false);
Check(!File.Exists(otherTemp) && !File.Exists(userTemp), "disks: temp files of another Windows removed");
Check(File.Exists(sys32) && File.Exists(userDoc), "disks: system files and documents of another Windows preserved");
Check(!DiskLeftovers.OtherWindows(fakeVol with { Kind = VolumeKind.System }).Any(), "disks: the running Windows is never treated as 'another' one");
if (canLink)
{
    Directory.CreateSymbolicLink(Path.Combine(vroot, "tmp"), outside);
    Check(!DiskLeftovers.RootTemp(fakeVol).Any(p => p.EndsWith("tmp", StringComparison.Ordinal)), "disks: a link named tmp is not followed");
}

var fakeEnv = new Dictionary<string, string> { ["PIP_CACHE_DIR"] = Path.Combine(baseDir, "pip"), ["NUGET_HTTP_CACHE_PATH"] = Path.Combine(baseDir, "fotos"), ["npm_config_cache"] = "relativo" };
var relocated = CategoryCatalog.RelocatedDevCaches(n => fakeEnv.GetValueOrDefault(n)).ToList();
Check(relocated.Count == 3 && relocated.All(p => p.StartsWith(fakeEnv["PIP_CACHE_DIR"] + Path.DirectorySeparatorChar)), "disks: moved dev caches only use known subfolders and cache-named paths");

var catalog = CategoryCatalog.Build();
Check(new[] { "disk_temp", "other_windows", "windows_leftovers" }.All(id => catalog.Single(c => c.Id == id) is { Risk: RiskLevel.Advanced, Preset: PresetLevel.Manual }), "disks: new risky categories are never pre-selected");
Check(new[] { "epic", "battlenet", "ea", "gog", "ubisoft" }.All(id => catalog.Any(c => c.Id == id)), "disks: game store categories in catalog");
Check(catalog.Select(c => c.Id).Distinct().Count() == catalog.Count, $"disks: category ids are unique ({catalog.Count})");

// Logs do IIS nunca são apagados, mesmo dentro de uma pasta que o app limpa
var iisRoot = Path.Combine(baseDir, "iis");
string Old(params string[] parts)
{
    var file = Path.Combine([iisRoot, .. parts]);
    Directory.CreateDirectory(Path.GetDirectoryName(file)!);
    File.WriteAllText(file, "x");
    File.SetCreationTimeUtc(file, DateTime.UtcNow.AddDays(-90));
    File.SetLastWriteTimeUtc(file, DateTime.UtcNow.AddDays(-90));
    return file;
}
string[] iisFiles =
[
    Old("inetpub", "logs", "LogFiles", "W3SVC1", "u_ex260901.log"), Old("W3SVC2", "qualquer.txt"),
    Old("HTTPERR", "httperr1.log"), Old("FailedReqLogFiles", "fr000001.xml"), Old("solto", "u_ex26090114_x.log")
];
var junk = Old("solto", "lixo.tmp");
new FolderTarget(iisRoot).Execute(new CleanupContext { Options = new CleanupOptions { AllUsers = false }, Log = log }, default);
Check(iisFiles.All(File.Exists), "iis: IIS and HTTP.sys logs are preserved");
Check(!File.Exists(junk), "iis: other files beside them are still cleaned");
new FolderTarget(Path.Combine(iisRoot, "inetpub", "logs")).Execute(new CleanupContext { Options = new CleanupOptions { AllUsers = false }, Log = log }, default);
Check(File.Exists(iisFiles[0]), "iis: pointing a target straight at the IIS folder deletes nothing");

// Categoria "Logs do IIS": apaga só logs com mais de 14 dias
var siteDir = Path.Combine(iisRoot, "inetpub", "logs", "LogFiles", "W3SVC9");
var old15 = Old("inetpub", "logs", "LogFiles", "W3SVC9", "u_ex260101.log");
var young = Old("inetpub", "logs", "LogFiles", "W3SVC9", "u_ex260102.log");
File.SetCreationTimeUtc(young, DateTime.UtcNow.AddDays(-13)); File.SetLastWriteTimeUtc(young, DateTime.UtcNow.AddDays(-13));
var stranger = Old("inetpub", "logs", "LogFiles", "W3SVC9", "anotacoes.txt");
var iisTarget = new IisLogTarget { Folders = _ => [Path.Combine(iisRoot, "inetpub", "logs", "LogFiles")] };
var iisScan = iisTarget.Execute(new CleanupContext { Options = new CleanupOptions(), Log = log, DryRun = true }, default);
Check(iisScan.Files == 2 && File.Exists(old15), $"iis: analysis counts only old logs and deletes nothing ({iisScan.Files})");
iisTarget.Execute(new CleanupContext { Options = new CleanupOptions(), Log = log }, default);
Check(!File.Exists(old15) && File.Exists(young), "iis: logs older than 14 days removed, newer kept");
Check(File.Exists(stranger) && Directory.Exists(siteDir), "iis: other files and site folders are kept");
var configured = IisLogs.ConfiguredDirectories("<configuration><system.applicationHost><sites><siteDefaults><logFile directory=\"" +
    Path.Combine(baseDir, "meuslogs") + "\"/></siteDefaults><site><logFile directory=\"\\\\servidor\\logs\"/></site></sites></system.applicationHost></configuration>");
Check(configured.Count == 1 && configured[0].EndsWith("meuslogs"), "iis: custom log folder read from config, network shares ignored");
Check(IisLogs.ConfiguredDirectories("nada").Count == 0, "iis: bad config is harmless");
Check(CategoryCatalog.Build().Single(c => c.Id == "iis_logs") is { Preset: PresetLevel.Complete, Risk: RiskLevel.Moderate }, "iis: category runs in Complete mode, not in Quick");

// Programa Steam: só cache e logs, e só onde existe steam.exe
var steamDir = Path.Combine(baseDir, "SteamClient");
foreach (var d in new[] { @"appcache/httpcache", "logs", "dumps", "depotcache", "userdata", "config" })
    Directory.CreateDirectory(Path.Combine(steamDir, d));
Check(!DiskLeftovers.SteamClientFolders(steamDir).Any(), "apps: folder without steam.exe is ignored");
File.WriteAllText(Path.Combine(steamDir, "steam.exe"), "x");
var steamFolders = DiskLeftovers.SteamClientFolders(steamDir).Select(Path.GetFileName).ToList();
Check(steamFolders.Count == 3 && !steamFolders.Any(n => n is "depotcache" or "userdata" or "config"), "apps: Steam keeps games, saves, config and manifests");
var apps = CategoryCatalog.Build();
Check(new[] { "riot", "roblox", "minecraft", "zoom", "cursor", "postman", "adobe_media" }.All(id => apps.Any(c => c.Id == id)), "apps: new app categories in catalog");
Check(apps.Single(c => c.Id == "adobe_media") is { Risk: RiskLevel.Advanced, Preset: PresetLevel.Manual }, "apps: Adobe media cache is never pre-selected");
Check(apps.Select(c => c.Id).Distinct().Count() == apps.Count, $"apps: category ids are unique ({apps.Count})");

// Bonnie Browser: só as pastas de cache conhecidas, nos lugares conhecidos (árvore simulada de %APPDATA%\Bonnie)
var bonnieUser = Path.Combine(baseDir, "bonnieuser");
var bonnie = Path.Combine(bonnieUser, "AppData", "Roaming", "Bonnie");
string B(string relative)
{
    var file = Path.Combine([bonnie, .. relative.Split('/')]);
    Directory.CreateDirectory(Path.GetDirectoryName(file)!);
    File.WriteAllText(file, "x");
    return file;
}
string[] bonnieCacheNames = ["Cache", "Code Cache", "GPUCache", "DawnGraphiteCache", "DawnWebGPUCache", "GrShaderCache", "GraphiteDawnCache", "ShaderCache"];
string[] bonnieWorkerCaches = ["Service Worker/CacheStorage", "Service Worker/ScriptCache"];
string[] bonnieSessions = ["Partitions/persist-profile-default", "Profiles/trabalho", "Profiles/trabalho/Partitions/persist-profile-trabalho", "UserProfiles/u1/Session"];
var bonnieExpected = new List<string>();
var bonnieJunk = new List<string>();
foreach (var name in bonnieCacheNames)
{
    bonnieJunk.Add(B(name + "/Cache_Data/f_000001"));
    bonnieExpected.Add(name);
}
foreach (var session in bonnieSessions)
    foreach (var name in bonnieCacheNames.Concat(bonnieWorkerCaches))
    {
        bonnieJunk.Add(B($"{session}/{name}/sub/data_1"));
        bonnieExpected.Add($"{session}/{name}");
    }
string[] bonnieKept =
[
    // Dados da pessoa, na raiz e dentro de cada sessão
    B("vault.json"), B("vault/keys.bin"), B("history.db"), B("history.db-wal"), B("session.json"), B("profiles.json"),
    B("Preferences"), B("Local State"), B("Network/Cookies"), B("Local Storage/leveldb/000003.log"),
    B("IndexedDB/https_exemplo_0.indexeddb.leveldb/000004.ldb"), B("Session Storage/000003.log"),
    B("platform/agent.db"), B("extensions/abc/manifest.json"),
    B("Partitions/persist-profile-default/Network/Cookies"), B("Partitions/persist-profile-default/Local Storage/leveldb/1.log"),
    B("Partitions/persist-profile-default/IndexedDB/x/1.ldb"), B("Partitions/persist-profile-default/Service Worker/Database/000003.log"),
    B("Profiles/trabalho/vault.json"), B("Profiles/trabalho/history.db"), B("Profiles/trabalho/session.json"),
    B("Profiles/trabalho/Partitions/persist-profile-trabalho/Network/Cookies"),
    B("UserProfiles/u1/vault.json"), B("UserProfiles/u1/data.db"), B("UserProfiles/u1/session.json"),
    B("UserProfiles/u1/Session/Network/Cookies"), B("UserProfiles/u1/Session/Local Storage/leveldb/1.log"),
    B("UserProfiles/u1/Session/Service Worker/Database/000003.log"),
    // Pastas com nome de cache fora dos lugares conhecidos não entram
    B("platform/Cache/guardado.bin"), B("extensions/Cache/guardado.bin"), B("vault/Cache/guardado.bin"),
    B("UserProfiles/u1/Cache/guardado.bin"), B("UserProfiles/u1/platform/Code Cache/guardado.bin"),
    B("Service Worker/CacheStorage/guardado.bin"), B("Partitions/persist-profile-default/Sessions/Cache/guardado.bin"),
    B("Profiles/trabalho/extensions/GPUCache/guardado.bin"), B("Outra/Partitions/p/Cache/guardado.bin")
];
string BonnieRel(string path) => Path.GetRelativePath(bonnie, path).Replace('\\', '/');
var bonnieFound = BonnieBrowser.CacheFolders(bonnie).Select(BonnieRel).OrderBy(p => p, StringComparer.Ordinal).ToList();
var bonnieWanted = bonnieExpected.OrderBy(p => p, StringComparer.Ordinal).ToList();
Check(bonnieFound.SequenceEqual(bonnieWanted),
    $"bonnie: exactly the known cache folders are selected ({bonnieFound.Count} of {bonnieWanted.Count}; extra: {string.Join(" | ", bonnieFound.Except(bonnieWanted))}; missing: {string.Join(" | ", bonnieWanted.Except(bonnieFound))})");
Check(bonnieFound.Count == 8 + 4 * 10, $"bonnie: 8 caches at the root and 10 in each of the 4 sessions ({bonnieFound.Count})");
Check(!BonnieBrowser.CacheFolders(Path.Combine(baseDir, "sem-bonnie")).Any(), "bonnie: no data folder = nothing selected");
using (PathUtil.UseProfile(new UserProfileInfo("bonnieuser", bonnieUser, IsCurrent: false)))
    Check(PathUtil.Expand(BonnieBrowser.DataRoot).Replace('\\', Path.DirectorySeparatorChar) == bonnie, "bonnie: data root is %APPDATA%\\Bonnie of each account");

// A varredura usa a pasta simulada diretamente (nunca a conta real de quem roda os testes).
var bonnieTarget = new FolderTarget(() => BonnieBrowser.CacheFolders(bonnie));
var bonnieOptions = new CleanupOptions { AllUsers = false, SkipRecentFiles = false };
var bonnieScan = bonnieTarget.Execute(new CleanupContext { Options = bonnieOptions, Log = log, DryRun = true }, default);
Check(bonnieScan.Files == bonnieJunk.Count && bonnieJunk.All(File.Exists), $"bonnie: analysis counts only cache files and deletes nothing ({bonnieScan.Files} of {bonnieJunk.Count})");
bonnieTarget.Execute(new CleanupContext { Options = bonnieOptions, Log = log }, default);
Check(bonnieJunk.All(f => !File.Exists(f)), "bonnie: cache files removed in every profile and partition");
Check(bonnieKept.All(File.Exists), $"bonnie: vault, databases, session, cookies, storage, platform and extensions survive ({bonnieKept.Count(File.Exists)} of {bonnieKept.Length})");
Check(bonnieExpected.All(d => Directory.Exists(Path.Combine([bonnie, .. d.Split('/')]))), "bonnie: the cache folders themselves are kept");
if (canLink)
{
    // Um link chamado como uma partição, apontando para uma pasta de fora que tem uma subpasta "Cache".
    Directory.CreateDirectory(Path.Combine(outside, "Cache"));
    Directory.CreateSymbolicLink(Path.Combine(bonnie, "Partitions", "atalho"), outside);
    Directory.Delete(Path.Combine(bonnie, "Profiles", "trabalho", "Cache"), true);
    Directory.CreateSymbolicLink(Path.Combine(bonnie, "Profiles", "trabalho", "Cache"), outside);
    var linked = BonnieBrowser.CacheFolders(bonnie).Select(BonnieRel).ToList();
    Check(linked.Count == bonnieWanted.Count - 1 && !linked.Any(p => p.StartsWith("Partitions/atalho", StringComparison.Ordinal)) && !linked.Contains("Profiles/trabalho/Cache"),
        "bonnie: links inside the data folder are never followed");
}
var bonnieCategory = CategoryCatalog.Build().Single(c => c.Id == "bonnie");
Check(bonnieCategory is { Group: CategoryGroup.Browsers, Preset: PresetLevel.Quick, Risk: RiskLevel.Safe, Name: "Bonnie Browser" }
    && bonnieCategory.LockingProcesses.SequenceEqual(["Bonnie"]), "bonnie: listed with the other browsers, warns when Bonnie is open");
var chromeCategory = CategoryCatalog.Build().Single(c => c.Id == "chrome");
Check(bonnieCategory.Preset == chromeCategory.Preset && bonnieCategory.Risk == chromeCategory.Risk && bonnieCategory.Group == chromeCategory.Group,
    "bonnie: same mode, risk and group as Chrome");

// ── 5.7: sinais de vida durante a limpeza ──
{
    // Várias pastas na mesma categoria: a barra anda por pasta e nunca volta.
    var many = Path.Combine(baseDir, "progresso");
    var roots = Enumerable.Range(1, 4).Select(i => Path.Combine(many, $"conta{i}")).ToList();
    foreach (var r in roots) { Directory.CreateDirectory(r); File.WriteAllText(Path.Combine(r, "x.tmp"), "x"); }
    var steps = new List<(double F, string M)>();
    var seen = new List<string>();
    var ctx = new CleanupContext { Options = new CleanupOptions(), Log = log, DryRun = true, ReportStep = (f, m) => steps.Add((f, m)), ReportPath = seen.Add };
    new FolderTarget(roots.ToArray()).Execute(ctx, default);
    Check(steps.Count == 4 && steps[0].M == "pasta 1 de 4" && steps[3].M == "pasta 4 de 4", $"progress: one step per folder ({string.Join(" | ", steps.Select(s => s.M))})");
    Check(steps.Zip(steps.Skip(1)).All(p => p.Second.F > p.First.F) && steps.All(s => s.F is >= 0 and < 1), "progress: fractions only go up, inside 0..1");
    Check(seen.Any(p => p.EndsWith("x.tmp", StringComparison.OrdinalIgnoreCase)) && seen.Any(p => p.EndsWith("conta1", StringComparison.OrdinalIgnoreCase)),
        "progress: folders and files are reported while working");

    // Dois alvos na mesma categoria: cada um fica com a sua metade.
    var mapped = new List<double>();
    var baseCtx = new CleanupContext { Options = new CleanupOptions(), Log = log, ReportStep = (f, _) => mapped.Add(f) };
    CleanupEngine.ForTarget(baseCtx, 0, 2).ReportStep!(0.5, "");
    CleanupEngine.ForTarget(baseCtx, 1, 2).ReportStep!(0.0, "");
    CleanupEngine.ForTarget(baseCtx, 1, 2).ReportStep!(2.0, "");
    Check(mapped.SequenceEqual([0.25, 0.5, 1.0]), $"progress: each target gets its share of the category ({string.Join(", ", mapped)})");
    Check(ReferenceEquals(CleanupEngine.ForTarget(baseCtx, 0, 1), baseCtx), "progress: a single target reports as is");

    // Arquivos recentes também contam como atividade (antes a tela ficava parada numa pasta só de recentes).
    var fresh = Path.Combine(baseDir, "recentes"); Directory.CreateDirectory(fresh);
    File.WriteAllText(Path.Combine(fresh, "novo.tmp"), "x");
    var freshSeen = new List<string>();
    new FolderTarget(fresh) { UseRecentFilter = true }.Execute(
        new CleanupContext { Options = new CleanupOptions { SkipRecentFiles = true }, Log = log, DryRun = true, ReportPath = freshSeen.Add }, default);
    Check(freshSeen.Any(p => p.EndsWith("novo.tmp", StringComparison.OrdinalIgnoreCase)), "progress: skipped recent files still show activity");

    // Pastas vazias só no arquivo de log, não na tela.
    var quietLog = new AppLogger(Path.Combine(baseDir, "logs_detalhe"));
    var shown = new List<string>();
    quietLog.EntryAdded += e => shown.Add(e.Message);
    var empty = Path.Combine(baseDir, "vazia"); Directory.CreateDirectory(empty);
    var full = Path.Combine(baseDir, "cheia"); Directory.CreateDirectory(full);
    File.WriteAllText(Path.Combine(full, "velho.tmp"), new string('x', 100));
    new FolderTarget(empty, full).Execute(new CleanupContext { Options = new CleanupOptions { SkipRecentFiles = false }, Log = quietLog }, default);
    var fileText = File.ReadAllText(quietLog.FilePath);
    Check(!shown.Any(m => m.Contains("vazia")) && shown.Any(m => m.Contains("cheia")), "log: empty folders stay off the screen, folders with something freed are shown");
    Check(fileText.Contains("vazia") && fileText.Contains("cheia"), "log: the file still lists every folder");

    // Engine: avisa quando está medindo o resultado, e etapas lentas trazem o motivo.
    var engine = new CleanupEngine(log);
    var reports = new List<EngineProgress>();
    var sync = new SyncProgress<EngineProgress>(reports.Add);
    var cat = new CleanupCategory { Id = "t", Name = "Teste", Description = "", Glyph = "", Group = CategoryGroup.System, Targets = [new FolderTarget(roots.ToArray())], ExpectedDuration = "demora" };
    engine.CleanAsync([cat], new CleanupOptions(), sync, default).GetAwaiter().GetResult();
    Check(reports.Any(r => r.Stage == EngineStage.CategoryStarted && r.Hint == "demora"), "engine: a slow category carries its expected duration");
    Check(reports.Count(r => r.Stage == EngineStage.CategoryStep) == 4, "engine: steps inside the category reach the screen");
    Check(reports.Last().Stage == EngineStage.Finishing, "engine: the last thing reported is the final measuring, not a silent wait");

    var cat57 = CategoryCatalog.Build();
    Check(cat57.Single(c => c.Id == "dism").ExpectedDuration is { } d1 && d1.Contains("20 minutos") && cat57.Single(c => c.Id == "dism").Note is null,
        "catalog: DISM warns how long it takes (once, not twice)");
    Check(cat57.Where(c => c.RequiredStoppedServices.Count > 0).All(c => c.ExpectedDuration is not null), "catalog: categories that stop services say so");
    Check(ServiceManager.DisplayName("wuauserv").Contains("Windows Update") && ServiceManager.DisplayName("xyz") == "xyz", "services get readable names");
    Check(Durations.Short(TimeSpan.FromSeconds(8)) == "8 s" && Durations.Short(TimeSpan.FromSeconds(125)) == "2 min 05 s"
        && Durations.Short(TimeSpan.FromMinutes(63)) == "1 h 03 min", "durations read naturally");
}

Directory.Delete(baseDir, true);
Console.WriteLine(fail == 0 ? "\nALL TESTS PASSED" : $"\n{fail} FAILED");
return fail;

/// <summary>IProgress síncrono: o Progress&lt;T&gt; do .NET entrega depois, em outra thread.</summary>
sealed class SyncProgress<T>(Action<T> onReport) : IProgress<T>
{
    public void Report(T value) => onReport(value);
}

sealed class FakeHttp(System.Net.HttpStatusCode? code, string body) : HttpMessageHandler
{
    public string LastUrl = ""; public string UserAgent = "";
    protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage r, CancellationToken ct)
    {
        LastUrl = r.RequestUri!.ToString(); UserAgent = r.Headers.UserAgent.ToString();
        if (code is null) throw new HttpRequestException("offline");
        return Task.FromResult(new HttpResponseMessage(code.Value) { Content = new StringContent(body) });
    }
}
