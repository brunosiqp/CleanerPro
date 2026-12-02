using System.Collections.Specialized;
using System.Windows;
using System.Windows.Controls;
using CleanerPro.ViewModels;

namespace CleanerPro.Views;

public partial class CleanupView : UserControl
{
    private MainViewModel? _vm;

    public CleanupView()
    {
        InitializeComponent();
        DataContextChanged += OnDataContextChanged;
    }

    private void OnDataContextChanged(object sender, DependencyPropertyChangedEventArgs e)
    {
        if (_vm is not null) _vm.LogEntries.CollectionChanged -= OnLogChanged;
        _vm = DataContext as MainViewModel;
        if (_vm is not null) _vm.LogEntries.CollectionChanged += OnLogChanged;
    }

    private void OnLogChanged(object? sender, NotifyCollectionChangedEventArgs e)
    {
        // Mantém o log rolado até o fim, a menos que o usuário tenha rolado para cima.
        if (LogScroll.VerticalOffset >= LogScroll.ScrollableHeight - 24)
            LogScroll.ScrollToEnd();
    }
}
