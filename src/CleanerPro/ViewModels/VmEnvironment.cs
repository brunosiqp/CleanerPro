using CleanerPro.Core;

namespace CleanerPro.ViewModels;

/// <summary>
/// De onde o <see cref="MainViewModel"/> lê o computador (discos e contas). No app é a máquina real;
/// os testes e o modo demo informam valores fixos, sem tocar em nada do sistema.
/// </summary>
public sealed record VmEnvironment(Func<IReadOnlyList<DiskVolume>> Volumes, IReadOnlyList<string> Profiles)
{
    public static VmEnvironment Real() => new(
        VolumeCatalog.Detect,
        PathUtil.Profiles(allUsers: true).Select(p => p.Name).ToList());
}
