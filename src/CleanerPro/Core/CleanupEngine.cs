using System.Diagnostics;

namespace CleanerPro.Core;

public sealed class CleanupEngine(AppLogger log)
{
    /// <summary>Recebe o caminho do arquivo sendo processado (chamado em thread de fundo).</summary>
    public Action<string>? PathObserver { get; set; }

    public Task<SweepStats> ScanAsync(CleanupCategory category, CleanupOptions options, CancellationToken ct) =>
        Task.Run(() =>
        {
            var total = new SweepStats();
            if (category.SizeUnknown || category.IsAction) return total;

            var ctx = new CleanupContext { Options = options, Log = log, DryRun = true, ReportPath = PathObserver };
            foreach (var target in category.Targets)
            {
                ct.ThrowIfCancellationRequested();
                total.Merge(target.Execute(ctx, ct));
            }
            return total;
        }, ct);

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
            progress.Report(new EngineProgress(0, categories.Count, null, EngineStage.Preparing, "Criando ponto de restauração…"));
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
                    progress.Report(new EngineProgress(index, categories.Count, category, EngineStage.Preparing, $"Parando serviço {service}…"));
                    if (ServiceManager.StopIfRunning(service, log)) stoppedByUs.Add(service);
                }

                progress.Report(new EngineProgress(index, categories.Count, category, EngineStage.CategoryStarted, category.Name));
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

                try
                {
                    foreach (var target in category.Targets)
                        stats.Merge(target.Execute(ctx, ct));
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

                if (!category.IsAction && outcome == CategoryOutcome.Success)
                {
                    var extra = stats.Locked > 0 ? $", {stats.Locked} em uso" : "";
                    log.Success($"{category.Name}: {ByteFormat.Format(stats.Bytes)} liberados ({stats.Files:N0} arquivos{extra}).");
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
                ServiceManager.Start(stoppedByUs[i], log);
        }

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
