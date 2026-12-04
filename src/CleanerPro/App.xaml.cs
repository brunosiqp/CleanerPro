using System.IO;
using System.Text;
using System.Windows;
using System.Windows.Threading;
using CleanerPro.Core;

namespace CleanerPro;

public partial class App : Application
{
    private Mutex? _singleInstance;

    protected override void OnStartup(StartupEventArgs e)
    {
        var demo = e.Args.Contains("--demo", StringComparer.OrdinalIgnoreCase);
        if (demo)
        {
            DemoMode.Enable(e.Args);
            DemoMode.SeedHistory();
        }

        _singleInstance = new Mutex(true, demo ? @"Global\CleanerPro.Demo" : @"Global\CleanerPro.SingleInstance", out var isFirst);
        if (!isFirst)
        {
            MessageBox.Show("O CleanerPro já está em execução.", "CleanerPro",
                MessageBoxButton.OK, MessageBoxImage.Information);
            Shutdown();
            return;
        }

        Encoding.RegisterProvider(CodePagesEncodingProvider.Instance);
        DispatcherUnhandledException += (_, args) =>
        {
            ReportError(args.Exception);
            args.Handled = true;
        };

        base.OnStartup(e);
        try
        {
            new MainWindow().Show();
        }
        catch (Exception ex)
        {
            ReportError(ex);
            Shutdown(1);
        }
    }

    protected override void OnExit(ExitEventArgs e)
    {
        _singleInstance?.Dispose();
        base.OnExit(e);
    }

    private static void ReportError(Exception exception)
    {
        var logPath = Path.Combine(AppPaths.LogsDir, "erros.log");
        try
        {
            AppPaths.Ensure();
            File.AppendAllText(logPath, $"[{DateTime.Now:yyyy-MM-dd HH:mm:ss}] {exception}{Environment.NewLine}{Environment.NewLine}");
        }
        catch { /* ignorado */ }

        // Mostra a causa real (a exceção mais interna), não só o invólucro do XAML.
        var root = exception;
        while (root.InnerException is not null) root = root.InnerException;
        var where = exception is System.Windows.Markup.XamlParseException xpe && xpe.LineNumber > 0
            ? $"\n\nLocal: linha {xpe.LineNumber}, posição {xpe.LinePosition}"
            : "";

        MessageBox.Show($"Ocorreu um erro inesperado:\n\n{root.Message}{where}\n\nDetalhes completos em:\n{logPath}",
            "CleanerPro", MessageBoxButton.OK, MessageBoxImage.Error);
    }
}
