using System.IO;
using System.Net.Http;
using System.Text.Json;

namespace Ryses.App;

/// <summary>Resultado de buscar una versión nueva en GitHub Releases.</summary>
public sealed record Actualizacion
{
    public bool Hay { get; init; }
    public string Actual { get; init; } = "";
    public string Remota { get; init; } = "";
    public string Titulo { get; init; } = "";
    public string Url { get; init; } = "";
    public string Descarga { get; init; } = "";
    public string Mensaje { get; init; } = "";
    public string Error { get; init; } = "";
}

/// <summary>Busca versiones nuevas y descarga el instalador desde GitHub Releases.</summary>
public static class Actualizador
{
    private const string Api = "https://api.github.com/repos/Arisest505/Ryses/releases/latest";

    private static Version? Parsear(string texto)
    {
        var limpio = texto.Trim().TrimStart('v', 'V');
        // GitHub puede devolver "0.1.5" o "0.1.5.0"; solo comparamos los 3 primeros.
        var partes = limpio.Split('.', StringSplitOptions.RemoveEmptyEntries);
        if (partes.Length < 2) return null;
        var normalizado = string.Join('.', partes.Take(3));
        return Version.TryParse(normalizado, out var v) ? v : null;
    }

    public static async Task<Actualizacion> BuscarAsync(string versionActual)
    {
        var actual = Parsear(versionActual);
        try
        {
            using var client = new HttpClient { Timeout = TimeSpan.FromSeconds(10) };
            client.DefaultRequestHeaders.Add("User-Agent", "Ryses-Updater");
            client.DefaultRequestHeaders.Add("Accept", "application/vnd.github+json");
            using var respuesta = await client.GetAsync(Api);

            if (respuesta.StatusCode == System.Net.HttpStatusCode.NotFound)
                return new Actualizacion { Actual = versionActual, Mensaje = "Aún no hay versiones publicadas en GitHub." };

            if (!respuesta.IsSuccessStatusCode)
                return new Actualizacion { Actual = versionActual, Error = $"GitHub respondió {(int)respuesta.StatusCode}", Mensaje = "No se pudo comprobar la versión." };

            using var doc = JsonDocument.Parse(await respuesta.Content.ReadAsStringAsync());
            var r = doc.RootElement;
            var tag = r.TryGetProperty("tag_name", out var t) ? t.GetString() ?? "" : "";
            var remota = Parsear(tag);
            var titulo = r.TryGetProperty("name", out var n) ? n.GetString() ?? tag : tag;
            var url = r.TryGetProperty("html_url", out var h) ? h.GetString() ?? "" : "";

            string asset = "";
            if (r.TryGetProperty("assets", out var assets) && assets.ValueKind == JsonValueKind.Array)
            {
                foreach (var a in assets.EnumerateArray())
                {
                    var nombre = a.TryGetProperty("name", out var nm) ? nm.GetString() ?? "" : "";
                    if (!nombre.EndsWith(".exe", StringComparison.OrdinalIgnoreCase)) continue;
                    asset = a.TryGetProperty("browser_download_url", out var u) ? u.GetString() ?? "" : "";
                    break;
                }
            }

            if (remota == null) return new Actualizacion { Actual = versionActual, Remota = tag, Titulo = titulo, Url = url, Descarga = asset, Mensaje = "La versión publicada no se pudo comparar." };
            if (actual != null && remota <= actual)
                return new Actualizacion { Actual = versionActual, Remota = tag, Titulo = titulo, Url = url, Mensaje = $"Ya tienes la versión más reciente ({versionActual})." };

            return new Actualizacion
            {
                Hay = true,
                Actual = versionActual,
                Remota = tag,
                Titulo = titulo,
                Url = url,
                Descarga = asset,
                Mensaje = $"Hay una versión nueva: {tag} · {titulo}",
            };
        }
        catch (Exception ex)
        {
            return new Actualizacion { Actual = versionActual, Error = ex.Message, Mensaje = "Sin conexión con GitHub." };
        }
    }

    public static async Task<string> DescargarAsync(Actualizacion info, IProgress<double>? progreso = null)
    {
        if (string.IsNullOrWhiteSpace(info.Descarga)) throw new InvalidOperationException("Esta versión no trae un instalador .exe.");
        var destino = Path.Combine(Path.GetTempPath(), "Ryses", Path.GetFileName(new Uri(info.Descarga).LocalPath));
        Directory.CreateDirectory(Path.GetDirectoryName(destino)!);

        using var client = new HttpClient { Timeout = TimeSpan.FromMinutes(10) };
        client.DefaultRequestHeaders.Add("User-Agent", "Ryses-Updater");
        using var respuesta = await client.GetAsync(info.Descarga, HttpCompletionOption.ResponseHeadersRead);
        respuesta.EnsureSuccessStatusCode();

        var total = respuesta.Content.Headers.ContentLength ?? 0;
        await using var fuente = await respuesta.Content.ReadAsStreamAsync();
        await using var salida = new FileStream(destino, FileMode.Create, FileAccess.Write, FileShare.None, 81920, true);
        var buffer = new byte[81920];
        long leido = 0;
        int n;
        while ((n = await fuente.ReadAsync(buffer)) > 0)
        {
            await salida.WriteAsync(buffer.AsMemory(0, n));
            leido += n;
            if (total > 0) progreso?.Report((double)leido / total);
        }
        progreso?.Report(1);
        return destino;
    }
}
