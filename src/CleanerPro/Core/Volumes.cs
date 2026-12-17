namespace CleanerPro.Core;

public enum VolumeKind { System, Fixed, Removable }

/// <summary>Um volume (disco ou partição) visível no Windows, com letra de unidade.</summary>
public sealed record DiskVolume(string Root, string Label, long Total, long Free, VolumeKind Kind)
{
    public long Used => Math.Max(0, Total - Free);
    public double UsedFraction => Total > 0 ? (double)Used / Total : 0;
    public string Letter => Root.Length >= 2 ? Root[..2] : Root.TrimEnd('\\');
    public string DisplayName => $"{(string.IsNullOrWhiteSpace(Label) ? "Disco local" : Label)} ({Letter})";
}

public static class VolumeCatalog
{
    /// <summary>
    /// Decide se uma unidade entra na lista. Discos internos e externos que o Windows trata como fixos
    /// (HDs e SSDs, inclusive USB) entram; pendrives (removíveis) entram marcados como tal; unidades de
    /// rede, CD/DVD e RAM disks ficam de fora.
    /// </summary>
    internal static VolumeKind? Classify(DriveType type, bool isReady, bool isSystem)
    {
        if (!isReady) return null;
        if (isSystem) return VolumeKind.System;
        return type switch
        {
            DriveType.Fixed => VolumeKind.Fixed,
            DriveType.Removable => VolumeKind.Removable,
            _ => null
        };
    }

    public static IReadOnlyList<DiskVolume> Detect()
    {
        var result = new List<DiskVolume>();
        var systemRoot = DiskInfo.SystemDriveRoot;
        DriveInfo[] drives;
        try { drives = DriveInfo.GetDrives(); }
        catch { return result; }

        foreach (var drive in drives)
        {
            try
            {
                var root = drive.RootDirectory.FullName;
                var isSystem = string.Equals(root, systemRoot, StringComparison.OrdinalIgnoreCase);
                // O tipo vem antes do IsReady: perguntar se uma unidade de rede desconectada ou um leitor de CD
                // está pronto pode prender a thread por vários segundos (às vezes minutos), e elas nunca entram.
                var type = drive.DriveType;
                if (!isSystem && type is not (DriveType.Fixed or DriveType.Removable)) continue;
                var kind = Classify(type, drive.IsReady, isSystem);
                if (kind is null) continue;
                var label = string.IsNullOrWhiteSpace(drive.VolumeLabel) ? "" : drive.VolumeLabel;
                result.Add(new DiskVolume(root, label, drive.TotalSize, drive.AvailableFreeSpace, kind.Value));
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                // unidade que sumiu ou não responde durante a leitura: ignora
            }
        }

        return result.OrderBy(v => v.Kind == VolumeKind.System ? 0 : 1).ThenBy(v => v.Root, StringComparer.OrdinalIgnoreCase).ToList();
    }

    private static readonly object CacheLock = new();
    private static DateTime _cachedAt = DateTime.MinValue;
    private static IReadOnlyList<DiskVolume> _cached = [];

    /// <summary>
    /// <see cref="Detect"/> com cache de 10 s. Só para detectar se uma categoria existe: ao abrir, essa pergunta
    /// é feita uma vez por conta, e num servidor com centenas de contas isso eram centenas de leituras dos discos.
    /// A limpeza sempre usa <see cref="Detect"/>/<see cref="Selected"/>, sem cache.
    /// </summary>
    public static IReadOnlyList<DiskVolume> DetectCached()
    {
        lock (CacheLock)
        {
            if (DateTime.UtcNow - _cachedAt < TimeSpan.FromSeconds(10)) return _cached;
            _cached = Detect();
            _cachedAt = DateTime.UtcNow;
            return _cached;
        }
    }

    /// <summary>Raiz da unidade de um caminho (ex.: "D:\"), ou nulo se não houver (caminho UNC, relativo…).</summary>
    public static string? RootOf(string path)
    {
        try
        {
            var root = Path.GetPathRoot(Path.GetFullPath(path));
            return string.IsNullOrEmpty(root) ? null : root;
        }
        catch { return null; }
    }

    /// <summary>Volumes selecionados nas opções, entre os que existem agora.</summary>
    public static IReadOnlyList<DiskVolume> Selected(CleanupOptions options) =>
        Detect().Where(v => options.IncludesDrive(v.Root)).ToList();
}
