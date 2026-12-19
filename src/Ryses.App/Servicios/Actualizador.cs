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
    /// <summary>Versión más nueva que por ahora es solo para Ryses Plus (acceso anticipado).</summary>
    public string Anticipada { get; init; } = "";
}

/// <summary>Busca versiones nuevas y descarga el instalador desde GitHub Releases.</summary>
public static class Actualizador
{
    private const string Api = "https://api.github.com/repos/Arisest505/Ryses/releases?per_page=15";

    private static Version? Parsear(string texto)
    {
        var limpio = texto.Trim().TrimStart('v', 'V');
        // GitHub puede devolver "0.1.5" o "0.1.5.0"; solo comparamos los 3 primeros.
        var partes = limpio.Split('.', StringSplitOptions.RemoveEmptyEntries);
        if (partes.Length < 2) return null;
        var normalizado = string.Join('.', partes.Take(3));
        return Version.TryParse(normalizado, out var v) ? v : null;
    }

    /// <summary>
    /// Busca la versión que le toca a este usuario. La más nueva es primero para Ryses Plus
    /// (acceso anticipado); los demás reciben la anterior, hasta que salga otra.
    /// </summary>
    public static async Task<Actualizacion> BuscarAsync(string versionActual, bool plus)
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
            var lanzadas = new List<(Version v, string tag, string titulo, string url, string exe)>();
            foreach (var r in doc.RootElement.EnumerateArray())
            {
                if (r.TryGetProperty("draft", out var d) && d.GetBoolean()) continue;
                if (r.TryGetProperty("prerelease", out var pr) && pr.GetBoolean()) continue;
                var tag = r.TryGetProperty("tag_name", out var t) ? t.GetString() ?? "" : "";
                if (Parsear(tag) is not { } v) continue;
                var titulo = r.TryGetProperty("name", out var n) ? n.GetString() ?? tag : tag;
                var url = r.TryGetProperty("html_url", out var h) ? h.GetString() ?? "" : "";
                var exe = "";
                if (r.TryGetProperty("assets", out var assets) && assets.ValueKind == JsonValueKind.Array)
                    foreach (var a in assets.EnumerateArray())
                    {
                        var nombre = a.TryGetProperty("name", out var nm) ? nm.GetString() ?? "" : "";
                        if (!nombre.EndsWith(".exe", StringComparison.OrdinalIgnoreCase)) continue;
                        exe = a.TryGetProperty("browser_download_url", out var u) ? u.GetString() ?? "" : "";
                        break;
                    }
                lanzadas.Add((v, tag, titulo, url, exe));
            }
            if (lanzadas.Count == 0) return new Actualizacion { Actual = versionActual, Mensaje = "Aún no hay versiones publicadas en GitHub." };
            lanzadas.Sort((a, b) => b.v.CompareTo(a.v));

            // Plus recibe la más nueva; los demás, la anterior (si solo hay una, es para todos)
            var anticipada = !plus && lanzadas.Count > 1 ? lanzadas[0].tag : "";
            var r0 = plus || lanzadas.Count == 1 ? lanzadas[0] : lanzadas[1];
            var avisoPlus = anticipada.Length > 0 ? $" {anticipada} ya salió para Ryses Plus." : "";

            if (actual != null && r0.v <= actual)
                return new Actualizacion { Actual = versionActual, Remota = r0.tag, Titulo = r0.titulo, Url = r0.url, Anticipada = anticipada,
                                           Mensaje = $"Ya tienes la versión más reciente para ti ({versionActual}).{avisoPlus}" };

            return new Actualizacion
            {
                Hay = true, Actual = versionActual, Remota = r0.tag, Titulo = r0.titulo, Url = r0.url, Descarga = r0.exe, Anticipada = anticipada,
                Mensaje = $"Hay una versión nueva: {r0.tag} · {r0.titulo}.{avisoPlus}",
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
