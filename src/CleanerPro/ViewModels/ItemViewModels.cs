using CleanerPro.Core;

namespace CleanerPro.ViewModels;

public sealed class LogEntryViewModel(LogEntry entry)
{
    public string Time { get; } = entry.Time.ToString("HH:mm:ss");
    public LogLevel Level { get; } = entry.Level;
    public string Message { get; } = entry.Message;
}

public sealed class HistoryItemViewModel(CleanupReport report)
{
    public CleanupReport Report { get; } = report;
    public string DateText { get; } = report.Date.ToString("dd/MM/yyyy");
    public string TimeText { get; } = report.Date.ToString("HH:mm");
    public string Mode { get; } = report.Mode;
    public string FreedText { get; } = ByteFormat.Format(report.BytesFreed);
    public string FilesText { get; } = $"{report.FilesDeleted:N0} arquivos";
    public string DurationText { get; } = FormatDuration(report.DurationSeconds);
    public string StatusText { get; } = report.Cancelled ? "Cancelada" : "Concluída";
    public bool Cancelled { get; } = report.Cancelled;

    internal static string FormatDuration(double seconds)
    {
        var t = TimeSpan.FromSeconds(seconds);
        return t.TotalHours >= 1 ? $"{(int)t.TotalHours}h {t.Minutes}min"
             : t.TotalMinutes >= 1 ? $"{t.Minutes}min {t.Seconds}s"
             : $"{Math.Max(1, t.Seconds)}s";
    }
}

public sealed class ResultCategoryViewModel(string name, string glyph, long bytes, int files, bool isAction)
{
    public string Name { get; } = name;
    public string Glyph { get; } = glyph;
    public long Bytes { get; } = bytes;
    public string FreedText { get; } = isAction ? "Concluído" : ByteFormat.Format(bytes);
    public string FilesText { get; } = isAction ? "" : $"{files:N0} arquivos";
}

public sealed class ResultViewModel
{
    public ResultViewModel(CleanupReport report, IEnumerable<ResultCategoryViewModel> categories)
    {
        Report = report;
        Title = report.Cancelled ? "Limpeza interrompida" : "Limpeza concluída";
        Subtitle = report.Cancelled
            ? "A limpeza foi cancelada. O que já havia sido removido está contabilizado abaixo."
            : "Seu sistema está mais leve. Confira o resumo abaixo.";
        FreedText = ByteFormat.Format(report.BytesFreed);
        FilesText = report.FilesDeleted.ToString("N0");
        LockedText = (report.LockedFiles + report.DeniedFiles).ToString("N0");
        DurationText = HistoryItemViewModel.FormatDuration(report.DurationSeconds);
        DiskText = $"{ByteFormat.Format(report.FreeBefore)}  →  {ByteFormat.Format(report.FreeAfter)}";
        Categories = categories.OrderByDescending(c => c.Bytes).ToList();
    }

    public CleanupReport Report { get; }
    public string Title { get; }
    public string Subtitle { get; }
    public string FreedText { get; }
    public string FilesText { get; }
    public string LockedText { get; }
    public string DurationText { get; }
    public string DiskText { get; }
    public IReadOnlyList<ResultCategoryViewModel> Categories { get; }
}

public sealed record TopItemViewModel(string Name, string Glyph, string SizeText, double Fraction);
