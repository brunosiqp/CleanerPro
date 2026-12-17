using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using CleanerPro.Core;
using CleanerPro.ViewModels;

// A pasta de dados do app é trocada ANTES de qualquer uso, para não escrever em %LOCALAPPDATA%\CleanerPro.
var dataDir = Path.Combine(Path.GetTempPath(), "cp_ui_" + Guid.NewGuid().ToString("N"));
Environment.SetEnvironmentVariable("CLEANERPRO_DATA", dataDir);

return Tests.Run(dataDir);

static class Tests
{
    private const long GB = 1024L * 1024 * 1024;
    private static int _fail;

    private static void Check(bool ok, string name)
    {
        Console.WriteLine($"{(ok ? "PASS" : "FAIL")}  {name}");
        if (!ok) _fail++;
    }

    private static VmEnvironment Env(params DiskVolume[] volumes) =>
        new(() => volumes, ["ana", "bruno", "carlos", "marina", "paulo"]);

    private static readonly DiskVolume C = new(@"C:\", "Windows", 500 * GB, 100 * GB, VolumeKind.System);
    private static readonly DiskVolume D = new(@"D:\", "Dados", 1000 * GB, 400 * GB, VolumeKind.Fixed);
    private static readonly DiskVolume F = new(@"F:\", "", 32 * GB, 20 * GB, VolumeKind.Removable);

    [STAThread]
    public static int Run(string dataDir)
    {
        try
        {
            // ── Vários discos ──
            var vm = new MainViewModel(Env(C, D, F));
            Check(vm.Disks.Count == 3, "all three disks listed");
            Check(vm.Disks.Single(d => d.Letter == "C:").IsSelected && vm.Disks.Single(d => d.Letter == "D:").IsSelected, "fixed disks start selected");
            Check(!vm.Disks.Single(d => d.Letter == "F:").IsSelected, "removable disk starts unselected");
            Check(vm.HasMultipleDisks, "multiple disks flagged");
            Check(vm.DisksSummary == "2 de 3 discos", $"summary says 2 of 3 ({vm.DisksSummary})");

            // Totais somam só os discos marcados
            Check(vm.DiskLabel == "2 discos", $"label counts selected disks ({vm.DiskLabel})");
            Check(vm.DiskTotalText == ByteFormat.Format(1500 * GB), $"total sums C+D ({vm.DiskTotalText})");
            Check(vm.DiskFreeText == ByteFormat.Format(500 * GB), $"free sums C+D ({vm.DiskFreeText})");
            Check(vm.DiskUsedText == ByteFormat.Format(1000 * GB), $"used sums C+D ({vm.DiskUsedText})");

            // Opções enviadas ao motor
            var opts = vm.BuildOptions();
            Check(opts.SelectedDrives is { Count: 2 } && opts.IncludesDrive(@"C:\") && opts.IncludesDrive(@"D:\") && !opts.IncludesDrive(@"F:\"),
                "options carry exactly the selected drives");

            // Desmarcar/marcar
            vm.Disks.Single(d => d.Letter == "D:").IsSelected = false;
            Check(vm.DisksSummary == "1 de 3 discos" && vm.DiskLabel == "Windows (C:)", $"unchecking D updates summary and label ({vm.DisksSummary} / {vm.DiskLabel})");
            Check(vm.DiskTotalText == ByteFormat.Format(500 * GB), "total follows selection");
            vm.Disks.Single(d => d.Letter == "C:").IsSelected = false;
            Check(vm.Disks.Single(d => d.Letter == "C:").IsSelected, "the last selected disk cannot be unchecked");
            Check(vm.BuildOptions().SelectedDrives!.Count == 1, "still one drive in options");

            // Confirmação avisa sobre vários discos e removíveis
            vm.Disks.Single(d => d.Letter == "D:").IsSelected = true;
            vm.Disks.Single(d => d.Letter == "F:").IsSelected = true;
            vm.RequestCleanCommand.Execute(null);
            Check(vm.ShowConfirm, "confirmation dialog opens");
            Check(vm.ConfirmWarnings.Any(w => w.Contains("3 discos") && w.Contains("C:") && w.Contains("D:") && w.Contains("F:")), "confirmation lists all selected disks");
            Check(vm.ConfirmWarnings.Any(w => w.Contains("F:") && w.Contains("removível")), "confirmation warns about the removable disk");
            vm.CancelConfirmCommand.Execute(null);

            // Um disco só: sem lista, sem aviso
            var single = new MainViewModel(Env(C));
            Check(!single.HasMultipleDisks, "single disk: no disk list");
            Check(single.BuildOptions().SelectedDrives is { Count: 1 }, "single disk: one drive in options");
            single.RequestCleanCommand.Execute(null);
            Check(!single.ConfirmWarnings.Any(w => w.Contains("discos")), "single disk: no multi-disk warning");

            // Discos que somem e voltam (pendrive removido): a seleção dos demais é mantida
            var present = new List<DiskVolume> { C, D, F };
            var dynamic = new MainViewModel(new VmEnvironment(() => present.ToList(), ["ana"]));
            dynamic.Disks.Single(d => d.Letter == "D:").IsSelected = false;
            present.Remove(F);
            dynamic.AnalyzeCommand.CanExecute(null);
            RefreshViaPublicPath(dynamic);
            Check(dynamic.Disks.Count == 2, "removed drive disappears from the list");
            Check(!dynamic.Disks.Single(d => d.Letter == "D:").IsSelected, "selection of the remaining disks is kept");

            // Contas fictícias aparecem no resumo
            Check(vm.ScopeSummary.Contains("ana") && vm.ProfileCount == 5, $"accounts come from the environment ({vm.ScopeSummary})");

            // Relatório anônimo
            var store = new ReportStore(Path.Combine(dataDir, "rel"));
            var report = new CleanupReport
            {
                Date = new DateTime(2026, 12, 1, 10, 0, 0), Computer = "SRV-REAL", User = "maria.silva",
                Profiles = ["maria.silva", "joao"], LogPath = @"C:\Users\maria.silva\log.txt", BytesFreed = 123,
                Disks = [new DiskReport { Root = @"C:\", Label = "DADOS-EMPRESA", FreeBefore = 1, FreeAfter = 2 }]
            };
            var anon = ReportStore.Anonymize(report);
            Check(anon.Computer != "SRV-REAL" && anon.User != "maria.silva" && anon.LogPath is null, "anonymized copy hides computer, user and log path");
            Check(anon.Profiles.SequenceEqual(["conta 1", "conta 2"]) && anon.Disks[0].Label == "", "accounts renumbered, disk labels removed");
            Check(anon.BytesFreed == 123, "numbers are preserved");
            var path = store.SaveAnonymized(report);
            var text = File.ReadAllText(path) + File.ReadAllText(Path.ChangeExtension(path, ".json"));
            Check(!text.Contains("SRV-REAL") && !text.Contains("maria") && !text.Contains("joao") && !text.Contains("DADOS-EMPRESA"), "saved files contain no personal data");
            Check(report.Computer == "SRV-REAL", "original report is untouched");

            // Aviso de versão nova
            var newer = new UpdateInfo(new Version(9, 9, 0), "v9.9.0", "https://github.com/brunosiqp/CleanerPro/releases/tag/v9.9.0", null);
            var withUpdate = new MainViewModel(Env(C) with { UpdateCheck = _ => Task.FromResult<UpdateInfo?>(newer) });
            withUpdate.UpdateCheckTask.GetAwaiter().GetResult();
            Check(withUpdate.UpdateAvailable && withUpdate.UpdateText.Contains("9.9.0"), "update banner shows when a newer release exists");
            withUpdate.DismissUpdateCommand.Execute(null);
            Check(!withUpdate.UpdateAvailable, "update banner can be dismissed");
            var noUpdate = new MainViewModel(Env(C) with { UpdateCheck = _ => Task.FromResult<UpdateInfo?>(null) });
            noUpdate.UpdateCheckTask.GetAwaiter().GetResult();
            Check(!noUpdate.UpdateAvailable, "no banner when up to date");
            var broken = new MainViewModel(Env(C) with { UpdateCheck = _ => throw new InvalidOperationException("rede") });
            broken.UpdateCheckTask.GetAwaiter().GetResult();
            Check(!broken.UpdateAvailable, "a failing update check never breaks the app");
            Check(!vm.UpdateAvailable && vm.UpdateCheckTask.IsCompleted, "no network call without an update checker (tests/demo)");
            withUpdate.CheckForUpdateAsync(manual: true).GetAwaiter().GetResult();
            Check(withUpdate.UpdateAvailable, "manual re-check brings the banner back");

            // Bonnie Browser: o modo demo lista a categoria em qualquer máquina, junto dos outros navegadores
            var demo = new MainViewModel(CleanerPro.DemoMode.Environment);
            var bonnie = demo.Categories.SingleOrDefault(c => c.Id == "bonnie");
            Check(bonnie is { Name: "Bonnie Browser" } && bonnie.GroupName == CleanupCategory.GroupDisplayName(CategoryGroup.Browsers),
                "demo mode lists Bonnie Browser among the browsers");
            Check(bonnie is { IsSelected: true }, "Bonnie Browser is part of the quick mode, like the other browsers");
            demo.Palette.Open();
            Check(demo.Palette.Items.Any(i => i.Title.Contains("Bonnie", StringComparison.OrdinalIgnoreCase)), "demo mode: Bonnie can be found in the command palette");
            var forced = new MainViewModel(Env(C) with { AlwaysListed = new HashSet<string> { "bonnie" } });
            Check(forced.Categories.Any(c => c.Id == "bonnie"), "a category can be listed without the program installed");

            // ── 5.7: sinais de vida e aviso de espera ──
            var now = new DateTime(2026, 12, 17, 9, 10, 0, DateTimeKind.Utc);
            var live = new MainViewModel(Env(C) with { Clock = () => now });
            Check(live.ActivityText == "" && !live.IsStalled, "no activity line while idle");
            live.StartTracking();
            Check(live.ActivityText.StartsWith("0 s nesta etapa") && !live.IsStalled, $"activity line appears when work starts ({live.ActivityText})");
            now = now.AddSeconds(25);
            live.UpdateHeartbeat();
            Check(live.ActivityText.StartsWith("25 s nesta etapa"), $"step clock keeps running even when nothing moves ({live.ActivityText})");
            Check(live.IsStalled && live.StallText.Contains("25 s") && live.StallText.Contains("não feche"), $"after 20 s quiet, the screen explains the wait ({live.StallText})");
            live.MarkActivity();
            live.UpdateHeartbeat();
            Check(!live.IsStalled, "any activity clears the waiting notice");

            typeof(MainViewModel).GetProperty(nameof(MainViewModel.CurrentPath))!.GetSetMethod(true)!.Invoke(live, [@"C:\Users\ana\AppData\Local\Temp\velho.tmp"]);
            var dismVm = live.Categories.Single(c => c.Id == "dism");
            live.OnEngineProgress(new EngineProgress(1, 5, dismVm.Category, EngineStage.CategoryStarted, dismVm.Name, Hint: dismVm.Category.ExpectedDuration));
            Check(live.StatusTitle == "Limpando · etapa 2 de 5", $"title says which step of how many ({live.StatusTitle})");
            Check(live.CurrentPath == "", "the last file of the previous step is not left on screen");
            Check(live.HasStepHint && live.StepHint.Contains("20 minutos"), "a slow step says up front how long it usually takes");
            now = now.AddMinutes(16);
            live.UpdateHeartbeat();
            Check(live.IsStalled && live.StallText.Contains("esperado") && !live.StallText.Contains("Cancelar"), "a known slow step does not suggest giving up at 16 min");
            Check(live.ActivityText.Contains("no total"), $"total time shows once there is more than one step ({live.ActivityText})");
            now = now.AddMinutes(30);
            live.UpdateHeartbeat();
            Check(live.StallText.Contains("Cancelar") && live.StallText.Contains("log"), "after 45 min quiet even a slow step suggests sending the log");

            var tempVm = live.Categories.Single(c => c.Id == "temp_user");
            live.OnEngineProgress(new EngineProgress(2, 5, tempVm.Category, EngineStage.CategoryStarted, tempVm.Name));
            Check(!live.IsStalled && !live.HasStepHint, "a new step starts with a clean slate");
            live.OnEngineProgress(new EngineProgress(2, 5, tempVm.Category, EngineStage.CategoryStep, "pasta 3 de 10", 0.5));
            Check(Math.Abs(live.ProgressValue - 50) < 0.01 && live.StatusDetail == $"{tempVm.Name} · pasta 3 de 10",
                $"bar moves inside a category ({live.ProgressValue:0.0}%, {live.StatusDetail})");
            now = now.AddMinutes(16);
            live.UpdateHeartbeat();
            Check(live.StallText.Contains("demorando para responder") && live.StallText.Contains("Cancelar"), "an unexpected long wait explains and suggests sending the log");
            live.OnEngineProgress(new EngineProgress(5, 5, null, EngineStage.Finishing, "Religando o serviço Windows Update (wuauserv)…", Hint: CleanupEngine.ServiceHint));
            Check(live.StatusTitle == "Finalizando" && live.StatusDetail.StartsWith("Religando") && live.HasStepHint && !live.IsStalled,
                "restarting services at the end is shown, not a silent 100%");
            Check(live.TaskbarState == System.Windows.Shell.TaskbarItemProgressState.None, "taskbar shows nothing while the app is idle");

            // Previsão na confirmação
            var confirm = new MainViewModel(Env(C));
            foreach (var id in new[] { "dism", "wu_download", "delivery_opt" }) confirm.Categories.Single(c => c.Id == id).IsSelected = true;
            confirm.RequestCleanCommand.Execute(null);
            Check(confirm.ConfirmWarnings.Any(w => w.StartsWith("Demora:") && w.Contains("Componentes antigos") && w.Contains("20 minutos")),
                "confirmation predicts the slow DISM step");
            Check(confirm.ConfirmWarnings.Count(w => w.Contains("serviços do Windows Update")) == 1
                && confirm.ConfirmWarnings.Any(w => w.Contains("Downloads do Windows Update e Otimização de Entrega")),
                "categories that share the same wait are announced together, once");
            Check(confirm.ConfirmWarnings.Any(w => w.Contains("Não feche o programa")), "confirmation explains the screen will keep reporting while waiting");
            var server = new MainViewModel(new VmEnvironment(() => [C], Enumerable.Range(1, 40).Select(i => $"usuario{i}").ToList()));
            server.Categories.First(c => c.Id == "temp_user").IsSelected = true;
            server.RequestCleanCommand.Execute(null);
            Check(server.ConfirmWarnings.Any(w => w.Contains("40 contas") && w.Contains("minutos a mais")), "many accounts: confirmation says it will take longer");
        }
        catch (Exception ex)
        {
            Console.WriteLine($"FAIL  unexpected exception: {ex}");
            _fail++;
        }
        finally
        {
            try { Directory.Delete(dataDir, true); } catch { /* ignorado */ }
        }

        Console.WriteLine(_fail == 0 ? "\nALL UI TESTS PASSED" : $"\n{_fail} FAILED");
        return _fail;
    }

    /// <summary>O app relê os discos depois de analisar/limpar; aqui disparamos o mesmo caminho pela paleta de seleção.</summary>
    private static void RefreshViaPublicPath(MainViewModel vm)
    {
        // Alterar uma seleção qualquer faz o ViewModel reler os discos.
        var d = vm.Disks.First(x => x.Letter == "C:");
        d.IsSelected = false; // vira true de novo (o último disco marcado não pode ser desmarcado) e dispara a releitura
    }
}
