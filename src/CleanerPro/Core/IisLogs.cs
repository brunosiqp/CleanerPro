using System.Text.RegularExpressions;
using System.Xml;
using System.Xml.Linq;

namespace CleanerPro.Core;

/// <summary>
/// Logs do IIS e do HTTP.sys. Só a categoria "Logs do IIS" os apaga (com mais de 14 dias, e apenas arquivos
/// com nome de log). Todas as outras os preservam, mesmo que estejam redirecionados para uma pasta limpa.
/// </summary>
public static partial class IisLogs
{
    public static readonly TimeSpan Retention = TimeSpan.FromDays(14);

    // W3SVC1, FTPSVC2, SMTPSVC1… são as pastas que o IIS cria para cada site.
    [GeneratedRegex(@"^(W3SVC|FTPSVC|MSFTPSVC|SMTPSVC|NNTPSVC)\d*$|^HTTPERR$|^FailedReqLogFiles$|^inetpub$", RegexOptions.IgnoreCase)]
    private static partial Regex FolderName();

    // u_ex261208.log, u_ex26120814_x.log, ex261208.log, u_extend1.log, httperr1.log, fr000001.xml
    [GeneratedRegex(@"^(u_)?(ex|in|nc)\d{6,8}(_x)?\.log$|^u_extend\d+\.log$|^httperr\d+\.log$|^fr\d{6}\.xml$", RegexOptions.IgnoreCase)]
    private static partial Regex FileName();

    public static bool IsProtectedFile(string name) => FileName().IsMatch(name);

    public static bool IsProtectedFolderName(string name) => FolderName().IsMatch(name);

    /// <summary>Verdadeiro se qualquer trecho do caminho for uma pasta do IIS.</summary>
    public static bool IsInsideIisFolder(string path) =>
        path.Split(['\\', '/'], StringSplitOptions.RemoveEmptyEntries).Any(IsProtectedFolderName);

    /// <summary>Pastas de log definidas no applicationHost.config (quem mudou o local padrão).</summary>
    public static IReadOnlyList<string> ConfiguredDirectories(string applicationHostXml)
    {
        try
        {
            return XDocument.Parse(applicationHostXml).Descendants()
                .Where(e => e.Name.LocalName is "logFile" or "traceFailedRequestsLogging" or "centralW3CLogFile" or "centralBinaryLogFile")
                .Select(e => e.Attribute("directory")?.Value)
                .Where(d => !string.IsNullOrWhiteSpace(d))
                .Select(d => Environment.ExpandEnvironmentVariables(d!))
                // Compartilhamentos de rede ficam de fora.
                .Where(d => Path.IsPathFullyQualified(d) && !d.StartsWith(@"\\", StringComparison.Ordinal))
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .ToList();
        }
        catch (XmlException) { return []; }
    }

    /// <summary>Locais padrão em um disco.</summary>
    public static IEnumerable<string> DefaultFolders(DiskVolume v) =>
        new[] { Path.Combine(v.Root, "inetpub", "logs", "LogFiles"), Path.Combine(v.Root, "inetpub", "logs", "FailedReqLogFiles") }
            .Where(Directory.Exists);

    /// <summary>HTTPERR e as pastas configuradas no IIS deste computador.</summary>
    public static IEnumerable<string> SystemFolders()
    {
        var system = Environment.GetFolderPath(Environment.SpecialFolder.System);
        if (string.IsNullOrEmpty(system)) return [];

        var folders = new List<string> { Path.Combine(system, "LogFiles", "HTTPERR") };
        try
        {
            var config = Path.Combine(system, "inetsrv", "config", "applicationHost.config");
            if (File.Exists(config)) folders.AddRange(ConfiguredDirectories(File.ReadAllText(config)));
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { /* sem IIS ou sem permissão */ }
        return folders.Where(Directory.Exists);
    }
}

/// <summary>
/// Apaga logs do IIS antigos. Remove somente arquivos com nome de log; pastas e quaisquer outros arquivos ficam.
/// </summary>
public sealed class IisLogTarget : ICleanupTarget
{
    /// <summary>Origem das pastas; trocada apenas nos testes.</summary>
    internal Func<CleanupOptions, IEnumerable<string>> Folders { get; init; } = options =>
        VolumeCatalog.Selected(options).SelectMany(IisLogs.DefaultFolders).Concat(IisLogs.SystemFolders());

    public SweepStats Execute(CleanupContext ctx, CancellationToken ct)
    {
        var stats = new SweepStats();
        var settings = new SweepSettings(null, true, DateTime.UtcNow - IisLogs.Retention) { OnlyIisLogs = true };
        SweepRoots.Run(Folders(ctx.Options), settings, ctx, stats, ct);
        return stats;
    }
}
