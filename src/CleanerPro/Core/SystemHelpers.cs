using System.Diagnostics;
using System.Globalization;
using System.ServiceProcess;

namespace CleanerPro.Core;

public static class ByteFormat
{
    private static readonly string[] Units = ["B", "KB", "MB", "GB", "TB"];

    public static string Format(long bytes)
    {
        if (bytes <= 0) return "0 B";
        double value = bytes;
        int unit = 0;
        while (value >= 1024 && unit < Units.Length - 1)
        {
            value /= 1024;
            unit++;
        }
        var format = unit == 0 ? "0" : value >= 100 ? "0" : value >= 10 ? "0.#" : "0.##";
        return value.ToString(format, CultureInfo.CurrentCulture) + " " + Units[unit];
    }
}

public static class DiskInfo
{
    public static string SystemDriveRoot => Path.GetPathRoot(Environment.SystemDirectory) ?? @"C:\";

    public static (long Total, long Free, string Label) GetSystemDrive()
    {
        try
        {
            var drive = new DriveInfo(SystemDriveRoot);
            var label = string.IsNullOrWhiteSpace(drive.VolumeLabel) ? "Disco local" : drive.VolumeLabel;
            return (drive.TotalSize, drive.AvailableFreeSpace, label);
        }
        catch
        {
            return (0, 0, "Disco local");
        }
    }

    public static long FreeBytes => GetSystemDrive().Free;
}

public static class ProcessDetector
{
    public static IReadOnlyList<string> RunningAmong(IEnumerable<string> processNames)
    {
        var running = new List<string>();
        foreach (var name in processNames)
        {
            Process[] list = [];
            try
            {
                list = Process.GetProcessesByName(name);
                if (list.Length > 0) running.Add(name);
            }
            catch { /* ignorado */ }
            finally
            {
                foreach (var p in list) p.Dispose();
            }
        }
        return running;
    }
}

public static class ProcessRunner
{
    public static int Run(string file, string args, AppLogger log, TimeSpan timeout)
    {
        try
        {
            var psi = new ProcessStartInfo(file, args)
            {
                UseShellExecute = false,
                CreateNoWindow = true,
                RedirectStandardOutput = true,
                RedirectStandardError = true
            };
            using var p = Process.Start(psi);
            if (p is null) return -1;
            var stdout = p.StandardOutput.ReadToEndAsync();
            var stderr = p.StandardError.ReadToEndAsync();
            if (!p.WaitForExit((int)timeout.TotalMilliseconds))
            {
                try { p.Kill(true); } catch { /* ignorado */ }
                log.Warning($"{Path.GetFileName(file)} excedeu o tempo limite.");
                return -1;
            }
            var err = stderr.Result.Trim();
            if (p.ExitCode != 0 && err.Length > 0) log.Warning($"{Path.GetFileName(file)}: {err}");
            _ = stdout.Result;
            return p.ExitCode;
        }
        catch (Exception ex)
        {
            log.Warning($"Falha ao executar {file}: {ex.Message}");
            return -1;
        }
    }
}

public static class ServiceManager
{
    /// <summary>Nome legível para a tela (o nome técnico fica entre parênteses).</summary>
    public static string DisplayName(string name) => name.ToLowerInvariant() switch
    {
        "wuauserv" => "Windows Update (wuauserv)",
        "bits" => "Transferência Inteligente em Segundo Plano (BITS)",
        "dosvc" => "Otimização de Entrega (DoSvc)",
        _ => name
    };

    /// <summary>Para o serviço se estiver em execução. Retorna true se ele foi parado por nós.</summary>
    public static bool StopIfRunning(string name, AppLogger log)
    {
        try
        {
            using var sc = new ServiceController(name);
            sc.Refresh();
            if (sc.Status is ServiceControllerStatus.Stopped or ServiceControllerStatus.StopPending)
                return false;
            if (!sc.CanStop)
            {
                log.Warning($"Serviço {name} não aceita ser parado agora.");
                return false;
            }
            log.Info($"Parando serviço {name}…");
            sc.Stop();
            sc.WaitForStatus(ServiceControllerStatus.Stopped, TimeSpan.FromSeconds(45));
            return true;
        }
        catch (System.ServiceProcess.TimeoutException)
        {
            log.Warning($"Tempo esgotado ao parar {name}. Ele será reiniciado ao final mesmo assim.");
            return true;
        }
        catch (Exception ex)
        {
            log.Warning($"Não foi possível parar {name}: {ex.Message}");
            return false;
        }
    }

    public static void Start(string name, AppLogger log)
    {
        try
        {
            using var sc = new ServiceController(name);
            sc.Refresh();
            if (sc.Status is ServiceControllerStatus.Running or ServiceControllerStatus.StartPending) return;
            sc.Start();
            sc.WaitForStatus(ServiceControllerStatus.Running, TimeSpan.FromSeconds(45));
            log.Info($"Serviço {name} reiniciado.");
        }
        catch (Exception ex)
        {
            log.Warning($"Não foi possível reiniciar {name}: {ex.Message}");
        }
    }
}

public static class RestorePoint
{
    public static bool Create(AppLogger log)
    {
        log.Info("Criando ponto de restauração do sistema…");
        const string script =
            "Checkpoint-Computer -Description 'CleanerPro' -RestorePointType 'MODIFY_SETTINGS' -ErrorAction Stop";
        var code = ProcessRunner.Run("powershell.exe",
            $"-NoProfile -NonInteractive -ExecutionPolicy Bypass -Command \"{script}\"",
            log, TimeSpan.FromMinutes(10));
        if (code == 0)
        {
            log.Success("Ponto de restauração criado.");
            return true;
        }
        log.Warning("Ponto de restauração não criado (a Proteção do Sistema pode estar desativada ou já existe um ponto recente).");
        return false;
    }
}
