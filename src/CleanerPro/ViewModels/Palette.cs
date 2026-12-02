using System.Collections.ObjectModel;
using System.Globalization;
using System.Text;
using System.Windows.Input;
using System.Windows.Media;
using CleanerPro.Core;

namespace CleanerPro.ViewModels;

/// <summary>Uma cor por grupo; categorias do mesmo grupo variam levemente o tom.</summary>
public static class GroupPalette
{
    public static Color For(CategoryGroup group) => group switch
    {
        CategoryGroup.System => Color.FromRgb(0x7A, 0xA2, 0xFF),
        CategoryGroup.WindowsUpdate => Color.FromRgb(0xA7, 0x8B, 0xFA),
        CategoryGroup.Browsers => Color.FromRgb(0x5E, 0xE6, 0xD0),
        CategoryGroup.Applications => Color.FromRgb(0xF7, 0xB9, 0x6B),
        CategoryGroup.Graphics => Color.FromRgb(0xF2, 0x8D, 0xB2),
        _ => Color.FromRgb(0xB5, 0xE4, 0x8C)
    };

    public static Color Shade(Color c, int index)
    {
        var t = (index % 4) * 0.11;
        return Color.FromRgb(
            (byte)(c.R + (255 - c.R) * t),
            (byte)(c.G + (255 - c.G) * t),
            (byte)(c.B + (255 - c.B) * t));
    }

    public static SolidColorBrush Brush(Color c)
    {
        var b = new SolidColorBrush(c);
        b.Freeze();
        return b;
    }
}

public sealed class GroupSummaryViewModel(CategoryGroup group, int count) : ObservableObject
{
    private double _bytes;
    private double _fraction;

    public CategoryGroup Group { get; } = group;
    public string Name { get; } = CleanupCategory.GroupDisplayName(group);
    public Brush Brush { get; } = GroupPalette.Brush(GroupPalette.For(group));
    public string CountText { get; } = count == 1 ? "1 item" : $"{count} itens";

    public double Bytes
    {
        get => _bytes;
        set => SetProperty(ref _bytes, value);
    }

    public double Fraction
    {
        get => _fraction;
        set => SetProperty(ref _fraction, value);
    }
}

public sealed record HistoryBarViewModel(string Label, string ValueText, double Fraction, bool IsLatest);

// ═══════════════════════ PALETA DE COMANDOS ═══════════════════════

public sealed class PaletteItem(string title, string hint, string glyph, string shortcut, Action execute, string keywords = "")
{
    public string Title { get; } = title;
    public string Hint { get; } = hint;
    public string Glyph { get; } = glyph;
    public string Shortcut { get; } = shortcut;
    public bool HasShortcut => Shortcut.Length > 0;
    public Action Execute { get; } = execute;
    internal string SearchText { get; } = CommandPaletteViewModel.Normalize($"{title} {hint} {keywords}");
}

public sealed class CommandPaletteViewModel : ObservableObject
{
    private readonly Func<IEnumerable<PaletteItem>> _source;
    private string _query = "";
    private bool _isOpen;
    private int _selectedIndex;

    public CommandPaletteViewModel(Func<IEnumerable<PaletteItem>> source)
    {
        _source = source;
        OpenCommand = new RelayCommand(Open);
        CloseCommand = new RelayCommand(() => IsOpen = false);
        ExecuteCommand = new RelayCommand(p => Run(p as PaletteItem ?? Selected));
    }

    public ObservableCollection<PaletteItem> Items { get; } = [];
    public ICommand OpenCommand { get; }
    public ICommand CloseCommand { get; }
    public ICommand ExecuteCommand { get; }

    public bool IsOpen
    {
        get => _isOpen;
        set => SetProperty(ref _isOpen, value);
    }

    public string Query
    {
        get => _query;
        set
        {
            if (SetProperty(ref _query, value)) Refresh();
        }
    }

    public int SelectedIndex
    {
        get => _selectedIndex;
        set => SetProperty(ref _selectedIndex, value);
    }

    public bool IsEmpty => Items.Count == 0;

    private PaletteItem? Selected => SelectedIndex >= 0 && SelectedIndex < Items.Count ? Items[SelectedIndex] : null;

    public void Open()
    {
        _query = "";
        OnPropertyChanged(nameof(Query));
        Refresh();
        IsOpen = true;
    }

    public void Move(int delta)
    {
        if (Items.Count == 0) return;
        SelectedIndex = (SelectedIndex + delta + Items.Count) % Items.Count;
    }

    private void Run(PaletteItem? item)
    {
        if (item is null) return;
        IsOpen = false;
        item.Execute();
    }

    private void Refresh()
    {
        var terms = Normalize(_query).Split(' ', StringSplitOptions.RemoveEmptyEntries);
        Items.Clear();
        foreach (var item in _source())
            if (terms.All(t => item.SearchText.Contains(t)))
                Items.Add(item);
        SelectedIndex = Items.Count > 0 ? 0 : -1;
        OnPropertyChanged(nameof(IsEmpty));
    }

    internal static string Normalize(string text)
    {
        var decomposed = text.ToLowerInvariant().Normalize(NormalizationForm.FormD);
        var sb = new StringBuilder(decomposed.Length);
        foreach (var ch in decomposed)
            if (CharUnicodeInfo.GetUnicodeCategory(ch) != UnicodeCategory.NonSpacingMark) sb.Append(ch);
        return sb.ToString();
    }
}
