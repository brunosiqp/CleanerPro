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

/// <summary>Um disco na lista de abrangência: marcar inclui o disco em análise e limpeza.</summary>
public sealed class DiskViewModel : ObservableObject
{
    private static readonly System.Windows.Media.SolidColorBrush Normal = GroupPalette.Brush(System.Windows.Media.Color.FromRgb(0x6E, 0xE7, 0xB7));
    private static readonly System.Windows.Media.SolidColorBrush Warn = GroupPalette.Brush(System.Windows.Media.Color.FromRgb(0xFB, 0xBF, 0x24));
    private static readonly System.Windows.Media.SolidColorBrush Critical = GroupPalette.Brush(System.Windows.Media.Color.FromRgb(0xF8, 0x71, 0x71));

    public DiskViewModel(DiskVolume volume, bool selected)
    {
        Volume = volume;
        _isSelected = selected;
    }

    public DiskVolume Volume { get; private set; }
    public string Root => Volume.Root;
    public string Letter => Volume.Letter;
    public string Name => string.IsNullOrWhiteSpace(Volume.Label) ? "Disco local" : Volume.Label;
    public string KindText => Volume.Kind switch
    {
        VolumeKind.System => "Sistema",
        VolumeKind.Removable => "Removível",
        _ => "Disco"
    };
    public bool IsRemovable => Volume.Kind == VolumeKind.Removable;
    public string SizeText => $"{ByteFormat.Format(Volume.Free)} livres de {ByteFormat.Format(Volume.Total)}";
    public double UsedFraction => Volume.UsedFraction;
    public System.Windows.Media.Brush UsedBrush => UsedFraction >= 0.9 ? Critical : UsedFraction >= 0.8 ? Warn : Normal;

    private bool _isSelected;
    public bool IsSelected { get => _isSelected; set => SetProperty(ref _isSelected, value); }

    public void Update(DiskVolume volume)
    {
        Volume = volume;
        OnPropertyChanged(nameof(Name));
        OnPropertyChanged(nameof(SizeText));
        OnPropertyChanged(nameof(UsedFraction));
        OnPropertyChanged(nameof(UsedBrush));
    }
}

public sealed record TopItemViewModel(string Name, string Glyph, string SizeText, double Fraction);
