namespace CleanerPro.Core;

public enum LogLevel { Info, Success, Warning, Error }

public sealed record LogEntry(DateTime Time, LogLevel Level, string Message);

public static class AppPaths
{
    /// <summary>A variável CLEANERPRO_DATA troca a pasta de dados (usada pelo modo demo e pelos testes).</summary>
    public static string DataRoot { get; } = Environment.GetEnvironmentVariable("CLEANERPRO_DATA") is { Length: > 0 } custom ? custom : Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "CleanerPro");

    /// <summary>Pasta usada pelas versões anteriores (nome antigo do produto).</summary>
    private static string LegacyDataRoot => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Windows" + "CleanerPro");

    private static bool _migrated;

    /// <summary>Leva histórico e logs da pasta antiga para a nova, uma única vez.</summary>
    private static void MigrateLegacyData()
    {
        if (_migrated) return;
        _migrated = true;
        try
        {
            if (Directory.Exists(LegacyDataRoot) && !Directory.Exists(DataRoot))
                Directory.Move(LegacyDataRoot, DataRoot);
        }
        catch { /* se falhar, começa com a pasta nova vazia */ }
    }

    public static string LogsDir => Path.Combine(DataRoot, "Logs");
    public static string ReportsDir => Path.Combine(DataRoot, "Relatorios");

    public static void Ensure()
    {
        MigrateLegacyData();
        Directory.CreateDirectory(LogsDir);
        Directory.CreateDirectory(ReportsDir);
    }
}

public sealed class AppLogger
{
    private readonly object _sync = new();

    public AppLogger(string directory)
    {
        Directory.CreateDirectory(directory);
        FilePath = Path.Combine(directory, $"Limpeza_{DateTime.Now:yyyy-MM-dd_HH-mm-ss}.log");
        CleanupOldLogs(directory, keep: 30);
    }

    public string FilePath { get; }

    public event Action<LogEntry>? EntryAdded;

    public void Info(string message) => Write(LogLevel.Info, message);
    public void Success(string message) => Write(LogLevel.Success, message);
    public void Warning(string message) => Write(LogLevel.Warning, message);
    public void Error(string message) => Write(LogLevel.Error, message);

    /// <summary>Só no arquivo, não na lista de atividade da tela (linhas repetitivas, como pastas vazias).</summary>
    public void Detail(string message) => Append(new LogEntry(DateTime.Now, LogLevel.Info, message));

    public void Write(LogLevel level, string message)
    {
        var entry = new LogEntry(DateTime.Now, level, message);
        Append(entry);
        EntryAdded?.Invoke(entry);
    }

    private void Append(LogEntry entry)
    {
        lock (_sync)
        {
            try
            {
                File.AppendAllText(FilePath, $"[{entry.Time:yyyy-MM-dd HH:mm:ss}] [{entry.Level.ToString().ToUpperInvariant(),-7}] {entry.Message}{Environment.NewLine}");
            }
            catch { /* o log nunca deve derrubar a limpeza */ }
        }
    }

    private static void CleanupOldLogs(string directory, int keep)
    {
        try
        {
            foreach (var old in new DirectoryInfo(directory).GetFiles("Limpeza_*.log")
                         .OrderByDescending(f => f.CreationTimeUtc).Skip(keep))
                old.Delete();
        }
        catch { /* ignorado */ }
    }
}
