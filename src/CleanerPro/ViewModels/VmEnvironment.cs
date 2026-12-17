using CleanerPro.Core;

namespace CleanerPro.ViewModels;

/// <summary>
/// De onde o <see cref="MainViewModel"/> lê o computador (discos e contas) e a internet (versão nova).
/// No app é a máquina real; os testes e o modo demo informam valores fixos, sem tocar em nada do sistema
/// e sem acessar a rede (<paramref name="UpdateCheck"/> nulo = não procura atualização).
/// </summary>
public sealed record VmEnvironment(
    Func<IReadOnlyList<DiskVolume>> Volumes,
    IReadOnlyList<string> Profiles,
    Func<CancellationToken, Task<UpdateInfo?>>? UpdateCheck = null)
{
    /// <summary>
    /// Categorias listadas mesmo quando o programa não está instalado (pelo <c>Id</c>). Só o modo demo usa,
    /// para a lista ser a mesma em qualquer computador.
    /// </summary>
    public IReadOnlySet<string> AlwaysListed { get; init; } = new HashSet<string>();

    /// <summary>Relógio do aviso de espera; os testes trocam por um relógio que eles mesmos avançam.</summary>
    public Func<DateTime> Clock { get; init; } = () => DateTime.UtcNow;

    /// <summary>Defina CLEANERPRO_NO_UPDATE_CHECK=1 para o app nunca consultar o GitHub.</summary>
    public static VmEnvironment Real() => new(
        VolumeCatalog.Detect,
        PathUtil.Profiles(allUsers: true).Select(p => p.Name).ToList(),
        System.Environment.GetEnvironmentVariable("CLEANERPRO_NO_UPDATE_CHECK") == "1"
            ? null
            : ct => UpdateChecker.CheckAsync(MainViewModel.CurrentVersion, ct));
}
