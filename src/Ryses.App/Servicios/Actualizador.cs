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
    /// <summary>Paquete .zip con los archivos de Ryses: se instala solo, cerrando y volviendo a abrir la app.</summary>
    public string Paquete { get; init; } = "";
    /// <summary>Huella sha256 del paquete que publica GitHub (vacía si no la da).</summary>
    public string HuellaPaquete { get; init; } = "";
    /// <summary>Novedades de la versión (líneas «- …» de sus notas).</summary>
    public List<string> Notas { get; init; } = new();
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
                return new Actualizacion { Actual = versionActual, Mensaje = "Aún no hay versiones publicadas." };
            if (!respuesta.IsSuccessStatusCode)
                return new Actualizacion { Actual = versionActual, Error = $"El servidor respondió {(int)respuesta.StatusCode}", Mensaje = "No se pudo comprobar la versión." };

            using var doc = JsonDocument.Parse(await respuesta.Content.ReadAsStringAsync());
            var lanzadas = new List<(Version v, string tag, string titulo, string url, string exe, string zip, string huella, List<string> notas)>();
            foreach (var r in doc.RootElement.EnumerateArray())
            {
                if (r.TryGetProperty("draft", out var d) && d.GetBoolean()) continue;
                if (r.TryGetProperty("prerelease", out var pr) && pr.GetBoolean()) continue;
                var tag = r.TryGetProperty("tag_name", out var t) ? t.GetString() ?? "" : "";
                if (Parsear(tag) is not { } v) continue;
                var titulo = r.TryGetProperty("name", out var n) ? n.GetString() ?? tag : tag;
                var url = r.TryGetProperty("html_url", out var h) ? h.GetString() ?? "" : "";
                string exe = "", zip = "", huella = "";
                if (r.TryGetProperty("assets", out var assets) && assets.ValueKind == JsonValueKind.Array)
                    foreach (var a in assets.EnumerateArray())
                    {
                        var nombre = a.TryGetProperty("name", out var nm) ? nm.GetString() ?? "" : "";
                        var enlace = a.TryGetProperty("browser_download_url", out var u) ? u.GetString() ?? "" : "";
                        if (exe.Length == 0 && nombre.EndsWith(".exe", StringComparison.OrdinalIgnoreCase)) exe = enlace;
                        else if (zip.Length == 0 && nombre.StartsWith("Ryses-", StringComparison.OrdinalIgnoreCase)
                                 && nombre.EndsWith(".zip", StringComparison.OrdinalIgnoreCase))
                        {
                            zip = enlace;
                            if (a.TryGetProperty("digest", out var dg) && dg.ValueKind == JsonValueKind.String)
                            {
                                var texto = dg.GetString() ?? "";
                                if (texto.StartsWith("sha256:", StringComparison.OrdinalIgnoreCase)) huella = texto[7..].ToLowerInvariant();
                            }
                        }
                    }
                var cuerpo = r.TryGetProperty("body", out var b) && b.ValueKind == JsonValueKind.String ? b.GetString() ?? "" : "";
                var notas = cuerpo.Split('\n').Select(l => l.Trim()).Where(l => l.StartsWith("- ") || l.StartsWith("* ")).Select(l => l[2..].Trim()).ToList();
                lanzadas.Add((v, tag, titulo, url, exe, zip, huella, notas));
            }
            if (lanzadas.Count == 0) return new Actualizacion { Actual = versionActual, Mensaje = "Aún no hay versiones publicadas." };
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
                Hay = true, Actual = versionActual, Remota = r0.tag, Titulo = r0.titulo, Url = r0.url, Descarga = r0.exe, Paquete = r0.zip, HuellaPaquete = r0.huella, Notas = r0.notas, Anticipada = anticipada,
                Mensaje = $"Hay una versión nueva: {r0.tag} · {r0.titulo}.{avisoPlus}",
            };
        }
        catch (Exception ex)
        {
            return new Actualizacion { Actual = versionActual, Error = ex.Message, Mensaje = "Sin conexión con el servidor de actualizaciones." };
        }
    }

    internal static bool Verificable(Actualizacion info) =>
        info.HuellaPaquete.Length == 64 && info.HuellaPaquete.All(Uri.IsHexDigit)
        && Version.TryParse(info.Remota.TrimStart('v', 'V'), out var v) && v.Build >= 0
        && info.Paquete == $"https://github.com/Arisest505/Ryses/releases/download/{info.Remota}/Ryses-{v.ToString(3)}.zip";

    private static async Task BajarAsync(string destino, string enlace, IProgress<double>? progreso)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(destino)!);

        using var client = new HttpClient { Timeout = TimeSpan.FromMinutes(10) };
        client.DefaultRequestHeaders.Add("User-Agent", "Ryses-Updater");
        using var respuesta = await client.GetAsync(enlace, HttpCompletionOption.ResponseHeadersRead);
        respuesta.EnsureSuccessStatusCode();

        var total = respuesta.Content.Headers.ContentLength ?? 0;
        await using var fuente = await respuesta.Content.ReadAsStreamAsync();
        await using var salida = new FileStream(destino, FileMode.CreateNew, FileAccess.Write, FileShare.None, 81920, true);
        var buffer = new byte[81920];
        long leido = 0;
        int n;
        while ((n = await fuente.ReadAsync(buffer)) > 0)
        {
            if (leido + n > 256L * 1024 * 1024) throw new InvalidDataException("Paquete demasiado grande.");
            await salida.WriteAsync(buffer.AsMemory(0, n));
            leido += n;
            if (total > 0) progreso?.Report((double)leido / total);
        }
        progreso?.Report(1);
    }

    /// <summary>
    /// Baja el paquete .zip, lo comprueba y lo deja listo para instalar. Devuelve la carpeta con los archivos.
    /// </summary>
    public static async Task<string> PrepararPaqueteAsync(Actualizacion info, IProgress<double>? progreso = null)
    {
        if (!Verificable(info)) throw new InvalidDataException("Falta el paquete oficial con SHA-256.");
        var zip = Path.Combine(Path.GetTempPath(), "Ryses", Guid.NewGuid().ToString("N") + ".zip");
        try
        {
            await BajarAsync(zip, info.Paquete, progreso);
            using var f = File.OpenRead(zip);
            await VerificarAsync(f, info.HuellaPaquete);
            return Extraer(f, info.Remota);
        }
        finally { File.Delete(zip); }
    }

    internal static async Task VerificarAsync(Stream f, string esperada)
    {
        var huella = Convert.ToHexString(await System.Security.Cryptography.SHA256.HashDataAsync(f));
        if (!huella.Equals(esperada, StringComparison.OrdinalIgnoreCase))
            throw new InvalidDataException("La descarga no coincide con la huella publicada.");
    }

    internal static string Extraer(Stream f, string version)
    {
        f.Position = 0;
        using var zip = new System.IO.Compression.ZipArchive(f, System.IO.Compression.ZipArchiveMode.Read, leaveOpen: true);
        if (zip.Entries.Count > 3000 || zip.Entries.Sum(e => e.Length) > 512L * 1024 * 1024)
            throw new InvalidDataException("Contenido demasiado grande.");
        var carpeta = Directory.CreateTempSubdirectory("Ryses-update-").FullName;
        try
        {
            foreach (var e in zip.Entries)
            {
                var ruta = Respaldo.Ruta(carpeta, e.FullName);
                Directory.CreateDirectory(Path.GetDirectoryName(ruta)!);
                using var entrada = e.Open();
                using var salida = new FileStream(ruta, FileMode.CreateNew);
                entrada.CopyTo(salida);
            }
            Respaldo.Comprobar(carpeta, version);
            return carpeta;
        }
        catch { Directory.Delete(carpeta, true); throw; }
    }

    /// <summary>
    /// Abre el instalador de la versión nueva (su propio Ryses.exe, desde la carpeta temporal).
    /// Él espera a que esta ventana se cierre, copia los archivos y vuelve a abrir Ryses. Después hay que cerrar la app.
    /// </summary>
    public static void IniciarInstalador(string carpeta, string version, string? origen = null)
    {
        var exe = Path.Combine(carpeta, "publicar", "Ryses.exe");
        if (!File.Exists(exe)) throw new InvalidOperationException("El paquete no trae el instalador de Ryses.");
        var destino = Rutas.Raiz.TrimEnd('\\', '/');
        var psi = new System.Diagnostics.ProcessStartInfo(exe) { UseShellExecute = false, WorkingDirectory = Path.GetDirectoryName(exe)! };
        foreach (var a in new[] { "--instalar", origen ?? carpeta, destino, version.TrimStart('v', 'V'), Environment.ProcessId.ToString() }) psi.ArgumentList.Add(a);
        System.Diagnostics.Process.Start(psi);
    }

    /// <summary>Borra lo que dejaron actualizaciones anteriores en la carpeta temporal.</summary>
    public static void LimpiarTemporales()
    {
        try
        {
            foreach (var temporal in Directory.GetDirectories(Path.GetTempPath(), "Ryses-update-*"))
                if (Directory.GetLastWriteTimeUtc(temporal) < DateTime.UtcNow.AddDays(-2))
                    try { Directory.Delete(temporal, true); } catch { }
            var dir = Path.Combine(Path.GetTempPath(), "Ryses");
            if (!Directory.Exists(dir)) return;
            foreach (var d in Directory.GetDirectories(dir))
            {
                var n = Path.GetFileName(d);
                if (n.StartsWith("actualizacion-") && Directory.GetLastWriteTimeUtc(d) < DateTime.UtcNow.AddDays(-2)) try { Directory.Delete(d, true); } catch { }
            }
            foreach (var f in Directory.GetFiles(dir, "*.cmd")) try { File.Delete(f); } catch { }
        }
        catch { }
    }

    /// <summary>Novedades de una versión según versiones.json de esta instalación.</summary>
    public static List<string> NotasLocales(string version)
    {
        try
        {
            var v = version.Trim().TrimStart('V', 'v', ' ');
            using var doc = JsonDocument.Parse(File.ReadAllText(Path.Combine(Rutas.Raiz, "versiones.json")));
            foreach (var e in doc.RootElement.EnumerateArray())
                if (e.TryGetProperty("version", out var ver) && ver.GetString() == v && e.TryGetProperty("cambios", out var c))
                    return c.EnumerateArray().Select(x => x.GetString() ?? "").Where(x => x.Length > 0).ToList();
        }
        catch { }
        return new();
    }
}
