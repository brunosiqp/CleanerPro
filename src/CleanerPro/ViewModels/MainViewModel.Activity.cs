using System.Collections.Concurrent;
using System.Windows;
using System.Windows.Shell;
using System.Windows.Threading;
using CleanerPro.Core;

namespace CleanerPro.ViewModels;

/// <summary>
/// Sinais de vida durante a análise e a limpeza: há quanto tempo a etapa atual está rodando, quantos itens já
/// foram verificados e, quando nada muda por um tempo, um aviso explicando a espera. Também entrega o log à
/// tela em lotes, para milhares de linhas não travarem a janela.
/// </summary>
public sealed partial class MainViewModel
{
    /// <summary>Sem nenhuma novidade por este tempo, a tela passa a explicar a espera.</summary>
    internal static readonly TimeSpan StallAfter = TimeSpan.FromSeconds(20);

    /// <summary>Depois disso parado, o aviso sugere cancelar e mandar o log (etapas sem duração conhecida).</summary>
    internal static readonly TimeSpan GiveUpAfter = TimeSpan.FromMinutes(15);

    /// <summary>O mesmo, para etapas que sabidamente demoram (DISM, Windows.old).</summary>
    internal static readonly TimeSpan GiveUpAfterLongStep = TimeSpan.FromMinutes(45);

    private long _itemsSeen; // incrementado pela thread de fundo
    private long _itemsAtStepStart;
    private long _itemsAtLastCheck;
    private DateTime _runStartedAt;
    private DateTime _stepStartedAt;
    private DateTime _lastActivityAt;
    private bool _tracking;

    private readonly ConcurrentQueue<LogEntry> _pendingLog = new();
    private int _logFlushScheduled;

    private string _activityText = "";
    /// <summary>"1 min 05 s nesta etapa · 3.412 itens verificados · 4 min 10 s no total".</summary>
    public string ActivityText { get => _activityText; private set => SetProperty(ref _activityText, value); }

    private string _stepHint = "";
    /// <summary>Por que a etapa atual pode demorar (vazio quando ela costuma ser rápida).</summary>
    public string StepHint
    {
        get => _stepHint;
        private set { if (SetProperty(ref _stepHint, value)) OnPropertyChanged(nameof(HasStepHint)); }
    }
    public bool HasStepHint => StepHint.Length > 0;

    private string _stallText = "";
    /// <summary>Aviso de espera, preenchido quando nada muda há <see cref="StallAfter"/>.</summary>
    public string StallText
    {
        get => _stallText;
        private set
        {
            if (!SetProperty(ref _stallText, value)) return;
            OnPropertyChanged(nameof(IsStalled));
            OnPropertyChanged(nameof(TaskbarState));
        }
    }
    public bool IsStalled => StallText.Length > 0;

    /// <summary>Barra de tarefas: verde trabalhando, amarela esperando o Windows, nada parado.</summary>
    public TaskbarItemProgressState TaskbarState =>
        !IsBusy ? TaskbarItemProgressState.None : IsStalled ? TaskbarItemProgressState.Paused : TaskbarItemProgressState.Normal;

    private void OnPathSeen(string path)
    {
        _latestPath = path;
        Interlocked.Increment(ref _itemsSeen);
    }

    internal void StartTracking()
    {
        _runStartedAt = _env.Clock();
        _tracking = true;
        BeginStep(null);
    }

    private void StopTracking()
    {
        _tracking = false;
        ActivityText = "";
        StepHint = "";
        StallText = "";
    }

    /// <summary>Uma etapa nova começou: zera o relógio e o contador da etapa.</summary>
    internal void BeginStep(string? hint)
    {
        var now = _env.Clock();
        _stepStartedAt = now;
        _lastActivityAt = now;
        _itemsAtStepStart = _itemsAtLastCheck = Interlocked.Read(ref _itemsSeen);
        // O último arquivo da etapa anterior não fica na tela: no DISM, que não informa arquivos, ele ficava
        // ali o tempo todo e parecia que o app tinha travado nele.
        _latestPath = null;
        CurrentPath = "";
        StepHint = hint ?? "";
        StallText = "";
        UpdateHeartbeat();
    }

    internal void MarkActivity() => _lastActivityAt = _env.Clock();

    /// <summary>Recalculado a cada tique do relógio da tela (e nos testes, com um relógio falso).</summary>
    internal void UpdateHeartbeat()
    {
        if (!_tracking) return;
        var now = _env.Clock();
        var items = Interlocked.Read(ref _itemsSeen);
        if (items != _itemsAtLastCheck)
        {
            _itemsAtLastCheck = items;
            _lastActivityAt = now;
        }

        var inStep = now - _stepStartedAt;
        var total = now - _runStartedAt;
        var stepItems = items - _itemsAtStepStart;
        var parts = new List<string> { $"{Durations.Short(inStep)} nesta etapa" };
        if (stepItems > 0) parts.Add(stepItems == 1 ? "1 item verificado" : $"{stepItems:N0} itens verificados");
        if (total - inStep >= TimeSpan.FromSeconds(1)) parts.Add($"{Durations.Short(total)} no total");
        ActivityText = string.Join(" · ", parts);

        var quiet = now - _lastActivityAt;
        StallText = quiet >= StallAfter ? StallMessage(quiet) : "";
    }

    private string StallMessage(TimeSpan quiet)
    {
        var expected = HasStepHint;
        var why = expected
            ? "Nesta etapa isso é esperado."
            : "O Windows está demorando para responder (arquivos grandes ou em uso, disco lento ou muitas contas).";
        var text = $"Sem novidades há {Durations.Short(quiet)}. {why} O CleanerPro continua trabalhando: não feche o programa.";
        if (quiet >= (expected ? GiveUpAfterLongStep : GiveUpAfter))
            text += " Se continuar assim, clique em Cancelar e envie o arquivo de log (botão Logs, em Atividade) para o suporte.";
        return text;
    }

    // ───────────────────────── Log em lotes ─────────────────────────

    private void QueueLog(LogEntry entry)
    {
        var dispatcher = Application.Current?.Dispatcher;
        if (dispatcher is null) return;
        _pendingLog.Enqueue(entry);
        if (Interlocked.Exchange(ref _logFlushScheduled, 1) == 0)
            dispatcher.InvokeAsync(FlushLog, DispatcherPriority.Background);
    }

    /// <summary>Roda abaixo da prioridade de desenho e de clique: a janela continua respondendo.</summary>
    private void FlushLog()
    {
        Interlocked.Exchange(ref _logFlushScheduled, 0);
        var batch = new List<LogEntry>();
        while (_pendingLog.TryDequeue(out var e)) batch.Add(e);
        if (batch.Count == 0) return;

        MarkActivity();
        if (batch.Count >= MaxLogEntries) LogEntries.Clear();
        foreach (var e in batch.Skip(Math.Max(0, batch.Count - MaxLogEntries))) AddLog(e);
    }
}
