using System.IO.Enumeration;
using System.Security;

namespace CleanerPro.Core;

public sealed record SweepSettings(string[]? Patterns, bool Recursive, DateTime? CutoffUtc)
{
    /// <summary>Só arquivos de log do IIS; nenhuma pasta é removida. Fora deste modo eles são intocáveis.</summary>
    public bool OnlyIisLogs { get; init; }
}

/// <summary>
/// Percorre uma pasta removendo (ou apenas medindo, em modo análise) o seu conteúdo.
/// - Nunca segue junções/links simbólicos: remove apenas o link, nunca o destino.
/// - Mantém a pasta raiz.
/// - Respeita filtro de idade e arquivos em uso.
/// </summary>
internal static class FileSweeper
{
    private static readonly EnumerationOptions Enumeration = new()
    {
        IgnoreInaccessible = true,
        AttributesToSkip = 0,
        RecurseSubdirectories = false,
        ReturnSpecialDirectories = false
    };

    public static void Sweep(string root, SweepSettings settings, CleanupContext ctx, SweepStats stats, CancellationToken ct)
    {
        if (!settings.OnlyIisLogs && IisLogs.IsInsideIisFolder(root)) return;
        SweepDirectory(new DirectoryInfo(root), settings, ctx, stats, ct);
    }

    private static void SweepDirectory(DirectoryInfo dir, SweepSettings s, CleanupContext ctx, SweepStats stats, CancellationToken ct)
    {
        // Listar uma pasta com centenas de milhares de arquivos leva tempo: a tela mostra qual é, em vez de
        // continuar no último arquivo e parecer travada.
        ctx.ReportPath?.Invoke(dir.FullName);

        List<FileSystemInfo> entries;
        try
        {
            entries = dir.EnumerateFileSystemInfos("*", Enumeration).ToList();
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or SecurityException)
        {
            stats.Denied++;
            return;
        }

        foreach (var entry in entries)
        {
            ct.ThrowIfCancellationRequested();

            if (entry is DirectoryInfo sub)
            {
                if (!s.Recursive) continue;
                if (!s.OnlyIisLogs && IisLogs.IsProtectedFolderName(sub.Name)) continue;

                if (PathUtil.IsReparsePoint(sub))
                {
                    if (s.OnlyIisLogs) continue;

                    // Junção/link: remove só o link (nunca percorre o destino).
                    if (!ctx.DryRun && s.Patterns is null && !IsRecent(sub, s.CutoffUtc))
                        TryDeleteDirectory(sub, stats);
                    continue;
                }

                SweepDirectory(sub, s, ctx, stats, ct);

                if (!ctx.DryRun && !s.OnlyIisLogs && s.Patterns is null && !IsRecent(sub, s.CutoffUtc))
                    TryDeleteDirectory(sub, stats);
            }
            else if (entry is FileInfo file)
            {
                if (s.Patterns is not null && !Matches(file.Name, s.Patterns)) continue;
                ProcessFile(file, s, ctx, stats);
            }
        }
    }

    internal static void ProcessFile(FileInfo file, SweepSettings s, CleanupContext ctx, SweepStats stats)
    {
        // Categoria do IIS: só logs. Demais categorias: nunca logs do IIS.
        if (IisLogs.IsProtectedFile(file.Name) != s.OnlyIisLogs) return;

        // Avisado antes do filtro de idade: uma pasta só com arquivos recentes também é trabalho em andamento.
        ctx.ReportPath?.Invoke(file.FullName);

        if (IsRecent(file, s.CutoffUtc))
        {
            stats.SkippedRecent++;
            return;
        }

        long length;
        try { length = file.Length; }
        catch { length = 0; }

        if (ctx.DryRun)
        {
            stats.Files++;
            stats.Bytes += length;
            return;
        }

        try
        {
            if ((file.Attributes & (FileAttributes.ReadOnly | FileAttributes.System | FileAttributes.Hidden)) != 0)
                file.Attributes = FileAttributes.Normal;
            file.Delete();
            stats.Files++;
            stats.Bytes += length;
        }
        catch (IOException) { stats.Locked++; }
        catch (UnauthorizedAccessException) { stats.Denied++; }
        catch (SecurityException) { stats.Denied++; }
    }

    private static void TryDeleteDirectory(DirectoryInfo dir, SweepStats stats)
    {
        try
        {
            // recursive:false => só apaga se estiver vazia (ou se for um link).
            dir.Delete(false);
            stats.Folders++;
        }
        catch { /* não vazia, em uso ou sem permissão */ }
    }

    private static bool IsRecent(FileSystemInfo info, DateTime? cutoffUtc)
    {
        if (cutoffUtc is null) return false;
        try
        {
            // Pastas: só a data de criação conta (apagar o conteúdo altera a data de modificação).
            if (info is DirectoryInfo) return info.CreationTimeUtc > cutoffUtc.Value;
            var last = info.LastWriteTimeUtc > info.CreationTimeUtc ? info.LastWriteTimeUtc : info.CreationTimeUtc;
            return last > cutoffUtc.Value;
        }
        catch { return true; }
    }

    private static bool Matches(string name, string[] patterns)
    {
        foreach (var p in patterns)
            if (FileSystemName.MatchesSimpleExpression(p, name, ignoreCase: true)) return true;
        return false;
    }
}
