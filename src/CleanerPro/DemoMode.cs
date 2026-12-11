using CleanerPro.Core;
using CleanerPro.ViewModels;

namespace CleanerPro;

/// <summary>
/// <c>CleanerPro.exe --demo</c>: abre o app com discos, contas e histórico fictícios e uma pasta de dados temporária.
/// Serve para tirar capturas de tela sem expor nomes reais de contas, discos ou computador.
/// A análise e a limpeza continuam reais; use só para olhar a interface.
/// </summary>
internal static class DemoMode
{
    private const long GB = 1024L * 1024 * 1024;

    public static bool Enabled { get; private set; }
    private static string[] _args = [];

    /// <summary>Precisa rodar antes de qualquer uso de <see cref="AppPaths"/>.</summary>
    public static void Enable(string[] args)
    {
        Enabled = true;
        _args = args;
        var dir = Path.Combine(Path.GetTempPath(), "CleanerPro_demo");
        Directory.CreateDirectory(dir);
        System.Environment.SetEnvironmentVariable("CLEANERPRO_DATA", dir);
    }

    public static VmEnvironment Environment => new(
        () =>
        [
            new DiskVolume(@"C:\", "Windows", 476 * GB, 118 * GB, VolumeKind.System),
            new DiskVolume(@"D:\", "Dados", 931 * GB, 402 * GB, VolumeKind.Fixed),
            new DiskVolume(@"E:\", "Jogos", 1862 * GB, 233 * GB, VolumeKind.Fixed),
            new DiskVolume(@"F:\", "", 29 * GB, 21 * GB, VolumeKind.Removable)
        ],
        ["ana", "bruno", "carlos", "marina", "paulo"])
    {
        // O computador fictício tem o Bonnie Browser: ele aparece na lista mesmo onde não está instalado.
        AlwaysListed = new HashSet<string> { "bonnie" }
    };

    /// <summary>
    /// Opções para deixar a janela pronta para captura: <c>--page=cleanup|history|dashboard</c>, <c>--analyze</c>,
    /// <c>--palette</c> e <c>--about</c>. Com <c>--exit</c> o app fecha sozinho assim que a janela termina de abrir
    /// (usado pelo teste de instalação para conferir que o executável instalado abre).
    /// </summary>
    public static void Apply(MainViewModel vm)
    {
        var page = _args.FirstOrDefault(a => a.StartsWith("--page=", StringComparison.OrdinalIgnoreCase))?[7..];
        if (page is not null && Enum.TryParse<AppPage>(page, ignoreCase: true, out var p))
            vm.NavigateCommand.Execute(p);
        if (_args.Contains("--analyze", StringComparer.OrdinalIgnoreCase)) vm.AnalyzeCommand.Execute(null);
        if (_args.Contains("--palette", StringComparer.OrdinalIgnoreCase)) vm.Palette.IsOpen = true;
        if (_args.Contains("--about", StringComparer.OrdinalIgnoreCase)) vm.ShowAbout = true;
        if (_args.Contains("--exit", StringComparer.OrdinalIgnoreCase)) System.Windows.Application.Current.Shutdown(0);
    }

    /// <summary>Alguns relatórios fictícios, para a tela de Histórico não ficar vazia.</summary>
    public static void SeedHistory()
    {
        AppPaths.Ensure();
        var store = new ReportStore(AppPaths.ReportsDir);
        if (store.LoadAll(1).Count > 0) return;

        var freed = new long[] { 2_400, 6_800, 3_100, 9_300, 4_700, 7_900 };
        var modes = new[] { "Rápida", "Completa", "Rápida", "Completa", "Rápida", "Completa" };
        for (int i = 0; i < freed.Length; i++)
        {
            var bytes = freed[i] * 1024L * 1024;
            store.Save(new CleanupReport
            {
                Date = DateTime.Now.AddDays(-(freed.Length - i) * 4).AddHours(-i),
                Mode = modes[i],
                DurationSeconds = 40 + i * 25,
                BytesFreed = bytes,
                FilesDeleted = 3_000 + i * 2_100,
                FreeBefore = 100 * GB,
                FreeAfter = 100 * GB + bytes,
                Computer = "PC-DEMO",
                User = "demo"
            });
        }
    }
}
