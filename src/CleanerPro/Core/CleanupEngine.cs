using System.Diagnostics;

namespace CleanerPro.Core;

public sealed class CleanupEngine(AppLogger log)
{
    internal const string ServiceHint = "O Windows pode levar até 45 segundos para parar ou religar cada serviço.";
    internal const string RestorePointHint = "Criar o ponto de restauração costuma levar de 1 a 5 minutos.";

    /// <summary>Recebe o caminho do arquivo ou pasta sendo processado (chamado em thread de fundo).</summary>
    public Action<string>? PathObserver { get; set; }

    /// <param name="step">Avanço dentro da categoria (0 a 1) e um texto curto, chamado em thread de fundo.</param>
    public Task<SweepStats> ScanAsync(CleanupCategory category, CleanupOptions options, CancellationToken ct,
        Action<double, string>? step = null) =>
        Task.Run(() =>
        {
            var total = new SweepStats();
            if (category.SizeUnknown || category.IsAction) return total;

            var ctx = new CleanupContext { Options = options, Log = log, DryRun = true, ReportPath = PathObserver, ReportStep = step };
            for (int t = 0; t < category.Targets.Count; t++)
            {
                ct.ThrowIfCancellationRequested();
                total.Merge(category.Targets[t].Execute(ForTarget(ctx, t, category.Targets.Count), ct));
            }
            return total;
        }, ct);

    /// <summary>
    /// Contexto de um alvo dentro da categoria: o avanço que ele informa (0 a 1) vira a sua fatia da categoria,
    /// para a barra nunca voltar quando a categoria tem mais de um alvo.
    /// </summary>
    internal static CleanupContext ForTarget(CleanupContext ctx, int index, int count)
    {
        if (count <= 1 || ctx.ReportStep is null) return ctx;
        var step = ctx.ReportStep;
        return new CleanupContext
        {
            Options = ctx.Options,
            Log = ctx.Log,
            DryRun = ctx.DryRun,
            ReportPath = ctx.ReportPath,
            ReportStep = (fraction, message) => step((index + Math.Clamp(fraction, 0, 1)) / count, message)
        };
    }

    public Task<CleanupRunResult> CleanAsync(IReadOnlyList<CleanupCategory> categories, CleanupOptions options,
        IProgress<EngineProgress> progress, CancellationToken ct) =>
        Task.Run(() => Clean(categories, options, progress, ct));

    private CleanupRunResult Clean(IReadOnlyList<CleanupCategory> categories, CleanupOptions options,
        IProgress<EngineProgress> progress, CancellationToken ct)
    {
        var volumesBefore = VolumeCatalog.Selected(options);
        var result = new CleanupRunResult
        {
            StartedAt = DateTime.Now,
            FreeBefore = volumesBefore.Count > 0 ? volumesBefore.Sum(v => v.Free) : DiskInfo.FreeBytes
        };
        var clock = Stopwatch.StartNew();
        log.Info($"===== Limpeza iniciada: {categories.Count} categorias. Espaço livre: {ByteFormat.Format(result.FreeBefore)} =====");
        if (options.SelectedDrives is not null)
            log.Info($"Discos incluídos ({volumesBefore.Count}): {string.Join(", ", volumesBefore.Select(v => v.DisplayName))}");
        var profiles = PathUtil.Profiles(options.AllUsers);
        result.Profiles.AddRange(profiles.Select(p => p.Name));
        log.Info(options.AllUsers
            ? $"Contas incluídas ({profiles.Count}): {string.Join(", ", result.Profiles)}"
            : $"Somente a conta atual: {Environment.UserName}");

        if (options.CreateRestorePoint)
        {
            progress.Report(new EngineProgress(0, categories.Count, null, EngineStage.Preparing, "Criando ponto de restauração…",
                Hint: RestorePointHint));
            RestorePoint.Create(log);
        }

        var stoppedByUs = new List<string>();
        var attempted = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        try
        {
            for (int i = 0; i < categories.Count; i++)
            {
                if (ct.IsCancellationRequested) { result.Cancelled = true; break; }

                var index = i;
                var category = categories[i];

                foreach (var service in category.RequiredStoppedServices)
                {
                    if (!attempted.Add(service)) continue;
                    progress.Report(new EngineProgress(index, categories.Count, category, EngineStage.Preparing,
                        $"Parando o serviço {ServiceManager.DisplayName(service)}…", Hint: ServiceHint));
                    if (ServiceManager.StopIfRunning(service, log)) stoppedByUs.Add(service);
                }

                progress.Report(new EngineProgress(index, categories.Count, category, EngineStage.CategoryStarted, category.Name,
                    Hint: category.ExpectedDuration));
                log.Info($"> {category.Name}");

                var ctx = new CleanupContext
                {
                    Options = options,
                    Log = log,
                    DryRun = false,
                    ReportPath = PathObserver,
                    ReportStep = (fraction, message) => progress.Report(
                        new EngineProgress(index, categories.Count, category, EngineStage.CategoryStep, message, fraction))
                };

                var freeBefore = category.SizeUnknown ? DiskInfo.FreeBytes : 0;
                var stats = new SweepStats();
                var outcome = CategoryOutcome.Success;
                var started = clock.Elapsed;

                try
                {
                    for (int t = 0; t < category.Targets.Count; t++)
                        stats.Merge(category.Targets[t].Execute(ForTarget(ctx, t, category.Targets.Count), ct));
                }
                catch (OperationCanceledException)
                {
                    outcome = CategoryOutcome.Cancelled;
                    result.Cancelled = true;
                }
                catch (Exception ex)
                {
                    outcome = CategoryOutcome.Failed;
                    log.Error($"{category.Name}: {ex.Message}");
                }

                if (category.SizeUnknown)
                    stats.Bytes = Math.Max(0, DiskInfo.FreeBytes - freeBefore);

                result.Categories.Add(new CategoryResult(category, stats, outcome));

                var took = clock.Elapsed - started;
                if (!category.IsAction && outcome == CategoryOutcome.Success)
                {
                    var extra = stats.Locked > 0 ? $", {stats.Locked} em uso" : "";
                    log.Success($"{category.Name}: {ByteFormat.Format(stats.Bytes)} liberados ({stats.Files:N0} arquivos{extra}) em {Durations.Short(took)}.");
                }
                else if (took >= TimeSpan.FromSeconds(30))
                {
                    log.Info($"{category.Name}: etapa levou {Durations.Short(took)}.");
                }

                progress.Report(new EngineProgress(index, categories.Count, category, EngineStage.CategoryCompleted,
                    category.Name, 1, stats, outcome));

                if (result.Cancelled) break;
            }
        }
        finally
        {
            // Sempre religa os serviços que estavam ativos, mesmo em caso de erro/cancelamento.
            for (int i = stoppedByUs.Count - 1; i >= 0; i--)
            {
                progress.Report(new EngineProgress(categories.Count, categories.Count, null, EngineStage.Finishing,
                    $"Religando o serviço {ServiceManager.DisplayName(stoppedByUs[i])}…", Hint: ServiceHint));
                ServiceManager.Start(stoppedByUs[i], log);
            }
        }

        progress.Report(new EngineProgress(categories.Count, categories.Count, null, EngineStage.Finishing,
            "Medindo o espaço liberado…"));
        result.Duration = clock.Elapsed;
        var volumesAfter = VolumeCatalog.Selected(options).ToDictionary(v => v.Root, StringComparer.OrdinalIgnoreCase);
        foreach (var before in volumesBefore)
        {
            var free = volumesAfter.TryGetValue(before.Root, out var after) ? after.Free : before.Free;
            result.Disks.Add(new DiskResult(before.Root, before.Label, before.Total, before.Free, free));
        }
        result.FreeAfter = result.Disks.Count > 0 ? result.Disks.Sum(d => d.FreeAfter) : DiskInfo.FreeBytes;
        log.Info($"===== Limpeza {(result.Cancelled ? "cancelada" : "concluída")} em {result.Duration:mm\\:ss}. " +
                 $"Espaço livre: {ByteFormat.Format(result.FreeAfter)} =====");
        return result;
    }
}

/// <summary>Durações curtas em português ("8 s", "2 min 05 s", "1 h 03 min").</summary>
public static class Durations
{
    public static string Short(TimeSpan t)
    {
        if (t < TimeSpan.Zero) t = TimeSpan.Zero;
        if (t.TotalHours >= 1) return $"{(int)t.TotalHours} h {t.Minutes:00} min";
        if (t.TotalMinutes >= 1) return $"{(int)t.TotalMinutes} min {t.Seconds:00} s";
        return $"{(int)t.TotalSeconds} s";
    }
}
