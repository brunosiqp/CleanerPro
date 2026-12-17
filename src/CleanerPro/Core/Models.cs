namespace CleanerPro.Core;

public enum RiskLevel { Safe, Moderate, Advanced }

/// <summary>Menor modo de limpeza em que a categoria é marcada automaticamente.</summary>
public enum PresetLevel { Quick, Complete, Manual }

public enum CategoryGroup { System, WindowsUpdate, Browsers, Applications, Graphics, Developer }

public enum CategoryOutcome { Success, Failed, Cancelled }

public sealed class CleanupCategory
{
    public required string Id { get; init; }
    public required string Name { get; init; }
    public required string Description { get; init; }
    public required string Glyph { get; init; }
    public required CategoryGroup Group { get; init; }
    public required IReadOnlyList<ICleanupTarget> Targets { get; init; }

    public RiskLevel Risk { get; init; } = RiskLevel.Safe;
    public PresetLevel Preset { get; init; } = PresetLevel.Quick;

    /// <summary>Processos que mantêm os arquivos desta categoria em uso.</summary>
    public IReadOnlyList<string> LockingProcesses { get; init; } = [];

    /// <summary>Serviços que precisam estar parados durante a limpeza (reiniciados ao final).</summary>
    public IReadOnlyList<string> RequiredStoppedServices { get; init; } = [];

    /// <summary>O tamanho só pode ser medido depois (ex.: DISM).</summary>
    public bool SizeUnknown { get; init; }

    /// <summary>Ação sem tamanho associado (ex.: limpar cache DNS).</summary>
    public bool IsAction { get; init; }

    /// <summary>Aviso exibido na confirmação.</summary>
    public string? Note { get; init; }

    /// <summary>
    /// Quanto a etapa costuma demorar, quando passa de alguns segundos (ex.: DISM). Aparece na confirmação e
    /// durante a limpeza, para quem está olhando saber que a barra parada é esperada.
    /// </summary>
    public string? ExpectedDuration { get; init; }

    /// <summary>Detecta se o programa existe nesta máquina. Nulo = sempre disponível.</summary>
    public Func<bool>? Detect { get; init; }

    /// <summary>Disponível se o programa existir em qualquer conta da máquina.</summary>
    public bool IsAvailable()
    {
        if (Detect is null) return true;
        foreach (var profile in PathUtil.Profiles(allUsers: true))
        {
            try
            {
                using (PathUtil.UseProfile(profile))
                    if (Detect()) return true;
            }
            catch { /* perfil inacessível */ }
        }
        return false;
    }

    public static string GroupDisplayName(CategoryGroup group) => group switch
    {
        CategoryGroup.System => "Sistema",
        CategoryGroup.WindowsUpdate => "Windows Update e componentes",
        CategoryGroup.Browsers => "Navegadores",
        CategoryGroup.Applications => "Aplicativos",
        CategoryGroup.Graphics => "Placa de vídeo",
        CategoryGroup.Developer => "Desenvolvedor",
        _ => group.ToString()
    };
}

public sealed class SweepStats
{
    public long Bytes;
    public int Files;
    public int Folders;
    public int Locked;
    public int Denied;
    public int SkippedRecent;

    public void Merge(SweepStats other)
    {
        Bytes += other.Bytes;
        Files += other.Files;
        Folders += other.Folders;
        Locked += other.Locked;
        Denied += other.Denied;
        SkippedRecent += other.SkippedRecent;
    }
}

public sealed class CleanupOptions
{
    /// <summary>Não remove arquivos modificados recentemente nas pastas temporárias.</summary>
    public bool SkipRecentFiles { get; init; } = true;
    public TimeSpan RecentThreshold { get; init; } = TimeSpan.FromHours(24);
    public bool CreateRestorePoint { get; init; }
    /// <summary>Aplica as categorias por usuário a todas as contas locais, não só à atual.</summary>
    public bool AllUsers { get; init; } = true;

    /// <summary>
    /// Raízes dos discos incluídos (ex.: "C:\", "D:\"). Nulo = sem filtro por disco (comportamento anterior).
    /// A interface sempre informa o conjunto, com todos os discos fixos marcados por padrão.
    /// </summary>
    public IReadOnlySet<string>? SelectedDrives { get; init; }

    public bool IncludesDrive(string root) =>
        SelectedDrives is null || SelectedDrives.Contains(NormalizeRoot(root));

    /// <summary>Um caminho entra se ele estiver em um disco incluído. Caminhos sem letra (UNC) seguem a regra antiga.</summary>
    public bool IncludesPath(string path)
    {
        if (SelectedDrives is null) return true;
        var root = VolumeCatalog.RootOf(path);
        return root is null || root.StartsWith(@"\\", StringComparison.Ordinal) || SelectedDrives.Contains(NormalizeRoot(root));
    }

    public static HashSet<string> RootSet(IEnumerable<string> roots) =>
        new(roots.Select(NormalizeRoot), StringComparer.OrdinalIgnoreCase);

    private static string NormalizeRoot(string root)
    {
        var r = root.Replace('/', '\\');
        return r.EndsWith('\\') ? r : r + "\\";
    }
}

public sealed class CleanupContext
{
    public required CleanupOptions Options { get; init; }
    public required AppLogger Log { get; init; }
    public bool DryRun { get; init; }
    public Action<string>? ReportPath { get; init; }
    public Action<double, string>? ReportStep { get; init; }
}

/// <summary>
/// Preparing: antes das categorias (ponto de restauração, parar serviços). Finishing: depois delas (religar
/// serviços, medir os discos). Os dois abrem uma etapa nova na tela, como CategoryStarted.
/// </summary>
public enum EngineStage { Preparing, CategoryStarted, CategoryStep, CategoryCompleted, Finishing }

/// <param name="Hint">Por que a etapa pode demorar (ex.: "o Windows leva até 45 s para parar um serviço").</param>
public sealed record EngineProgress(
    int Index,
    int Total,
    CleanupCategory? Category,
    EngineStage Stage,
    string Message,
    double? Fraction = null,
    SweepStats? Stats = null,
    CategoryOutcome Outcome = CategoryOutcome.Success,
    string? Hint = null);

public sealed record CategoryResult(CleanupCategory Category, SweepStats Stats, CategoryOutcome Outcome);

public sealed class CleanupRunResult
{
    public DateTime StartedAt { get; init; }
    public TimeSpan Duration { get; set; }
    public long FreeBefore { get; init; }
    public long FreeAfter { get; set; }
    public bool Cancelled { get; set; }
    public List<CategoryResult> Categories { get; } = [];
    public List<string> Profiles { get; } = [];
    public List<DiskResult> Disks { get; } = [];
}

/// <summary>Espaço livre de um disco antes e depois da limpeza (variação medida no próprio disco).</summary>
public sealed record DiskResult(string Root, string Label, long Total, long FreeBefore, long FreeAfter)
{
    public long Delta => Math.Max(0, FreeAfter - FreeBefore);
}
