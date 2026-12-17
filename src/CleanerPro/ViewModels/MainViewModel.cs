using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Diagnostics;
using System.Windows;
using System.Windows.Data;
using System.Windows.Input;
using System.Windows.Threading;
using CleanerPro.Core;

namespace CleanerPro.ViewModels;

public enum AppPage { Dashboard, Cleanup, History }
public enum CleanupPreset { Quick, Complete, Custom }

public sealed partial class MainViewModel : ObservableObject
{
    private const int MaxLogEntries = 400;

    /// <summary>A partir de quantas contas a confirmação avisa que a limpeza demora mais (servidores, máquinas compartilhadas).</summary>
    internal const int ManyProfiles = 20;

    private readonly VmEnvironment _env;
    private readonly AppLogger _log;
    private readonly CleanupEngine _engine;
    private readonly ReportStore _reports;
    private readonly Dictionary<string, CategoryViewModel> _byId;
    private readonly DispatcherTimer _pathTimer;
    private CancellationTokenSource? _cts;
    private volatile string? _latestPath;
    private bool _applyingPreset;
    private long _runFreed;

    public MainViewModel(VmEnvironment? environment = null)
    {
        _env = environment ?? VmEnvironment.Real();
        ProfileNames = _env.Profiles;
        AppPaths.Ensure();
        _log = new AppLogger(AppPaths.LogsDir);
        _engine = new CleanupEngine(_log) { PathObserver = OnPathSeen };
        _reports = new ReportStore(AppPaths.ReportsDir);

        var categories = CategoryCatalog.Build()
            .Where(c => _env.AlwaysListed.Contains(c.Id) || c.IsAvailable())
            .Select(c => new CategoryViewModel(c))
            .ToList();
        Categories = new ObservableCollection<CategoryViewModel>(categories);
        _byId = categories.ToDictionary(c => c.Id);
        foreach (var c in categories) c.PropertyChanged += OnCategoryPropertyChanged;

        CategoriesView = CollectionViewSource.GetDefaultView(Categories);
        CategoriesView.GroupDescriptions.Add(new PropertyGroupDescription(nameof(CategoryViewModel.GroupName)));

        _log.EntryAdded += QueueLog;

        _pathTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(120) };
        _pathTimer.Tick += (_, _) =>
        {
            var p = _latestPath;
            if (p is not null) CurrentPath = p;
            UpdateHeartbeat();
        };

        AnalyzeCommand = new RelayCommand(() => _ = AnalyzeAsync(), () => !IsBusy);
        RequestCleanCommand = new RelayCommand(RequestClean, () => !IsBusy && SelectedCount > 0);
        ConfirmCleanCommand = new RelayCommand(() => _ = CleanAsync());
        CancelConfirmCommand = new RelayCommand(() => ShowConfirm = false);
        CancelCommand = new RelayCommand(Cancel, () => IsBusy);
        CloseResultCommand = new RelayCommand(() => ShowResult = false);
        SelectAllCommand = new RelayCommand(() => SetSelection(_ => true), () => !IsBusy);
        SelectNoneCommand = new RelayCommand(() => SetSelection(_ => false), () => !IsBusy);
        QuickStartCommand = new RelayCommand(QuickStart, _ => !IsBusy);
        NavigateCommand = new RelayCommand(p => { if (p is AppPage page) CurrentPage = page; });
        OpenStorageSettingsCommand = new RelayCommand(() => Open("ms-settings:storagesense"));
        OpenLogsFolderCommand = new RelayCommand(() => Open(AppPaths.LogsDir));
        OpenReportsFolderCommand = new RelayCommand(() => Open(AppPaths.ReportsDir));
        OpenReportCommand = new RelayCommand(p =>
        {
            var path = p switch
            {
                HistoryItemViewModel h => h.Report.TextPath,
                ResultViewModel r => r.Report.TextPath,
                _ => Result?.Report.TextPath
            };
            if (path is not null && File.Exists(path)) Open(path);
        });
        RefreshHistoryCommand = new RelayCommand(LoadHistory);
        ExportAnonymizedCommand = new RelayCommand(p =>
        {
            var report = p switch { HistoryItemViewModel h => h.Report, ResultViewModel r => r.Report, _ => Result?.Report };
            if (report is null) return;
            try
            {
                var path = _reports.SaveAnonymized(report);
                _log.Success($"Relatório anônimo salvo em {path}");
                Open(path);
            }
            catch (Exception ex) { _log.Warning($"Não foi possível gerar o relatório anônimo: {ex.Message}"); }
        });

        var perGroup = new Dictionary<CategoryGroup, int>();
        foreach (var c in categories)
        {
            var i = perGroup.GetValueOrDefault(c.Category.Group);
            perGroup[c.Category.Group] = i + 1;
            c.GroupColor = GroupPalette.Shade(GroupPalette.For(c.Category.Group), i);
        }
        InitVisuals();
        InitUpdate();

        ApplyPreset(CleanupPreset.Quick);
        RefreshDisk();
        LoadHistory();
        _log.Info($"CleanerPro iniciado. {Categories.Count} categorias disponíveis nesta máquina.");
    }

    // ───────────────────────── Coleções ─────────────────────────
    public ObservableCollection<CategoryViewModel> Categories { get; }
    public ICollectionView CategoriesView { get; }
    public ObservableCollection<LogEntryViewModel> LogEntries { get; } = [];
    public ObservableCollection<HistoryItemViewModel> History { get; } = [];
    public ObservableCollection<string> ConfirmWarnings { get; } = [];

    // ───────────────────────── Comandos ─────────────────────────
    public ICommand AnalyzeCommand { get; }
    public ICommand RequestCleanCommand { get; }
    public ICommand ConfirmCleanCommand { get; }
    public ICommand CancelConfirmCommand { get; }
    public ICommand CancelCommand { get; }
    public ICommand CloseResultCommand { get; }
    public ICommand SelectAllCommand { get; }
    public ICommand SelectNoneCommand { get; }
    public ICommand QuickStartCommand { get; }
    public ICommand NavigateCommand { get; }
    public ICommand OpenStorageSettingsCommand { get; }
    public ICommand OpenLogsFolderCommand { get; }
    public ICommand OpenReportsFolderCommand { get; }
    public ICommand OpenReportCommand { get; }
    public ICommand RefreshHistoryCommand { get; }
    public ICommand ExportAnonymizedCommand { get; }

    // ───────────────────────── Navegação ─────────────────────────
    private AppPage _currentPage = AppPage.Dashboard;
    public AppPage CurrentPage
    {
        get => _currentPage;
        set => SetProperty(ref _currentPage, value);
    }

    public string Greeting
    {
        get
        {
            var hour = DateTime.Now.Hour;
            var salute = hour < 12 ? "Bom dia" : hour < 18 ? "Boa tarde" : "Boa noite";
            return $"{salute}, {Environment.UserName}";
        }
    }

    public string AppVersion => "CleanerPro " + (typeof(MainViewModel).Assembly.GetName().Version?.ToString(2) ?? "5.2");

    // ───────────────────────── Modo / opções ─────────────────────────
    private CleanupPreset _preset = CleanupPreset.Quick;
    public CleanupPreset Preset
    {
        get => _preset;
        set
        {
            if (SetProperty(ref _preset, value) && value != CleanupPreset.Custom)
                ApplyPreset(value);
            OnPropertyChanged(nameof(PresetDisplay));
        }
    }

    public string PresetDisplay => Preset switch
    {
        CleanupPreset.Quick => "Rápida",
        CleanupPreset.Complete => "Completa",
        _ => "Personalizada"
    };

    private bool _skipRecentFiles = true;
    public bool SkipRecentFiles
    {
        get => _skipRecentFiles;
        set => SetProperty(ref _skipRecentFiles, value);
    }

    private bool _allUsers = true;
    /// <summary>Limpa as categorias por usuário em todas as contas da máquina.</summary>
    public bool AllUsers
    {
        get => _allUsers;
        set
        {
            if (!SetProperty(ref _allUsers, value)) return;
            OnPropertyChanged(nameof(ScopeSummary));
            OnPropertyChanged(nameof(HeroSubtitle));
            if (HasScanResults)
                StatusDetail = "Abrangência alterada. Analise de novo para atualizar os tamanhos.";
        }
    }

    /// <summary>Contas locais desta máquina (a atual primeiro).</summary>
    public IReadOnlyList<string> ProfileNames { get; }
    public int ProfileCount => ProfileNames.Count;

    public string ScopeSummary => AllUsers
        ? (ProfileCount == 1 ? "1 conta nesta máquina" : $"{ProfileCount} contas: {ProfileNamesPreview}")
        : $"Somente {Environment.UserName}";

    /// <summary>Até 3 nomes + "e mais N" — nunca a lista inteira (servidores podem ter centenas de contas).</summary>
    public string ProfileNamesPreview => ProfileNames.Count <= 3
        ? string.Join(", ", ProfileNames)
        : $"{string.Join(", ", ProfileNames.Take(3))} e mais {ProfileNames.Count - 3}";

    /// <summary>Lista completa, para o tooltip.</summary>
    public string ProfileNamesFull => string.Join(Environment.NewLine, ProfileNames);

    public string FooterScopeText => ProfileCount == 1 ? "1 conta de usuário" : $"{ProfileCount} contas de usuário";

    private bool _createRestorePoint;
    public bool CreateRestorePoint
    {
        get => _createRestorePoint;
        set => SetProperty(ref _createRestorePoint, value);
    }

    public int QuickCount => Categories.Count(c => c.Category.Preset == PresetLevel.Quick);
    public int CompleteCount => Categories.Count(c => c.Category.Preset != PresetLevel.Manual);
    public int TotalCount => Categories.Count;

    // ───────────────────────── Estado ─────────────────────────
    private bool _isScanning;
    public bool IsScanning
    {
        get => _isScanning;
        private set { if (SetProperty(ref _isScanning, value)) RaiseBusy(); }
    }

    private bool _isCleaning;
    public bool IsCleaning
    {
        get => _isCleaning;
        private set { if (SetProperty(ref _isCleaning, value)) RaiseBusy(); }
    }

    public bool IsBusy => IsScanning || IsCleaning;
    public bool IsIdle => !IsBusy;

    private double _progressValue;
    public double ProgressValue
    {
        get => _progressValue;
        private set
        {
            if (SetProperty(ref _progressValue, value)) OnPropertyChanged(nameof(ProgressFraction));
        }
    }

    private string _statusTitle = "Pronto";
    public string StatusTitle
    {
        get => _statusTitle;
        private set => SetProperty(ref _statusTitle, value);
    }

    private string _statusDetail = "Escolha um modo e clique em Analisar para ver quanto espaço pode ser liberado.";
    public string StatusDetail
    {
        get => _statusDetail;
        private set
        {
            if (SetProperty(ref _statusDetail, value)) OnPropertyChanged(nameof(HeroSubtitle));
        }
    }

    private string _currentPath = "";
    public string CurrentPath
    {
        get => _currentPath;
        private set => SetProperty(ref _currentPath, value);
    }

    private string _liveFreedText = "";
    public string LiveFreedText
    {
        get => _liveFreedText;
        private set => SetProperty(ref _liveFreedText, value);
    }

    private bool _hasScanResults;
    public bool HasScanResults
    {
        get => _hasScanResults;
        private set => SetProperty(ref _hasScanResults, value);
    }

    private bool _showConfirm;
    public bool ShowConfirm
    {
        get => _showConfirm;
        set => SetProperty(ref _showConfirm, value);
    }

    private bool _showResult;
    public bool ShowResult
    {
        get => _showResult;
        set => SetProperty(ref _showResult, value);
    }

    private ResultViewModel? _result;
    public ResultViewModel? Result
    {
        get => _result;
        private set => SetProperty(ref _result, value);
    }

    // ───────────────────────── Totais ─────────────────────────
    public int SelectedCount => Categories.Count(c => c.IsSelected);
    public long SelectedBytes => Categories.Where(c => c.IsSelected).Sum(c => c.ScannedBytes);
    public string SelectedBytesText => HasScanResults ? ByteFormat.Format(SelectedBytes) : "—";
    public string SelectedSummary => SelectedCount == 1 ? "1 categoria selecionada" : $"{SelectedCount} categorias selecionadas";

    public long TotalFoundBytes => Categories.Sum(c => c.ScannedBytes);
    public string TotalFoundText => HasScanResults ? ByteFormat.Format(TotalFoundBytes) : "—";
    public string FoundSubtitle => HasScanResults
        ? $"encontrados em {Categories.Count(c => c.ScannedBytes > 0)} categorias"
        : "Rode uma análise para medir o que pode ser removido.";

    private DateTime? _lastScan;
    public string LastScanText => _lastScan is { } t
        ? $"Última análise às {t:HH:mm}"
        : "Ainda não analisado";

    public string QuickEstimateText => Estimate(c => c.Category.Preset == PresetLevel.Quick);
    public string CompleteEstimateText => Estimate(c => c.Category.Preset != PresetLevel.Manual);
    public string CustomEstimateText => Estimate(c => c.IsSelected);

    private string Estimate(Func<CategoryViewModel, bool> filter) =>
        HasScanResults ? ByteFormat.Format(Categories.Where(filter).Sum(c => c.ScannedBytes)) : "—";

    public IReadOnlyList<TopItemViewModel> TopCategories
    {
        get
        {
            var top = Categories.Where(c => c.ScannedBytes > 0).OrderByDescending(c => c.ScannedBytes).Take(6).ToList();
            var max = top.Count > 0 ? top[0].ScannedBytes : 1;
            return top.Select(c => new TopItemViewModel(c.Name, c.Glyph, ByteFormat.Format(c.ScannedBytes), (double)c.ScannedBytes / max)).ToList();
        }
    }

    public bool HasTopCategories => Categories.Any(c => c.ScannedBytes > 0);

    // ───────────────────────── Disco ─────────────────────────
    private string _diskLabel = "";
    public string DiskLabel { get => _diskLabel; private set => SetProperty(ref _diskLabel, value); }

    private string _diskTotalText = "";
    public string DiskTotalText { get => _diskTotalText; private set => SetProperty(ref _diskTotalText, value); }

    private string _diskUsedText = "";
    public string DiskUsedText { get => _diskUsedText; private set => SetProperty(ref _diskUsedText, value); }

    private string _diskFreeText = "";
    public string DiskFreeText { get => _diskFreeText; private set => SetProperty(ref _diskFreeText, value); }

    private double _diskUsedFraction;
    public double DiskUsedFraction { get => _diskUsedFraction; private set => SetProperty(ref _diskUsedFraction, value); }

    private long _diskTotalBytes;
    private long _diskFreeBytes;
    private bool _syncingDisks;
    public double DiskRecoverableFraction => _diskTotalBytes > 0 ? Math.Min(DiskUsedFraction, (double)TotalFoundBytes / _diskTotalBytes) : 0;
    public string DiskUsedPercentText => $"{DiskUsedFraction * 100:0}%";
    public bool DiskIsCritical => DiskUsedFraction >= 0.9;

    // ───────────────────────── Histórico ─────────────────────────
    public bool HasHistory => History.Count > 0;
    public string LastCleanupTitle => History.FirstOrDefault() is { } h ? h.FreedText : "Nenhuma ainda";
    public string LastCleanupDetail => History.FirstOrDefault() is { } h
        ? $"Limpeza {h.Mode.ToLowerInvariant()} em {h.DateText} às {h.TimeText}"
        : "Execute sua primeira limpeza para ver o resultado aqui.";
    public string TotalFreedAllTimeText => ByteFormat.Format(History.Sum(h => h.Report.BytesFreed));
    public string CleanupCountText => History.Count == 1 ? "em 1 limpeza" : $"em {History.Count} limpezas";

    // ═════════════════════════ Ações ═════════════════════════

    private void QuickStart(object? parameter)
    {
        if (parameter is CleanupPreset preset) Preset = preset;
        else if (parameter is string s && Enum.TryParse<CleanupPreset>(s, out var parsed)) Preset = parsed;
        CurrentPage = AppPage.Cleanup;
        _ = AnalyzeAsync();
    }

    private async Task AnalyzeAsync()
    {
        if (IsBusy) return;
        _cts = new CancellationTokenSource();
        var ct = _cts.Token;
        _justCleaned = false;
        IsScanning = true;
        StatusTitle = "Analisando";
        ProgressValue = 0;
        _pathTimer.Start();
        StartTracking();
        _log.Info("Análise iniciada.");
        var clock = Stopwatch.StartNew();

        try
        {
            var options = BuildOptions();
            var list = Categories.ToList();
            var current = -1;
            // Criado aqui (thread da tela): os avisos da thread de fundo chegam de volta nela.
            var step = new Progress<(int Index, double Fraction, string Message)>(s =>
            {
                if (s.Index != current) return; // aviso atrasado de uma categoria que já acabou
                ProgressValue = (s.Index + s.Fraction) * 100.0 / list.Count;
                StatusDetail = $"{list[s.Index].Name} · {s.Message}";
                MarkActivity();
            });
            IProgress<(int, double, string)> report = step;

            for (int i = 0; i < list.Count; i++)
            {
                var c = list[i];
                var index = current = i;
                StatusTitle = $"Analisando · {i + 1} de {list.Count}";
                StatusDetail = c.Name;
                ProgressValue = i * 100.0 / list.Count;
                BeginStep(null);
                c.State = CategoryState.Scanning;
                try
                {
                    var stats = await _engine.ScanAsync(c.Category, options, ct, (f, m) => report.Report((index, f, m)));
                    c.SetScan(stats);
                }
                catch (OperationCanceledException)
                {
                    c.State = CategoryState.Idle;
                    throw;
                }
                catch (Exception ex)
                {
                    c.State = CategoryState.Failed;
                    _log.Warning($"Falha ao analisar {c.Name}: {ex.Message}");
                }
            }

            HasScanResults = true;
            _lastScan = DateTime.Now;
            OnPropertyChanged(nameof(LastScanText));
            ProgressValue = 100;
            StatusTitle = "Análise concluída";
            StatusDetail = $"{ByteFormat.Format(TotalFoundBytes)} podem ser liberados.";
            _log.Success($"Análise concluída em {clock.Elapsed.TotalSeconds:0.0}s: {ByteFormat.Format(TotalFoundBytes)} encontrados.");
        }
        catch (OperationCanceledException)
        {
            StatusTitle = "Análise cancelada";
            StatusDetail = "Nenhum arquivo foi removido.";
            _log.Warning("Análise cancelada pelo usuário.");
        }
        finally
        {
            _pathTimer.Stop();
            StopTracking();
            _latestPath = null;
            CurrentPath = "";
            IsScanning = false;
            UpdateRunningWarnings();
            RaiseTotals();
            RefreshDisk();
        }
    }

    private void RequestClean()
    {
        if (IsBusy || SelectedCount == 0) return;
        UpdateRunningWarnings();

        ConfirmWarnings.Clear();
        foreach (var c in Categories.Where(c => c.IsSelected))
        {
            if (c.Category.Note is { } note) ConfirmWarnings.Add($"{c.Name}: {note}");
            if (c.HasWarning) ConfirmWarnings.Add($"{c.Name} está aberto. Feche-o para uma limpeza completa.");
        }
        // Previsão: etapas que deixam a barra parada por minutos. Serviços aparecem uma vez só.
        var slow = Categories.Where(c => c.IsSelected && c.Category.ExpectedDuration is not null)
            .GroupBy(c => c.Category.ExpectedDuration!)
            .Select(g => $"Demora: {string.Join(" e ", g.Select(c => c.Name))}. {g.Key}")
            .ToList();
        foreach (var line in slow) ConfirmWarnings.Add(line);
        if (AllUsers && ProfileCount > 1)
            ConfirmWarnings.Add($"Inclui as {ProfileCount} contas da máquina ({ProfileNamesPreview}). Contas conectadas agora podem ter arquivos em uso." +
                (ProfileCount >= ManyProfiles ? " Com tantas contas, cada categoria passa por todas elas: conte alguns minutos a mais." : ""));
        if (slow.Count > 0 || (AllUsers && ProfileCount >= ManyProfiles))
            ConfirmWarnings.Add("Enquanto espera, a tela mostra há quanto tempo a etapa está rodando e avisa se o Windows demorar a responder. Não feche o programa no meio.");
        var chosenDisks = Disks.Where(d => d.IsSelected).ToList();
        if (chosenDisks.Count > 1)
            ConfirmWarnings.Add($"Inclui {chosenDisks.Count} discos: {string.Join(", ", chosenDisks.Select(d => d.Letter))}. A mesma limpeza vale para todos eles.");
        foreach (var removable in chosenDisks.Where(d => d.IsRemovable))
            ConfirmWarnings.Add($"{removable.Letter} é um disco removível (pendrive ou cartão). Confirme que é isso mesmo.");
        if (CreateRestorePoint) ConfirmWarnings.Add("Um ponto de restauração será criado antes da limpeza.");
        OnPropertyChanged(nameof(HasConfirmWarnings));
        ShowConfirm = true;
    }

    public bool HasConfirmWarnings => ConfirmWarnings.Count > 0;

    private async Task CleanAsync()
    {
        ShowConfirm = false;
        if (IsBusy) return;

        var selected = Categories.Where(c => c.IsSelected).ToList();
        if (selected.Count == 0) return;

        _cts = new CancellationTokenSource();
        IsCleaning = true;
        _runFreed = 0;
        LiveFreedText = "";
        ProgressValue = 0;
        StatusTitle = "Limpando";
        StatusDetail = "Preparando…";
        foreach (var c in selected) c.State = CategoryState.Queued;
        _pathTimer.Start();
        StartTracking();

        var progress = new Progress<EngineProgress>(OnEngineProgress);
        var mode = PresetDisplay;

        try
        {
            var result = await _engine.CleanAsync(selected.Select(c => c.Category).ToList(), BuildOptions(), progress, _cts.Token);

            // Categorias que não chegaram a rodar voltam ao estado normal.
            foreach (var c in selected.Where(c => c.State is CategoryState.Queued or CategoryState.Cleaning))
                c.State = CategoryState.Idle;

            var report = BuildReport(result, mode);
            try { _reports.Save(report); }
            catch (Exception ex) { _log.Warning($"Não foi possível salvar o relatório: {ex.Message}"); }

            Result = new ResultViewModel(report, result.Categories.Select(r =>
                new ResultCategoryViewModel(r.Category.Name, r.Category.Glyph, r.Stats.Bytes, r.Stats.Files, r.Category.IsAction)));

            ProgressValue = 100;
            StatusTitle = result.Cancelled ? "Limpeza cancelada" : "Limpeza concluída";
            StatusDetail = $"{ByteFormat.Format(report.BytesFreed)} liberados em {HistoryItemViewModel.FormatDuration(report.DurationSeconds)}.";
            _justCleaned = true;
            _lastRun = report;
            ShowResult = true;
            LoadHistory();
        }
        catch (Exception ex)
        {
            StatusTitle = "Erro na limpeza";
            StatusDetail = ex.Message;
            _log.Error($"Erro inesperado: {ex}");
        }
        finally
        {
            _pathTimer.Stop();
            StopTracking();
            _latestPath = null;
            CurrentPath = "";
            IsCleaning = false;
            RaiseTotals();
            RefreshDisk();
        }
    }

    internal void OnEngineProgress(EngineProgress p)
    {
        var vm = p.Category is null ? null : _byId.GetValueOrDefault(p.Category.Id);
        var total = Math.Max(1, p.Total);
        var cancelling = _cts?.IsCancellationRequested == true; // "Cancelando…" fica no título até o fim
        MarkActivity();

        switch (p.Stage)
        {
            case EngineStage.Preparing:
                BeginStep(p.Hint);
                if (!cancelling) StatusTitle = "Preparando";
                StatusDetail = p.Message;
                break;
            case EngineStage.Finishing:
                BeginStep(p.Hint);
                if (!cancelling) StatusTitle = "Finalizando";
                StatusDetail = p.Message;
                break;
            case EngineStage.CategoryStarted:
                BeginStep(p.Hint);
                if (vm is not null) vm.State = CategoryState.Cleaning;
                if (!cancelling) StatusTitle = $"Limpando · etapa {p.Index + 1} de {total}";
                StatusDetail = p.Message;
                ProgressValue = p.Index * 100.0 / total;
                break;
            case EngineStage.CategoryStep:
                if (p.Fraction is double f) ProgressValue = (p.Index + Math.Clamp(f, 0, 1)) * 100.0 / total;
                StatusDetail = $"{p.Category?.Name} · {p.Message}";
                break;
            case EngineStage.CategoryCompleted:
                if (vm is not null && p.Stats is not null)
                {
                    if (p.Outcome == CategoryOutcome.Cancelled) vm.State = CategoryState.Idle;
                    else vm.SetCleaned(p.Stats, p.Outcome);
                    _runFreed += p.Stats.Bytes;
                }
                ProgressValue = (p.Index + 1) * 100.0 / total;
                LiveFreedText = $"{ByteFormat.Format(_runFreed)} liberados até agora";
                RaiseVisuals();
                break;
        }
    }

    private void Cancel()
    {
        if (_cts is { IsCancellationRequested: false })
        {
            _cts.Cancel();
            StatusTitle = "Cancelando…";
            StatusDetail = IsCleaning
                ? "Finalizando a etapa atual com segurança (operações do DISM não são interrompidas)."
                : "Interrompendo a análise…";
        }
    }

    private CleanupReport BuildReport(CleanupRunResult result, string mode)
    {
        var report = new CleanupReport
        {
            Date = result.StartedAt,
            Mode = mode,
            DurationSeconds = result.Duration.TotalSeconds,
            FreeBefore = result.FreeBefore,
            FreeAfter = result.FreeAfter,
            Cancelled = result.Cancelled,
            Computer = Environment.MachineName,
            User = Environment.UserName,
            Profiles = [.. result.Profiles],
            LogPath = _log.FilePath
        };
        foreach (var d in result.Disks)
            report.Disks.Add(new DiskReport { Root = d.Root, Label = d.Label, Total = d.Total, FreeBefore = d.FreeBefore, FreeAfter = d.FreeAfter });
        foreach (var r in result.Categories)
        {
            report.BytesFreed += r.Stats.Bytes;
            report.FilesDeleted += r.Stats.Files;
            report.LockedFiles += r.Stats.Locked;
            report.DeniedFiles += r.Stats.Denied;
            report.SkippedRecent += r.Stats.SkippedRecent;
            report.Categories.Add(new CategoryReport
            {
                Name = r.Category.Name,
                Group = CleanupCategory.GroupDisplayName(r.Category.Group),
                Bytes = r.Stats.Bytes,
                Files = r.Stats.Files,
                Locked = r.Stats.Locked + r.Stats.Denied,
                Outcome = r.Outcome switch
                {
                    CategoryOutcome.Success => "OK",
                    CategoryOutcome.Failed => "ERRO",
                    _ => "CANCELADO"
                }
            });
        }
        return report;
    }

    // ═════════════════════════ Auxiliares ═════════════════════════

    internal CleanupOptions BuildOptions() => new()
    {
        SkipRecentFiles = SkipRecentFiles,
        CreateRestorePoint = CreateRestorePoint,
        AllUsers = AllUsers,
        // Sem discos detectados (falha de leitura): cai no comportamento anterior, sem filtro.
        SelectedDrives = Disks.Count == 0 ? null : CleanupOptions.RootSet(Disks.Where(d => d.IsSelected).Select(d => d.Root))
    };

    private void ApplyPreset(CleanupPreset preset)
    {
        _applyingPreset = true;
        try
        {
            foreach (var c in Categories)
            {
                c.IsSelected = preset switch
                {
                    CleanupPreset.Quick => c.Category.Preset == PresetLevel.Quick,
                    CleanupPreset.Complete => c.Category.Preset != PresetLevel.Manual,
                    _ => c.IsSelected
                };
            }
        }
        finally
        {
            _applyingPreset = false;
        }
        RaiseTotals();
    }

    private void SetSelection(Func<CategoryViewModel, bool> selector)
    {
        _applyingPreset = true;
        try { foreach (var c in Categories) c.IsSelected = selector(c); }
        finally { _applyingPreset = false; }
        SetCustomPreset();
        RaiseTotals();
    }

    private void SetCustomPreset()
    {
        if (_preset == CleanupPreset.Custom) return;
        _preset = CleanupPreset.Custom;
        OnPropertyChanged(nameof(Preset));
        OnPropertyChanged(nameof(PresetDisplay));
    }

    private void OnCategoryPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(CategoryViewModel.IsSelected))
        {
            if (!_applyingPreset)
            {
                SetCustomPreset();
                RaiseTotals();
            }
        }
        else if (e.PropertyName == nameof(CategoryViewModel.ScannedBytes))
        {
            RaiseTotals();
        }
    }

    private void UpdateRunningWarnings()
    {
        foreach (var c in Categories)
        {
            if (c.Category.LockingProcesses.Count == 0) continue;
            var running = ProcessDetector.RunningAmong(c.Category.LockingProcesses);
            c.Warning = running.Count > 0 ? "Aberto agora: feche o programa para liberar todo o espaço." : null;
        }
    }

    /// <summary>Relê os discos do computador e soma os que estão marcados. Discos novos entram marcados (pendrives, não).</summary>
    private void RefreshDisk()
    {
        _syncingDisks = true;
        try
        {
            var current = _env.Volumes();
            var byRoot = current.ToDictionary(v => v.Root, StringComparer.OrdinalIgnoreCase);

            for (int i = Disks.Count - 1; i >= 0; i--)
                if (!byRoot.ContainsKey(Disks[i].Root)) { Disks[i].PropertyChanged -= OnDiskPropertyChanged; Disks.RemoveAt(i); }

            foreach (var volume in current)
            {
                var existing = Disks.FirstOrDefault(d => string.Equals(d.Root, volume.Root, StringComparison.OrdinalIgnoreCase));
                if (existing is not null) { existing.Update(volume); continue; }
                var vm = new DiskViewModel(volume, selected: volume.Kind != VolumeKind.Removable);
                vm.PropertyChanged += OnDiskPropertyChanged;
                Disks.Add(vm);
            }
            if (Disks.Count > 0 && !Disks.Any(d => d.IsSelected)) Disks[0].IsSelected = true;
        }
        finally { _syncingDisks = false; }

        var chosen = Disks.Where(d => d.IsSelected).Select(d => d.Volume).ToList();
        long total = chosen.Sum(v => v.Total), free = chosen.Sum(v => v.Free);
        if (chosen.Count == 0)
        {
            var (t, f, _) = DiskInfo.GetSystemDrive();
            total = t; free = f;
        }
        var used = Math.Max(0, total - free);
        DiskLabel = chosen.Count switch
        {
            0 => $"Disco local ({DiskInfo.SystemDriveRoot.TrimEnd('\\')})",
            1 => chosen[0].DisplayName,
            _ => $"{chosen.Count} discos"
        };
        DiskTotalText = ByteFormat.Format(total);
        DiskFreeText = ByteFormat.Format(free);
        DiskUsedText = ByteFormat.Format(used);
        _diskTotalBytes = total;
        _diskFreeBytes = free;
        DiskUsedFraction = total > 0 ? (double)used / total : 0;
        OnPropertyChanged(nameof(DiskRecoverableFraction));
        OnPropertyChanged(nameof(DiskUsedPercentText));
        OnPropertyChanged(nameof(DiskIsCritical));
        OnPropertyChanged(nameof(DisksSummary));
        OnPropertyChanged(nameof(HasMultipleDisks));
        OnPropertyChanged(nameof(HeroValue));
        OnPropertyChanged(nameof(HeroSubtitle));
    }

    private void OnDiskPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (_syncingDisks || e.PropertyName != nameof(DiskViewModel.IsSelected) || sender is not DiskViewModel changed) return;

        // Pelo menos um disco precisa ficar marcado.
        if (!Disks.Any(d => d.IsSelected)) { changed.IsSelected = true; return; }

        RefreshDisk();
        if (HasScanResults)
            StatusDetail = "Discos alterados. Analise de novo para atualizar os tamanhos.";
    }

    /// <summary>Todos os discos que o app enxerga neste computador (fixos e removíveis).</summary>
    public ObservableCollection<DiskViewModel> Disks { get; } = [];
    public bool HasMultipleDisks => Disks.Count > 1;

    public string DisksSummary
    {
        get
        {
            var chosen = Disks.Count(d => d.IsSelected);
            return Disks.Count <= 1 ? "1 disco neste computador"
                 : chosen == Disks.Count ? $"Todos os {Disks.Count} discos"
                 : $"{chosen} de {Disks.Count} discos";
        }
    }

    /// <summary>Trecho do subtítulo da Visão geral: só aparece quando há mais de um disco marcado.</summary>
    private string DisksScopeSuffix
    {
        get
        {
            var chosen = Disks.Count(d => d.IsSelected);
            return chosen > 1 ? $" e {chosen} discos" : "";
        }
    }

    private void LoadHistory()
    {
        History.Clear();
        try
        {
            foreach (var r in _reports.LoadAll()) History.Add(new HistoryItemViewModel(r));
        }
        catch (Exception ex)
        {
            _log.Warning($"Não foi possível carregar o histórico: {ex.Message}");
        }
        OnPropertyChanged(nameof(HasHistory));
        OnPropertyChanged(nameof(LastCleanupTitle));
        OnPropertyChanged(nameof(LastCleanupDetail));
        OnPropertyChanged(nameof(TotalFreedAllTimeText));
        OnPropertyChanged(nameof(CleanupCountText));
        OnPropertyChanged(nameof(CleanupCount));
        OnPropertyChanged(nameof(HistoryBars));
        OnPropertyChanged(nameof(TotalFreedAllTimeBytes));
        OnPropertyChanged(nameof(LargestCleanupBytes));
        OnPropertyChanged(nameof(AverageCleanupBytes));
    }

    public int CleanupCount => History.Count;

    private void AddLog(LogEntry entry)
    {
        LogEntries.Add(new LogEntryViewModel(entry));
        while (LogEntries.Count > MaxLogEntries) LogEntries.RemoveAt(0);
    }

    private void RaiseTotals()
    {
        OnPropertyChanged(nameof(SelectedCount));
        OnPropertyChanged(nameof(SelectedBytes));
        OnPropertyChanged(nameof(SelectedBytesText));
        OnPropertyChanged(nameof(SelectedSummary));
        OnPropertyChanged(nameof(TotalFoundBytes));
        OnPropertyChanged(nameof(TotalFoundText));
        OnPropertyChanged(nameof(FoundSubtitle));
        OnPropertyChanged(nameof(DiskRecoverableFraction));
        OnPropertyChanged(nameof(QuickEstimateText));
        OnPropertyChanged(nameof(CompleteEstimateText));
        OnPropertyChanged(nameof(CustomEstimateText));
        OnPropertyChanged(nameof(TopCategories));
        OnPropertyChanged(nameof(HasTopCategories));
        RaiseVisuals();
        CommandManager.InvalidateRequerySuggested();
    }

    private void RaiseBusy()
    {
        OnPropertyChanged(nameof(IsBusy));
        OnPropertyChanged(nameof(IsIdle));
        OnPropertyChanged(nameof(TaskbarState));
        RaiseVisuals();
        CommandManager.InvalidateRequerySuggested();
    }

    private void Open(string target)
    {
        try
        {
            Process.Start(new ProcessStartInfo(target) { UseShellExecute = true });
        }
        catch (Exception ex)
        {
            _log.Warning($"Não foi possível abrir {target}: {ex.Message}");
        }
    }
}
