using System.Diagnostics;
using System.Windows.Input;
using CleanerPro.Controls;
using CleanerPro.Core;

namespace CleanerPro.ViewModels;

public sealed record AboutFeature(string Glyph, string Title, string Text);

/// <summary>Janela "Sobre o CleanerPro" e links do autor.</summary>
public sealed partial class MainViewModel
{
    public const string AuthorName = "Bruno Siqueira";
    public const string GitHubUrl = "https://github.com/brunosiqp";
    public const string LinkedInUrl = "https://www.linkedin.com/in/bruno-siqueira-b81312230/";

    public string AuthorNameText => AuthorName;
    public string GitHubUrlText => GitHubUrl;
    public string LinkedInUrlText => LinkedInUrl;

    public string AboutVersionText =>
        $"Versão {typeof(MainViewModel).Assembly.GetName().Version?.ToString(2) ?? "5.1"} · Windows 10 e 11";

    public IReadOnlyList<AboutFeature> AboutFeatures { get; } =
    [
        new("", "Analisa antes de apagar", "Mede cada categoria e só remove o que você confirmar."),
        new("", "Seguro por padrão", "Documentos, senhas e arquivos em uso nunca são tocados."),
        new("", "Todas as contas", "Uma única limpeza cobre todos os usuários da máquina.")
    ];

    private bool _showAbout;
    public bool ShowAbout
    {
        get => _showAbout;
        set
        {
            if (!SetProperty(ref _showAbout, value)) return;
            // Recria os segmentos a cada abertura para o gráfico "desenhar" de novo.
            AboutSegments = value
                ? Enum.GetValues<CategoryGroup>()
                      .Select((g, i) => new SunburstSegment(CleanupCategory.GroupDisplayName(g), "", 1 + (i % 3) * 0.35, GroupPalette.For(g)))
                      .ToList()
                : null;
        }
    }

    private IReadOnlyList<SunburstSegment>? _aboutSegments;
    public IReadOnlyList<SunburstSegment>? AboutSegments
    {
        get => _aboutSegments;
        private set => SetProperty(ref _aboutSegments, value);
    }

    public ICommand OpenAboutCommand { get; private set; } = null!;
    public ICommand CloseAboutCommand { get; private set; } = null!;
    public ICommand OpenUrlCommand { get; private set; } = null!;

    private void InitAbout()
    {
        OpenAboutCommand = new RelayCommand(() => ShowAbout = true);
        CloseAboutCommand = new RelayCommand(() => ShowAbout = false);
        OpenUrlCommand = new RelayCommand(p => { if (p is string url) OpenInBrowser(url); });
    }

    /// <summary>
    /// Abre o link no navegador padrão. Passa pelo explorer.exe para o navegador
    /// não herdar os privilégios de administrador do CleanerPro.
    /// </summary>
    private void OpenInBrowser(string url)
    {
        if (!url.StartsWith("https://", StringComparison.OrdinalIgnoreCase)) return;
        try
        {
            Process.Start(new ProcessStartInfo("explorer.exe", $"\"{url}\"") { UseShellExecute = false });
        }
        catch
        {
            try { Process.Start(new ProcessStartInfo(url) { UseShellExecute = true }); }
            catch (Exception ex) { _log.Warning($"Não foi possível abrir {url}: {ex.Message}"); }
        }
    }
}
