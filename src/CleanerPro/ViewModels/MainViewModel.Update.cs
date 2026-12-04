using System.Windows.Input;
using CleanerPro.Core;

namespace CleanerPro.ViewModels;

/// <summary>Aviso de versão nova: o app consulta as releases do GitHub ao abrir e mostra um aviso na barra inferior.</summary>
public sealed partial class MainViewModel
{
    public static Version CurrentVersion => typeof(MainViewModel).Assembly.GetName().Version ?? new Version(0, 0, 0);

    private UpdateInfo? _update;
    private bool _updateDismissed;

    public UpdateInfo? Update => _update;
    public bool UpdateAvailable => _update is not null && !_updateDismissed;
    public string UpdateText => _update is null ? "" : $"Nova versão {_update.Version.ToString(3)} disponível";
    public string UpdateTooltip => _update is null ? "" : $"Abre a página da versão {_update.Tag} no GitHub para baixar";

    /// <summary>A verificação em andamento (os testes aguardam por ela).</summary>
    public Task UpdateCheckTask { get; private set; } = Task.CompletedTask;

    public ICommand OpenUpdateCommand { get; private set; } = null!;
    public ICommand DismissUpdateCommand { get; private set; } = null!;

    private void InitUpdate()
    {
        OpenUpdateCommand = new RelayCommand(() => { if (_update is not null) OpenInBrowser(_update.PageUrl); });
        DismissUpdateCommand = new RelayCommand(() => { _updateDismissed = true; RaiseUpdateChanged(); });
        UpdateCheckTask = CheckForUpdateAsync(manual: false);
    }

    /// <summary>Procura uma versão nova. <paramref name="manual"/>: responde no registro mesmo quando não há nada novo.</summary>
    public async Task CheckForUpdateAsync(bool manual)
    {
        if (_env.UpdateCheck is null)
        {
            if (manual) _log.Info("Verificação de atualização desativada neste modo.");
            return;
        }

        UpdateInfo? found;
        try { found = await _env.UpdateCheck(CancellationToken.None); }
        catch (Exception) { found = null; }

        if (found is not null)
        {
            _update = found;
            _updateDismissed = false;
            _log.Info($"Versão {found.Tag} disponível (esta é a {CurrentVersion.ToString(3)}).");
        }
        else if (manual)
        {
            _log.Info($"Você está na versão mais recente ({CurrentVersion.ToString(3)}), ou o GitHub não respondeu.");
        }
        RaiseUpdateChanged();
    }

    private void RaiseUpdateChanged()
    {
        OnPropertyChanged(nameof(Update));
        OnPropertyChanged(nameof(UpdateAvailable));
        OnPropertyChanged(nameof(UpdateText));
        OnPropertyChanged(nameof(UpdateTooltip));
    }
}
