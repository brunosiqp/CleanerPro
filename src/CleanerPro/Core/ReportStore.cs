using System.Text;
using System.Text.Json;

namespace CleanerPro.Core;

public sealed class CategoryReport
{
    public string Name { get; set; } = "";
    public string Group { get; set; } = "";
    public long Bytes { get; set; }
    public int Files { get; set; }
    public int Locked { get; set; }
    public string Outcome { get; set; } = "";
}

public sealed class DiskReport
{
    public string Root { get; set; } = "";
    public string Label { get; set; } = "";
    public long Total { get; set; }
    public long FreeBefore { get; set; }
    public long FreeAfter { get; set; }
}

public sealed class CleanupReport
{
    /// <summary>Um item por disco incluído. Relatórios antigos não têm este campo (lista vazia).</summary>
    public List<DiskReport> Disks { get; set; } = [];
    public DateTime Date { get; set; }
    public string Mode { get; set; } = "";
    public double DurationSeconds { get; set; }
    public long FreeBefore { get; set; }
    public long FreeAfter { get; set; }
    public long BytesFreed { get; set; }
    public int FilesDeleted { get; set; }
    public int LockedFiles { get; set; }
    public int DeniedFiles { get; set; }
    public int SkippedRecent { get; set; }
    public bool Cancelled { get; set; }
    public string Computer { get; set; } = "";
    public string User { get; set; } = "";
    public List<string> Profiles { get; set; } = [];
    public string? LogPath { get; set; }
    public string? TextPath { get; set; }
    public List<CategoryReport> Categories { get; set; } = [];
}

public sealed class ReportStore(string directory)
{
    private static readonly JsonSerializerOptions Json = new() { WriteIndented = true };

    public string Directory { get; } = directory;

    public void Save(CleanupReport report)
    {
        System.IO.Directory.CreateDirectory(Directory);
        var stamp = report.Date.ToString("yyyy-MM-dd_HH-mm-ss");
        report.TextPath = Path.Combine(Directory, $"Relatorio_{stamp}.txt");
        File.WriteAllText(report.TextPath, BuildText(report), Encoding.UTF8);
        File.WriteAllText(Path.Combine(Directory, $"Relatorio_{stamp}.json"), JsonSerializer.Serialize(report, Json), Encoding.UTF8);
    }

    /// <summary>Pasta das cópias sem dados pessoais, separada do histórico.</summary>
    public string AnonymizedDirectory => Path.Combine(Directory, "Anonimizados");

    /// <summary>
    /// Cópia do relatório sem nome do computador, dos usuários e dos discos, e sem caminhos de log.
    /// As contas viram "conta 1", "conta 2"… (só a quantidade importa para quem lê).
    /// </summary>
    public static CleanupReport Anonymize(CleanupReport report)
    {
        var copy = JsonSerializer.Deserialize<CleanupReport>(JsonSerializer.Serialize(report))!;
        copy.Computer = "(oculto)";
        copy.User = "(oculto)";
        copy.Profiles = [.. report.Profiles.Select((_, i) => $"conta {i + 1}")];
        copy.LogPath = null;
        copy.TextPath = null;
        foreach (var d in copy.Disks) d.Label = "";
        return copy;
    }

    /// <summary>Grava a versão anonimizada (TXT e JSON) e devolve o caminho do TXT.</summary>
    public string SaveAnonymized(CleanupReport report)
    {
        var anon = Anonymize(report);
        System.IO.Directory.CreateDirectory(AnonymizedDirectory);
        var stamp = report.Date.ToString("yyyy-MM-dd_HH-mm-ss");
        var text = Path.Combine(AnonymizedDirectory, $"Relatorio_{stamp}_anonimo.txt");
        File.WriteAllText(text, BuildText(anon), Encoding.UTF8);
        File.WriteAllText(Path.Combine(AnonymizedDirectory, $"Relatorio_{stamp}_anonimo.json"), JsonSerializer.Serialize(anon, Json), Encoding.UTF8);
        return text;
    }

    public List<CleanupReport> LoadAll(int max = 200)
    {
        var list = new List<CleanupReport>();
        if (!System.IO.Directory.Exists(Directory)) return list;
        foreach (var file in new DirectoryInfo(Directory).GetFiles("Relatorio_*.json")
                     .OrderByDescending(f => f.Name).Take(max))
        {
            try
            {
                var report = JsonSerializer.Deserialize<CleanupReport>(File.ReadAllText(file.FullName));
                if (report is null) continue;
                // Relatórios movidos de pasta (ex.: renomeação do produto): reaponta para cá.
                if (report.TextPath is { } tp && !File.Exists(tp))
                    report.TextPath = Path.Combine(Directory, Path.GetFileName(tp));
                list.Add(report);
            }
            catch { /* arquivo corrompido: ignora */ }
        }
        return list;
    }

    private static string BuildText(CleanupReport r)
    {
        var sb = new StringBuilder();
        sb.AppendLine("============================================================");
        sb.AppendLine(" CLEANERPRO - RELATÓRIO DE LIMPEZA");
        sb.AppendLine("============================================================");
        sb.AppendLine($" Data ............: {r.Date:dd/MM/yyyy HH:mm:ss}");
        sb.AppendLine($" Computador ......: {r.Computer}");
        sb.AppendLine($" Usuário .........: {r.User}");
        if (r.Profiles.Count > 0)
            sb.AppendLine($" Contas limpas ...: {string.Join(", ", r.Profiles)}");
        sb.AppendLine($" Modo ............: {r.Mode}{(r.Cancelled ? " (cancelada pelo usuário)" : "")}");
        sb.AppendLine($" Duração .........: {TimeSpan.FromSeconds(r.DurationSeconds):hh\\:mm\\:ss}");
        sb.AppendLine();
        sb.AppendLine($" Espaço livre antes ...: {ByteFormat.Format(r.FreeBefore)}");
        sb.AppendLine($" Espaço livre depois ..: {ByteFormat.Format(r.FreeAfter)}");
        sb.AppendLine($" Total liberado .......: {ByteFormat.Format(r.BytesFreed)}");
        sb.AppendLine($" Arquivos removidos ...: {r.FilesDeleted:N0}");
        sb.AppendLine($" Em uso (ignorados) ...: {r.LockedFiles:N0}");
        sb.AppendLine($" Sem permissão ........: {r.DeniedFiles:N0}");
        sb.AppendLine($" Recentes preservados .: {r.SkippedRecent:N0}");
        if (r.Disks.Count > 0)
        {
            sb.AppendLine();
            sb.AppendLine(" DISCOS (espaço livre antes → depois)");
            sb.AppendLine(" ------------------------------------------------------------");
            foreach (var d in r.Disks)
                sb.AppendLine($" {d.Root.TrimEnd('\\'),-4} {d.Label,-24} {ByteFormat.Format(d.FreeBefore),10} → {ByteFormat.Format(d.FreeAfter),10}");
        }
        sb.AppendLine();
        sb.AppendLine(" DETALHES POR CATEGORIA");
        sb.AppendLine(" ------------------------------------------------------------");
        foreach (var c in r.Categories)
            sb.AppendLine($" {c.Name,-42} {ByteFormat.Format(c.Bytes),12}  {c.Files,7:N0} arq.  {c.Outcome}");
        sb.AppendLine();
        sb.AppendLine(" Arquivos pessoais, documentos, downloads e área de trabalho");
        sb.AppendLine(" não são tocados. Arquivos em uso foram preservados.");
        if (r.LogPath is not null) sb.AppendLine($" Log detalhado: {r.LogPath}");
        sb.AppendLine();
        sb.AppendLine(" CleanerPro · Desenvolvido por Bruno Siqueira");
        return sb.ToString();
    }
}
