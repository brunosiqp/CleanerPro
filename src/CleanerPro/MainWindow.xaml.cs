using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media.Animation;
using CleanerPro.Core;
using CleanerPro.ViewModels;

namespace CleanerPro;

public partial class MainWindow : Window
{
    private bool _closeWhenIdle;

    public MainWindow()
    {
        InitializeComponent();
        var vm = new MainViewModel(DemoMode.Enabled ? DemoMode.Environment : null);
        DataContext = vm;
        FitToWorkArea();
        StateChanged += (_, _) => UpdateMaximizeButton();

        // Indicador deslizante da navegação
        Loaded += (_, _) => MoveNavIndicator(animate: false);
        if (DemoMode.Enabled)
            Loaded += (_, _) => Dispatcher.BeginInvoke(() => DemoMode.Apply(vm), System.Windows.Threading.DispatcherPriority.ContextIdle);
        NavTabs.SizeChanged += (_, _) => MoveNavIndicator(animate: false);
        vm.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName == nameof(MainViewModel.CurrentPage)) MoveNavIndicator(animate: true);
        };

        // Paleta de comandos: foco automático e navegação por teclado
        vm.Palette.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName == nameof(CommandPaletteViewModel.IsOpen) && vm.Palette.IsOpen)
                Dispatcher.InvokeAsync(() => { PaletteSearch.Focus(); Keyboard.Focus(PaletteSearch); },
                    System.Windows.Threading.DispatcherPriority.Input);
            if (e.PropertyName == nameof(CommandPaletteViewModel.SelectedIndex) && PaletteList.SelectedItem is { } item)
                PaletteList.ScrollIntoView(item);
        };
        PreviewKeyDown += OnPreviewKeyDown;
    }

    private MainViewModel Vm => (MainViewModel)DataContext;

    private void MoveNavIndicator(bool animate)
    {
        RadioButton tab = Vm.CurrentPage switch
        {
            AppPage.Cleanup => TabReview,
            AppPage.History => TabHistory,
            _ => TabHome
        };
        if (!tab.IsLoaded || tab.ActualWidth <= 0) return;

        var x = tab.TranslatePoint(new Point(0, 0), NavHost).X;
        var duration = TimeSpan.FromMilliseconds(animate ? 420 : 0);
        var ease = new BackEase { EasingMode = EasingMode.EaseOut, Amplitude = 0.3 };
        NavIndicatorX.BeginAnimation(System.Windows.Media.TranslateTransform.XProperty,
            new DoubleAnimation(x, duration) { EasingFunction = ease });
        NavIndicator.BeginAnimation(WidthProperty,
            new DoubleAnimation(tab.ActualWidth, duration) { EasingFunction = ease });
    }

    private void OnPreviewKeyDown(object sender, KeyEventArgs e)
    {
        var palette = Vm.Palette;
        if (palette.IsOpen)
        {
            switch (e.Key)
            {
                case Key.Escape: palette.IsOpen = false; e.Handled = true; break;
                case Key.Down: palette.Move(1); e.Handled = true; break;
                case Key.Up: palette.Move(-1); e.Handled = true; break;
                case Key.Enter: palette.ExecuteCommand.Execute(null); e.Handled = true; break;
            }
            return;
        }
        if (e.Key == Key.Escape)
        {
            if (Vm.ShowAbout) { Vm.ShowAbout = false; e.Handled = true; }
            else if (Vm.ShowConfirm) { Vm.ShowConfirm = false; e.Handled = true; }
            else if (Vm.ShowResult) { Vm.ShowResult = false; e.Handled = true; }
        }
    }

    private void AboutBackdrop_MouseDown(object sender, MouseButtonEventArgs e)
    {
        if (!AboutCard.IsMouseOver) Vm.ShowAbout = false;
    }

    private void PaletteBackdrop_MouseDown(object sender, MouseButtonEventArgs e)
    {
        if (!PaletteCard.IsMouseOver) Vm.Palette.IsOpen = false;
    }

    private void PaletteList_MouseUp(object sender, MouseButtonEventArgs e)
    {
        if (PaletteList.SelectedItem is PaletteItem item) Vm.Palette.ExecuteCommand.Execute(item);
    }

    /// <summary>Tamanho inicial proporcional à tela (funciona em notebooks e em escala 125%/150%).</summary>
    private void FitToWorkArea()
    {
        var area = SystemParameters.WorkArea;
        MinWidth = Math.Min(960, area.Width);
        MinHeight = Math.Min(600, area.Height);
        Width = Math.Clamp(area.Width * 0.82, MinWidth, Math.Min(1440, area.Width));
        Height = Math.Clamp(area.Height * 0.86, MinHeight, Math.Min(900, area.Height));
    }

    protected override void OnSourceInitialized(EventArgs e)
    {
        base.OnSourceInitialized(e);
        var hwnd = new WindowInteropHelper(this).Handle;
        HwndSource.FromHwnd(hwnd)?.AddHook(WndProc);

        try
        {
            int dark = 1;
            Native.DwmSetWindowAttribute(hwnd, Native.DWMWA_USE_IMMERSIVE_DARK_MODE, ref dark, sizeof(int));
            int round = Native.DWMWCP_ROUND; // cantos arredondados no Windows 11
            Native.DwmSetWindowAttribute(hwnd, Native.DWMWA_WINDOW_CORNER_PREFERENCE, ref round, sizeof(int));
        }
        catch { /* Windows 10: atributos não suportados */ }
    }

    /// <summary>
    /// Janelas sem borda maximizam com o tamanho do monitor inteiro + a borda invisível,
    /// cobrindo a barra de tarefas e cortando as bordas. Aqui limitamos à área de trabalho
    /// do monitor em que a janela está.
    /// </summary>
    private static IntPtr WndProc(IntPtr hwnd, int msg, IntPtr wParam, IntPtr lParam, ref bool handled)
    {
        if (msg != Native.WM_GETMINMAXINFO) return IntPtr.Zero;

        var monitor = Native.MonitorFromWindow(hwnd, Native.MONITOR_DEFAULTTONEAREST);
        if (monitor == IntPtr.Zero) return IntPtr.Zero;

        var info = new Native.MONITORINFO { cbSize = Marshal.SizeOf<Native.MONITORINFO>() };
        if (!Native.GetMonitorInfo(monitor, ref info)) return IntPtr.Zero;

        var mmi = Marshal.PtrToStructure<Native.MINMAXINFO>(lParam);
        var work = info.rcWork;
        var mon = info.rcMonitor;
        mmi.ptMaxPosition.X = work.Left - mon.Left;
        mmi.ptMaxPosition.Y = work.Top - mon.Top;
        mmi.ptMaxSize.X = work.Right - work.Left;
        mmi.ptMaxSize.Y = work.Bottom - work.Top;
        Marshal.StructureToPtr(mmi, lParam, true);
        return IntPtr.Zero; // deixa o WPF aplicar MinWidth/MinHeight em seguida
    }

    private void UpdateMaximizeButton()
    {
        var max = WindowState == WindowState.Maximized;
        MaximizeButton.Content = max ? "" : "";
        MaximizeButton.ToolTip = max ? "Restaurar" : "Maximizar";
    }

    private void Minimize_Click(object sender, RoutedEventArgs e) => SystemCommands.MinimizeWindow(this);

    private void Maximize_Click(object sender, RoutedEventArgs e)
    {
        if (WindowState == WindowState.Maximized) SystemCommands.RestoreWindow(this);
        else SystemCommands.MaximizeWindow(this);
    }

    private void Close_Click(object sender, RoutedEventArgs e) => Close();

    protected override void OnClosing(System.ComponentModel.CancelEventArgs e)
    {
        if (DataContext is MainViewModel { IsCleaning: true } vm)
        {
            e.Cancel = true;
            if (_closeWhenIdle) return;

            var answer = MessageBox.Show(this,
                "Uma limpeza está em andamento.\n\nDeseja cancelar e sair? A etapa atual será finalizada com segurança " +
                "e os serviços do Windows serão religados antes de fechar.",
                "CleanerPro", MessageBoxButton.YesNo, MessageBoxImage.Warning);
            if (answer != MessageBoxResult.Yes) return;

            _closeWhenIdle = true;
            vm.PropertyChanged += (_, args) =>
            {
                if (args.PropertyName == nameof(MainViewModel.IsCleaning) && !vm.IsCleaning)
                    Dispatcher.InvokeAsync(Close);
            };
            vm.CancelCommand.Execute(null);
            return;
        }
        base.OnClosing(e);
    }
}
