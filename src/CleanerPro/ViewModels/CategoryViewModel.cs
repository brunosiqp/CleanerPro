using System.Windows.Media;
using CleanerPro.Core;

namespace CleanerPro.ViewModels;

public enum CategoryState { Idle, Scanning, Scanned, Queued, Cleaning, Done, Failed }

public sealed class CategoryViewModel(CleanupCategory category) : ObservableObject
{
    private bool _isSelected;
    private CategoryState _state;
    private long? _scannedBytes;
    private int _scannedFiles;
    private SweepStats? _cleaned;
    private string? _warning;

    public CleanupCategory Category { get; } = category;
    public string Id => Category.Id;
    public string Name => Category.Name;
    public string Description => Category.Description;
    public string Glyph => Category.Glyph;
    public string GroupName => CleanupCategory.GroupDisplayName(Category.Group);
    public RiskLevel Risk => Category.Risk;

    public Color GroupColor { get; set; } = GroupPalette.For(category.Group);
    public Brush GroupBrush => GroupPalette.Brush(GroupColor);

    private double _sizeFraction;
    /// <summary>Tamanho relativo à maior categoria (para a barra da linha).</summary>
    public double SizeFraction
    {
        get => _sizeFraction;
        set => SetProperty(ref _sizeFraction, value);
    }

    public string RiskText => Risk switch
    {
        RiskLevel.Safe => "Seguro",
        RiskLevel.Moderate => "Moderado",
        _ => "Avançado"
    };

    public bool IsSelected
    {
        get => _isSelected;
        set => SetProperty(ref _isSelected, value);
    }

    public CategoryState State
    {
        get => _state;
        set
        {
            if (SetProperty(ref _state, value)) RaiseDisplay();
        }
    }

    public long ScannedBytes => _scannedBytes ?? 0;
    public bool HasScan => _scannedBytes.HasValue;

    public string? Warning
    {
        get => _warning;
        set
        {
            if (SetProperty(ref _warning, value)) OnPropertyChanged(nameof(HasWarning));
        }
    }

    public bool HasWarning => !string.IsNullOrEmpty(_warning);

    public bool IsBusy => State is CategoryState.Scanning or CategoryState.Cleaning;
    public bool IsDone => State == CategoryState.Done;

    public string SizeText => State switch
    {
        CategoryState.Scanning => "Analisando…",
        CategoryState.Cleaning => "Limpando…",
        CategoryState.Queued => "Na fila",
        CategoryState.Failed => "Erro",
        CategoryState.Done when Category.IsAction => "Concluído",
        CategoryState.Done => ByteFormat.Format(_cleaned?.Bytes ?? 0),
        _ when Category.IsAction => "Ação",
        _ when Category.SizeUnknown => "Variável",
        _ when _scannedBytes is null => "—",
        _ => ByteFormat.Format(_scannedBytes.Value)
    };

    public string DetailText => State switch
    {
        CategoryState.Done when Category.IsAction => "executado",
        CategoryState.Done when _cleaned is not null =>
            $"{_cleaned.Files:N0} removidos" + (_cleaned.Locked + _cleaned.Denied > 0 ? $" · {_cleaned.Locked + _cleaned.Denied:N0} em uso" : ""),
        _ when Category.SizeUnknown && State != CategoryState.Done => "medido ao limpar",
        _ when _scannedBytes is not null && !Category.IsAction => $"{_scannedFiles:N0} arquivos",
        _ => ""
    };

    public void SetScan(SweepStats stats)
    {
        _scannedBytes = stats.Bytes;
        _scannedFiles = stats.Files;
        _cleaned = null;
        State = CategoryState.Scanned;
        OnPropertyChanged(nameof(ScannedBytes));
        OnPropertyChanged(nameof(HasScan));
        RaiseDisplay();
    }

    public void SetCleaned(SweepStats stats, CategoryOutcome outcome)
    {
        _cleaned = stats;
        _scannedBytes = null;
        _scannedFiles = 0;
        State = outcome == CategoryOutcome.Failed ? CategoryState.Failed : CategoryState.Done;
        OnPropertyChanged(nameof(ScannedBytes));
        OnPropertyChanged(nameof(HasScan));
        RaiseDisplay();
    }

    private void RaiseDisplay()
    {
        OnPropertyChanged(nameof(SizeText));
        OnPropertyChanged(nameof(DetailText));
        OnPropertyChanged(nameof(IsBusy));
        OnPropertyChanged(nameof(IsDone));
    }
}
