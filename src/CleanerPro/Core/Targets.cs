using System.Diagnostics;
using System.Globalization;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.RegularExpressions;

namespace CleanerPro.Core;

public interface ICleanupTarget
{
    /// <summary>Em <see cref="CleanupContext.DryRun"/> apenas mede; caso contrário remove.</summary>
    SweepStats Execute(CleanupContext ctx, CancellationToken ct);
}

/// <summary>Limpa o conteúdo de uma ou mais pastas (a pasta em si é preservada).</summary>
public sealed class FolderTarget : ICleanupTarget
{
    private readonly Func<IEnumerable<string>> _roots;

    public FolderTarget(Func<IEnumerable<string>> roots) => _roots = roots;
    public FolderTarget(params string[] roots) : this(() => roots) { }

    /// <summary>Filtros de nome (ex.: "*.dmp"). Nulo = todos os arquivos e subpastas.</summary>
    public string[]? Patterns { get; init; }
    public bool Recursive { get; init; } = true;
    /// <summary>Aplica a opção do usuário "preservar arquivos recentes".</summary>
    public bool UseRecentFilter { get; init; }
    /// <summary>Idade mínima fixa (ex.: logs com mais de 7 dias).</summary>
    public TimeSpan? MinimumAge { get; init; }

    public SweepStats Execute(CleanupContext ctx, CancellationToken ct)
    {
        var stats = new SweepStats();

        TimeSpan? age = MinimumAge;
        if (UseRecentFilter && ctx.Options.SkipRecentFiles && (age is null || ctx.Options.RecentThreshold > age))
            age = ctx.Options.RecentThreshold;

        var settings = new SweepSettings(Patterns, Recursive, age is null ? null : DateTime.UtcNow - age.Value);

        // Resolve os caminhos para cada conta (atual, ou todas se a opção estiver ativa).
        var roots = new List<string>();
        foreach (var profile in PathUtil.Profiles(ctx.Options.AllUsers))
        {
            try
            {
                using (PathUtil.UseProfile(profile))
                    roots.AddRange(_roots().Select(PathUtil.Expand));
            }
            catch (Exception ex)
            {
                ctx.Log.Warning($"Falha ao resolver caminhos de {profile.Name}: {ex.Message}");
            }
        }

        SweepRoots.Run(roots, settings, ctx, stats, ct);
        return stats;
    }
}

/// <summary>Varre uma lista de pastas raiz com todas as proteções (disco selecionado, links, SafetyGuard).</summary>
internal static class SweepRoots
{
    public static void Run(IEnumerable<string> roots, SweepSettings settings, CleanupContext ctx, SweepStats stats, CancellationToken ct)
    {
        var list = PathUtil.DistinctExistingDirectories(roots).ToList();
        for (int i = 0; i < list.Count; i++)
        {
            var root = list[i];
            ct.ThrowIfCancellationRequested();

            // Com "todos os usuários" num servidor a mesma categoria passa por centenas de pastas: a barra anda
            // por pasta, em vez de ficar parada até a categoria inteira acabar.
            if (list.Count > 1) ctx.ReportStep?.Invoke((double)i / list.Count, $"pasta {i + 1} de {list.Count}");
            ctx.ReportPath?.Invoke(root);

            // Disco desmarcado pelo usuário: nada nele é analisado nem removido.
            if (!ctx.Options.IncludesPath(root)) continue;

            var effective = root;
            var info = new DirectoryInfo(root);
            if (PathUtil.IsReparsePoint(info))
            {
                // Pasta raiz é um link (ex.: TEMP em outro disco): valida o destino real.
                try { effective = info.ResolveLinkTarget(true)?.FullName ?? root; }
                catch { continue; }
                if (!ctx.Options.IncludesPath(effective)) continue;
            }

            if (!SafetyGuard.IsAllowedRoot(root) || !SafetyGuard.IsAllowedRoot(effective))
            {
                ctx.Log.Warning($"Caminho protegido ignorado: {root}");
                continue;
            }

            var before = stats.Bytes;
            FileSweeper.Sweep(effective, settings, ctx, stats, ct);
            if (!ctx.DryRun)
            {
                // Pastas vazias vão só para o arquivo de log: num servidor com muitas contas elas eram milhares
                // de linhas na tela, e a lista de atividade deixava a janela lenta.
                var freed = stats.Bytes - before;
                var line = $"Processado: {root} ({ByteFormat.Format(freed)})";
                if (freed > 0) ctx.Log.Info(line); else ctx.Log.Detail(line);
            }
        }
    }
}

/// <summary>
/// Limpa pastas que existem em cada disco selecionado (ex.: bibliotecas de jogos). A função recebe o volume
/// e devolve as pastas dele; a pasta em si é preservada, como no <see cref="FolderTarget"/>.
/// </summary>
public sealed class VolumeFolderTarget(Func<DiskVolume, IEnumerable<string>> foldersOf) : ICleanupTarget
{
    /// <summary>Idade mínima fixa (ex.: só o que está parado há mais de 7 dias).</summary>
    public TimeSpan? MinimumAge { get; init; }

    /// <summary>Origem dos volumes; trocada apenas nos testes.</summary>
    internal Func<CleanupOptions, IReadOnlyList<DiskVolume>> Volumes { get; init; } = VolumeCatalog.Selected;

    public SweepStats Execute(CleanupContext ctx, CancellationToken ct)
    {
        var stats = new SweepStats();
        var settings = new SweepSettings(null, true, MinimumAge is null ? null : DateTime.UtcNow - MinimumAge.Value);
        var roots = new List<string>();
        foreach (var volume in Volumes(ctx.Options))
        {
            try { roots.AddRange(foldersOf(volume)); }
            catch (Exception ex) { ctx.Log.Warning($"Falha ao listar pastas de {volume.Letter}: {ex.Message}"); }
        }
        SweepRoots.Run(roots, settings, ctx, stats, ct);
        return stats;
    }
}

/// <summary>Remove arquivos específicos (ex.: MEMORY.DMP).</summary>
public sealed class FileTarget(params string[] files) : ICleanupTarget
{
    public SweepStats Execute(CleanupContext ctx, CancellationToken ct)
    {
        var stats = new SweepStats();
        var settings = new SweepSettings(null, false, null);
        var paths = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var profile in PathUtil.Profiles(ctx.Options.AllUsers))
            using (PathUtil.UseProfile(profile))
                foreach (var raw in files) paths.Add(PathUtil.Expand(raw));

        foreach (var path in paths)
        {
            ct.ThrowIfCancellationRequested();
            if (!File.Exists(path) || !ctx.Options.IncludesPath(path)) continue;
            var dir = Path.GetDirectoryName(path);
            if (dir is null) continue;
            var before = stats.Bytes;
            FileSweeper.ProcessFile(new FileInfo(path), settings, ctx, stats);
            if (!ctx.DryRun)
            {
                if (stats.Bytes > before) ctx.Log.Info($"Processado: {path}");
                else ctx.Log.Detail($"Processado: {path} (nada removido)");
            }
        }
        return stats;
    }
}

/// <summary>
/// Esvazia a Lixeira: a da conta atual via API do Shell e, com "todos os usuários",
/// também as das demais contas (pastas X:\$Recycle.Bin\&lt;SID&gt; de cada disco).
/// </summary>
public sealed class RecycleBinTarget : ICleanupTarget
{
    public SweepStats Execute(CleanupContext ctx, CancellationToken ct)
    {
        var stats = new SweepStats();
        if (ctx.Options.SelectedDrives is null)
        {
            stats.Merge(CurrentUser(ctx, null)); // sem filtro: a API esvazia a Lixeira de todos os discos
        }
        else
        {
            foreach (var volume in VolumeCatalog.Selected(ctx.Options))
            {
                ct.ThrowIfCancellationRequested();
                stats.Merge(CurrentUser(ctx, volume.Root));
            }
        }
        if (ctx.Options.AllUsers) stats.Merge(OtherUsers(ctx, ct));
        return stats;
    }

    private static SweepStats CurrentUser(CleanupContext ctx, string? driveRoot)
    {
        var stats = new SweepStats();
        var where = driveRoot is null ? "" : $" em {driveRoot.TrimEnd('\\')}";
        var info = new Native.SHQUERYRBINFO { cbSize = Marshal.SizeOf<Native.SHQUERYRBINFO>() };
        if (Native.SHQueryRecycleBin(driveRoot, ref info) == 0)
        {
            stats.Bytes = info.i64Size;
            stats.Files = (int)Math.Min(int.MaxValue, info.i64NumItems);
        }

        if (ctx.DryRun || stats.Files == 0) return stats;

        var hr = Native.SHEmptyRecycleBin(IntPtr.Zero, driveRoot,
            Native.SHERB_NOCONFIRMATION | Native.SHERB_NOPROGRESSUI | Native.SHERB_NOSOUND);
        if (hr != 0 && hr != unchecked((int)0x8000FFFF))
        {
            ctx.Log.Warning($"Lixeira{where}: não foi possível esvaziar completamente (0x{hr:X8}).");
            return new SweepStats();
        }
        ctx.Log.Info($"Lixeira de {Environment.UserName}{where} esvaziada ({stats.Files} itens).");
        return stats;
    }

    private static SweepStats OtherUsers(CleanupContext ctx, CancellationToken ct)
    {
        var stats = new SweepStats();
        string? currentSid = null;
        try
        {
            if (OperatingSystem.IsWindows())
                currentSid = System.Security.Principal.WindowsIdentity.GetCurrent().User?.Value;
        }
        catch { /* ignorado */ }

        var names = PathUtil.OtherProfiles().Where(p => p.Sid is not null)
            .ToDictionary(p => p.Sid!, p => p.Name, StringComparer.OrdinalIgnoreCase);
        var settings = new SweepSettings(null, true, null);

        foreach (var drive in DriveInfo.GetDrives())
        {
            if (drive.DriveType is not (DriveType.Fixed or DriveType.Removable) || !drive.IsReady) continue;
            if (!ctx.Options.IncludesDrive(drive.Name)) continue;
            var bin = Path.Combine(drive.RootDirectory.FullName, "$Recycle.Bin");
            if (!Directory.Exists(bin)) continue;

            DirectoryInfo[] sidDirs;
            try { sidDirs = new DirectoryInfo(bin).GetDirectories("S-1-5-21-*"); }
            catch { stats.Denied++; continue; }

            foreach (var sidDir in sidDirs)
            {
                ct.ThrowIfCancellationRequested();
                if (string.Equals(sidDir.Name, currentSid, StringComparison.OrdinalIgnoreCase)) continue;
                if (PathUtil.IsReparsePoint(sidDir)) continue;

                var before = new SweepStats();
                before.Merge(stats);
                try
                {
                    // Só itens da Lixeira: $Rxxxx (conteúdo) e $Ixxxx (metadados). desktop.ini fica.
                    foreach (var entry in sidDir.EnumerateFileSystemInfos("$*"))
                    {
                        ct.ThrowIfCancellationRequested();
                        if (!entry.Name.StartsWith("$R", StringComparison.OrdinalIgnoreCase) &&
                            !entry.Name.StartsWith("$I", StringComparison.OrdinalIgnoreCase)) continue;

                        if (entry is FileInfo file)
                        {
                            FileSweeper.ProcessFile(file, settings, ctx, stats);
                        }
                        else if (entry is DirectoryInfo dir && !PathUtil.IsReparsePoint(dir))
                        {
                            FileSweeper.Sweep(dir.FullName, settings, ctx, stats, ct);
                            if (!ctx.DryRun)
                                try { dir.Delete(false); } catch { /* ainda há itens em uso */ }
                        }
                    }
                }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
                {
                    stats.Denied++;
                }

                if (!ctx.DryRun && stats.Bytes > before.Bytes)
                {
                    var who = names.GetValueOrDefault(sidDir.Name, sidDir.Name);
                    ctx.Log.Info($"Lixeira de {who} ({drive.Name.TrimEnd('\\')}) esvaziada ({ByteFormat.Format(stats.Bytes - before.Bytes)}).");
                }
            }
        }
        return stats;
    }
}

public sealed class DnsFlushTarget : ICleanupTarget
{
    public SweepStats Execute(CleanupContext ctx, CancellationToken ct)
    {
        if (ctx.DryRun) return new SweepStats();
        bool ok;
        try { ok = Native.DnsFlushResolverCache(); }
        catch { ok = false; }

        if (!ok)
            ok = ProcessRunner.Run("ipconfig.exe", "/flushdns", ctx.Log, TimeSpan.FromSeconds(30)) == 0;

        if (ok) ctx.Log.Info("Cache DNS limpo.");
        else ctx.Log.Warning("Não foi possível limpar o cache DNS.");
        return new SweepStats();
    }
}

/// <summary>DISM /StartComponentCleanup, com leitura do progresso em tempo real.</summary>
public sealed partial class DismTarget : ICleanupTarget
{
    public bool ResetBase { get; init; }

    [GeneratedRegex(@"(\d{1,3}(?:[.,]\d+)?)\s*%")]
    private static partial Regex PercentRegex();

    public SweepStats Execute(CleanupContext ctx, CancellationToken ct)
    {
        if (ctx.DryRun) return new SweepStats();

        var args = "/Online /Cleanup-Image /StartComponentCleanup" + (ResetBase ? " /ResetBase" : "") + " /English";
        ctx.Log.Info($"Executando DISM {args}");

        var psi = new ProcessStartInfo(Path.Combine(Environment.SystemDirectory, "Dism.exe"), args)
        {
            UseShellExecute = false,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            CreateNoWindow = true,
            StandardOutputEncoding = OemEncoding(),
            StandardErrorEncoding = OemEncoding()
        };

        using var process = Process.Start(psi);
        if (process is null)
        {
            ctx.Log.Error("Não foi possível iniciar o DISM.");
            return new SweepStats();
        }

        process.ErrorDataReceived += (_, e) => { if (!string.IsNullOrWhiteSpace(e.Data)) ctx.Log.Warning("DISM: " + e.Data.Trim()); };
        process.BeginErrorReadLine();

        // O DISM atualiza a barra de progresso com '\r', então lemos caractere a caractere.
        var reader = process.StandardOutput;
        var buffer = new char[512];
        var line = new StringBuilder();
        int read;
        while ((read = reader.Read(buffer, 0, buffer.Length)) > 0)
        {
            for (int i = 0; i < read; i++)
            {
                var ch = buffer[i];
                if (ch is '\r' or '\n')
                {
                    HandleLine(line.ToString(), ctx);
                    line.Clear();
                }
                else line.Append(ch);
            }
        }
        HandleLine(line.ToString(), ctx);
        process.WaitForExit();

        var code = process.ExitCode;
        if (code == 0) ctx.Log.Success("DISM concluído com sucesso.");
        else if (code == 3010) ctx.Log.Warning("DISM concluído. Reinicie o computador para finalizar.");
        else ctx.Log.Warning($"DISM finalizado com código {code}.");

        return new SweepStats();
    }

    private static void HandleLine(string raw, CleanupContext ctx)
    {
        var text = raw.Trim();
        if (text.Length == 0) return;

        var match = PercentRegex().Match(text);
        if (match.Success && (text.Contains('[') || text.Contains('=')))
        {
            if (double.TryParse(match.Groups[1].Value.Replace(',', '.'), NumberStyles.Float, CultureInfo.InvariantCulture, out var pct))
                ctx.ReportStep?.Invoke(Math.Clamp(pct / 100.0, 0, 1), $"{pct:0.0}%");
            return;
        }
        ctx.Log.Info("DISM: " + text);
    }

    private static Encoding OemEncoding()
    {
        try { return Encoding.GetEncoding(CultureInfo.CurrentCulture.TextInfo.OEMCodePage); }
        catch { return Encoding.UTF8; }
    }
}
