using System.Windows;
using System.Windows.Input;
using CleanerPro.Controls;
using CleanerPro.Core;

namespace CleanerPro.ViewModels;

public enum HomeStage { Idle, Scanning, Ready, Cleaning, Done }

/// <summary>Estado visual: herói da tela inicial, gráfico radial, gráficos e paleta de comandos.</summary>
public sealed partial class MainViewModel
{
    private bool _justCleaned;
    private CleanupReport? _lastRun;

    public CommandPaletteViewModel Palette { get; private set; } = null!;
    public ICommand PrimaryActionCommand { get; private set; } = null!;
    public ICommand SecondaryActionCommand { get; private set; } = null!;
    public ICommand ToggleCategoryCommand { get; private set; } = null!;

    private void InitVisuals()
    {
        InitAbout();
        Palette = new CommandPaletteViewModel(BuildPaletteItems);
        PrimaryActionCommand = new RelayCommand(RunPrimaryAction);
        SecondaryActionCommand = new RelayCommand(RunSecondaryAction);
        ToggleCategoryCommand = new RelayCommand(p =>
        {
            if (p is CategoryViewModel c && IsIdle) c.IsSelected = !c.IsSelected;
        });
    }

    // ═════════════ Herói ═════════════

    public HomeStage Stage =>
        IsScanning ? HomeStage.Scanning :
        IsCleaning ? HomeStage.Cleaning :
        _justCleaned ? HomeStage.Done :
        HasScanResults ? HomeStage.Ready : HomeStage.Idle;

    public double HeroValue => Stage switch
    {
        HomeStage.Idle => _diskFreeBytes,
        HomeStage.Cleaning => _runFreed,
        HomeStage.Done => _lastRun?.BytesFreed ?? 0,
        _ => TotalFoundBytes
    };

    public string HeroCaption => Stage switch
    {
        HomeStage.Idle => "livres no disco",
        HomeStage.Scanning => "encontrados até agora",
        HomeStage.Cleaning => "liberados",
        HomeStage.Done => "liberados agora",
        _ => "podem ser recuperados"
    };

    public string HeroEyebrow => Stage switch
    {
        HomeStage.Idle => "PRONTO",
        HomeStage.Scanning => "ANALISANDO",
        HomeStage.Cleaning => "LIMPANDO",
        HomeStage.Done => "CONCLUÍDO",
        _ => "ANÁLISE CONCLUÍDA"
    };

    public string HeroHeadline => Stage switch
    {
        HomeStage.Idle => "Descubra o que está ocupando espaço à toa.",
        HomeStage.Scanning => "Medindo cada pasta, sem apagar nada.",
        HomeStage.Cleaning => "Removendo com segurança.",
        HomeStage.Done => "Seu disco está mais leve.",
        _ => "Encontramos espaço para devolver a você."
    };

    public string HeroSubtitle => Stage switch
    {
        HomeStage.Idle => $"A análise verifica {Categories.Count} categorias em {(AllUsers && ProfileCount > 1 ? $"{ProfileCount} contas deste computador" : "sua conta")}{DisksScopeSuffix}. Nada é removido sem a sua confirmação.",
        HomeStage.Scanning or HomeStage.Cleaning => StatusDetail,
        HomeStage.Done when _lastRun is not null =>
            $"{_lastRun.FilesDeleted:N0} arquivos removidos em {HistoryItemViewModel.FormatDuration(_lastRun.DurationSeconds)}. Arquivos em uso foram preservados.",
        _ => $"{SelectedSummary} no modo {PresetDisplay.ToLowerInvariant()}. Passe o mouse no gráfico para explorar."
    };

    public string PrimaryActionText => Stage switch
    {
        HomeStage.Scanning or HomeStage.Cleaning => "Cancelar",
        HomeStage.Ready => SelectedCount > 0 ? $"Limpar {SelectedBytesText}" : "Selecione itens",
        HomeStage.Done => "Analisar de novo",
        _ => "Analisar agora"
    };

    public string SecondaryActionText => Stage switch
    {
        HomeStage.Ready => "Revisar itens",
        HomeStage.Done => "Ver relatório",
        _ => ""
    };

    public bool HasSecondaryAction => SecondaryActionText.Length > 0;
    public bool IsPrimaryDanger => IsBusy;
    public double ProgressFraction => ProgressValue / 100.0;

    private void RunPrimaryAction()
    {
        switch (Stage)
        {
            case HomeStage.Scanning:
            case HomeStage.Cleaning:
                CancelCommand.Execute(null);
                break;
            case HomeStage.Ready:
                RequestCleanCommand.Execute(null);
                break;
            default:
                AnalyzeCommand.Execute(null);
                break;
        }
    }

    private void RunSecondaryAction()
    {
        if (Stage == HomeStage.Done) OpenReportCommand.Execute(Result);
        else CurrentPage = AppPage.Cleanup;
    }

    // ═════════════ Gráficos ═════════════

    /// <summary>Segmentos do gráfico da tela inicial: todas as categorias com espaço recuperável.</summary>
    public IReadOnlyList<SunburstSegment> Segments => BuildSegments(Categories.Where(c => c.ScannedBytes > 0));

    /// <summary>Segmentos do gráfico da revisão: apenas o que está marcado.</summary>
    public IReadOnlyList<SunburstSegment> SelectedSegments => BuildSegments(Categories.Where(c => c.IsSelected && c.ScannedBytes > 0));

    private static IReadOnlyList<SunburstSegment> BuildSegments(IEnumerable<CategoryViewModel> source) =>
        source.OrderBy(c => c.Category.Group).ThenByDescending(c => c.ScannedBytes)
              .Select(c => new SunburstSegment(c.Name, ByteFormat.Format(c.ScannedBytes), c.ScannedBytes, c.GroupColor))
              .ToList();

    public System.Collections.ObjectModel.ObservableCollection<GroupSummaryViewModel> GroupSummaries { get; } = [];

    private void UpdateGroupSummaries()
    {
        if (GroupSummaries.Count == 0)
            foreach (var g in Categories.GroupBy(c => c.Category.Group).OrderBy(g => g.Key))
                GroupSummaries.Add(new GroupSummaryViewModel(g.Key, g.Count()));

        var total = Math.Max(1, TotalFoundBytes);
        foreach (var g in GroupSummaries)
        {
            var bytes = Categories.Where(c => c.Category.Group == g.Group).Sum(c => c.ScannedBytes);
            g.Bytes = bytes;
            g.Fraction = HasScanResults || IsScanning ? (double)bytes / total : 0;
        }
    }

    public IReadOnlyList<HistoryBarViewModel> HistoryBars
    {
        get
        {
            var recent = History.Take(14).Reverse().ToList();
            var max = Math.Max(1, recent.Count > 0 ? recent.Max(h => h.Report.BytesFreed) : 1);
            return recent.Select((h, i) => new HistoryBarViewModel(
                h.Report.Date.ToString("dd/MM"), h.FreedText,
                Math.Max(0.02, (double)h.Report.BytesFreed / max), i == recent.Count - 1)).ToList();
        }
    }

    public double TotalFreedAllTimeBytes => History.Sum(h => (double)h.Report.BytesFreed);
    public double LargestCleanupBytes => History.Count > 0 ? History.Max(h => h.Report.BytesFreed) : 0;
    public double AverageCleanupBytes => History.Count > 0 ? History.Average(h => h.Report.BytesFreed) : 0;

    public string LargestCleanupText => History.Count > 0
        ? ByteFormat.Format(History.Max(h => h.Report.BytesFreed))
        : "—";

    public string AverageCleanupText => History.Count > 0
        ? ByteFormat.Format((long)History.Average(h => h.Report.BytesFreed))
        : "—";

    private void RaiseVisuals()
    {
        var max = Math.Max(1, Categories.Count > 0 ? Categories.Max(c => c.ScannedBytes) : 1);
        foreach (var c in Categories) c.SizeFraction = (double)c.ScannedBytes / max;

        OnPropertyChanged(nameof(Stage));
        OnPropertyChanged(nameof(HeroValue));
        OnPropertyChanged(nameof(HeroCaption));
        OnPropertyChanged(nameof(HeroEyebrow));
        OnPropertyChanged(nameof(HeroHeadline));
        OnPropertyChanged(nameof(HeroSubtitle));
        OnPropertyChanged(nameof(PrimaryActionText));
        OnPropertyChanged(nameof(SecondaryActionText));
        OnPropertyChanged(nameof(HasSecondaryAction));
        OnPropertyChanged(nameof(IsPrimaryDanger));
        OnPropertyChanged(nameof(Segments));
        OnPropertyChanged(nameof(SelectedSegments));
        UpdateGroupSummaries();
        OnPropertyChanged(nameof(LargestCleanupText));
        OnPropertyChanged(nameof(AverageCleanupText));
    }

    // ═════════════ Paleta de comandos ═════════════

    private IEnumerable<PaletteItem> BuildPaletteItems()
    {
        void Go(AppPage page) => CurrentPage = page;

        yield return new PaletteItem("Analisar o sistema", "Mede tudo sem apagar nada", "", "F5", () => AnalyzeCommand.Execute(null), "scan escanear verificar");
        yield return new PaletteItem("Limpar agora", $"{SelectedSummary} · {SelectedBytesText}", "", "Ctrl+Enter", () => RequestCleanCommand.Execute(null), "executar remover");
        yield return new PaletteItem("Ir para Visão geral", "Tela inicial", "", "Ctrl+1", () => Go(AppPage.Dashboard), "inicio home painel");
        yield return new PaletteItem("Ir para Revisão", "Lista completa de categorias", "", "Ctrl+2", () => Go(AppPage.Cleanup), "limpeza categorias");
        yield return new PaletteItem("Ir para Histórico", "Limpezas anteriores e relatórios", "", "Ctrl+3", () => Go(AppPage.History), "relatorios");
        yield return new PaletteItem("Modo rápido", $"{QuickCount} categorias seguras", "", "", () => Preset = CleanupPreset.Quick, "preset");
        yield return new PaletteItem("Modo completo", $"{CompleteCount} categorias, inclui Windows Update e DISM", "", "", () => Preset = CleanupPreset.Complete, "preset");
        yield return new PaletteItem("Marcar tudo", "Seleciona todas as categorias", "", "", () => SelectAllCommand.Execute(null));
        yield return new PaletteItem("Desmarcar tudo", "Limpa a seleção", "", "", () => SelectNoneCommand.Execute(null));
        yield return new PaletteItem(SkipRecentFiles ? "Desativar: preservar arquivos recentes" : "Ativar: preservar arquivos recentes",
            "Temporários das últimas 24h", "", "", () => SkipRecentFiles = !SkipRecentFiles, "opcao 24h");
        yield return new PaletteItem(AllUsers ? "Limpar só a minha conta" : "Limpar todas as contas da máquina",
            ScopeSummary, "\uE716", "", () => AllUsers = !AllUsers, "usuarios todos perfis contas");
        yield return new PaletteItem(CreateRestorePoint ? "Desativar: ponto de restauração" : "Ativar: ponto de restauração",
            "Cria um antes de limpar", "", "", () => CreateRestorePoint = !CreateRestorePoint, "opcao backup");
        foreach (var disk in Disks)
        {
            var d = disk;
            yield return new PaletteItem(
                (d.IsSelected ? "Excluir da limpeza o disco " : "Incluir na limpeza o disco ") + d.Letter,
                $"{d.Name} · {d.SizeText}", "", "",
                () => { if (IsIdle) d.IsSelected = !d.IsSelected; },
                "disco hd ssd unidade volume");
        }
        yield return new PaletteItem("Verificar atualizações", "Procura uma versão nova no GitHub", "", "", () => _ = CheckForUpdateAsync(manual: true), "update atualizar versao nova release baixar");
        yield return new PaletteItem("Sobre o CleanerPro", $"Versão, recursos e autor · {AuthorName}", "\uE946", "", () => ShowAbout = true, "about info creditos autor");
        yield return new PaletteItem("GitHub do autor", GitHubUrl, "\uE774", "", () => OpenInBrowser(GitHubUrl), "bruno siqueira codigo");
        yield return new PaletteItem("LinkedIn do autor", LinkedInUrl, "\uE774", "", () => OpenInBrowser(LinkedInUrl), "bruno siqueira perfil");
        yield return new PaletteItem("Abrir Armazenamento do Windows", "Configurações do sistema", "", "", () => OpenStorageSettingsCommand.Execute(null), "settings");
        yield return new PaletteItem("Abrir pasta de logs", AppPaths.LogsDir, "", "", () => OpenLogsFolderCommand.Execute(null));
        yield return new PaletteItem("Abrir pasta de relatórios", AppPaths.ReportsDir, "", "", () => OpenReportsFolderCommand.Execute(null));

        foreach (var c in Categories)
        {
            var cat = c;
            yield return new PaletteItem(
                (cat.IsSelected ? "Excluir da limpeza: " : "Incluir na limpeza: ") + cat.Name,
                $"{cat.GroupName} · {cat.SizeText}", cat.Glyph, "",
                () => { if (IsIdle) cat.IsSelected = !cat.IsSelected; },
                "categoria marcar desmarcar");
        }
    }
}
