using System.Net.Http;
using System.Text.Json;

namespace CleanerPro.Core;

/// <summary>Uma versão mais nova publicada nas releases do GitHub.</summary>
public sealed record UpdateInfo(Version Version, string Tag, string PageUrl, string? Notes);

/// <summary>
/// Pergunta ao GitHub qual é a última release e diz se ela é mais nova que a versão em execução.
/// Só lê (GET) a API pública; não envia nada do computador. Qualquer falha (sem internet, limite da API,
/// resposta inesperada) vira "sem atualização": o app nunca trava nem avisa erro por causa disso.
/// </summary>
public static class UpdateChecker
{
    public const string Repository = "brunosiqp/CleanerPro";
    public static string LatestApiUrl => $"https://api.github.com/repos/{Repository}/releases/latest";
    public static string ReleasesPageUrl => $"https://github.com/{Repository}/releases/latest";

    /// <summary>Aceita "v5.3.0", "5.3", "V5.3.0-beta" (ignora o sufixo). Devolve null se não for versão.</summary>
    public static Version? ParseTag(string? tag)
    {
        if (string.IsNullOrWhiteSpace(tag)) return null;
        var s = tag.Trim().TrimStart('v', 'V');
        var cut = s.IndexOfAny(['-', '+', ' ']);
        if (cut >= 0) s = s[..cut];
        if (!Version.TryParse(s, out var v)) return null;
        // Normaliza para 3 componentes: "5.3" == "5.3.0".
        return new Version(v.Major, v.Minor, Math.Max(v.Build, 0));
    }

    public static bool IsNewer(Version current, Version candidate) =>
        candidate > new Version(current.Major, current.Minor, Math.Max(current.Build, 0));

    /// <summary>Lê o JSON de <c>/releases/latest</c>. Ignora rascunhos e pré-lançamentos.</summary>
    public static UpdateInfo? FromJson(string json, Version current)
    {
        try
        {
            using var doc = JsonDocument.Parse(json);
            var root = doc.RootElement;
            if (root.ValueKind != JsonValueKind.Object) return null;
            if (Flag(root, "draft") || Flag(root, "prerelease")) return null;

            var tag = Text(root, "tag_name");
            var version = ParseTag(tag);
            if (version is null || !IsNewer(current, version)) return null;

            // Só aceita links https do próprio repositório; o resto cai na página padrão de releases.
            var url = Text(root, "html_url");
            if (url is null || !url.StartsWith($"https://github.com/{Repository}/", StringComparison.OrdinalIgnoreCase))
                url = ReleasesPageUrl;
            return new UpdateInfo(version, tag!, url, Text(root, "body"));
        }
        catch (JsonException) { return null; }
    }

    public static async Task<UpdateInfo?> CheckAsync(Version current, CancellationToken ct = default, HttpMessageHandler? handler = null)
    {
        try
        {
            using var http = handler is null ? new HttpClient() : new HttpClient(handler, disposeHandler: false);
            http.Timeout = TimeSpan.FromSeconds(8);
            http.DefaultRequestHeaders.UserAgent.ParseAdd($"CleanerPro/{current.Major}.{current.Minor}.{Math.Max(current.Build, 0)}");
            http.DefaultRequestHeaders.Accept.ParseAdd("application/vnd.github+json");
            using var response = await http.GetAsync(LatestApiUrl, ct).ConfigureAwait(false);
            if (!response.IsSuccessStatusCode) return null;
            var json = await response.Content.ReadAsStringAsync(ct).ConfigureAwait(false);
            return FromJson(json, current);
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException or OperationCanceledException or InvalidOperationException)
        {
            return null;
        }
    }

    private static bool Flag(JsonElement e, string name) =>
        e.TryGetProperty(name, out var p) && p.ValueKind == JsonValueKind.True;

    private static string? Text(JsonElement e, string name) =>
        e.TryGetProperty(name, out var p) && p.ValueKind == JsonValueKind.String ? p.GetString() : null;
}
