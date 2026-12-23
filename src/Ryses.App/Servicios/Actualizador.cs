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

    public static Task<string> DescargarAsync(Actualizacion info, IProgress<double>? progreso = null)
    {
        if (string.IsNullOrWhiteSpace(info.Descarga)) throw new InvalidOperationException("Esta versión no trae un instalador .exe.");
        return BajarAsync(info.Descarga, progreso);
    }

    private static async Task<string> BajarAsync(string enlace, IProgress<double>? progreso)
    {
        var destino = Path.Combine(Path.GetTempPath(), "Ryses", Path.GetFileName(new Uri(enlace).LocalPath));
        Directory.CreateDirectory(Path.GetDirectoryName(destino)!);

        using var client = new HttpClient { Timeout = TimeSpan.FromMinutes(10) };
        client.DefaultRequestHeaders.Add("User-Agent", "Ryses-Updater");
        using var respuesta = await client.GetAsync(enlace, HttpCompletionOption.ResponseHeadersRead);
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

    /// <summary>
    /// Baja el paquete .zip, lo comprueba y lo deja listo para instalar. Devuelve la carpeta con los archivos.
    /// </summary>
    public static async Task<string> PrepararPaqueteAsync(Actualizacion info, IProgress<double>? progreso = null)
    {
        if (string.IsNullOrWhiteSpace(info.Paquete)) throw new InvalidOperationException("Esta versión no trae un paquete de actualización.");
        var zip = await BajarAsync(info.Paquete, progreso);

        // Sin huella no se instala nada: así se sabe que el paquete es el publicado y está completo
        if (info.HuellaPaquete.Length == 0) throw new InvalidOperationException("Esta versión no trae su huella de seguridad. No se instaló nada.");
        {
            await using var f = File.OpenRead(zip);
            var huella = Convert.ToHexString(await System.Security.Cryptography.SHA256.HashDataAsync(f)).ToLowerInvariant();
            if (huella != info.HuellaPaquete) throw new InvalidOperationException("El paquete descargado está dañado. Vuelve a intentarlo.");
        }

        var carpeta = Path.Combine(Path.GetTempPath(), "Ryses", "actualizacion-" + info.Remota.TrimStart('v', 'V'));
        if (Directory.Exists(carpeta)) Directory.Delete(carpeta, true);
        // ExtractToDirectory no deja escribir fuera de la carpeta de destino
        System.IO.Compression.ZipFile.ExtractToDirectory(zip, carpeta);
        if (!File.Exists(Path.Combine(carpeta, "publicar", "Ryses.dll")))
            throw new InvalidOperationException("El paquete no es una versión de Ryses.");
        try { File.Delete(zip); } catch { }
        return carpeta;
    }

    /// <summary>
    /// Abre el instalador de la versión nueva (su propio Ryses.exe, desde la carpeta temporal).
    /// Él espera a que esta ventana se cierre, copia los archivos y vuelve a abrir Ryses. Después hay que cerrar la app.
    /// </summary>
    public static void IniciarInstalador(string carpeta, string version)
    {
        var exe = Path.Combine(carpeta, "publicar", "Ryses.exe");
        if (!File.Exists(exe)) throw new InvalidOperationException("El paquete no trae el instalador de Ryses.");
        var destino = Rutas.Raiz.TrimEnd('\\', '/');
        var psi = new System.Diagnostics.ProcessStartInfo(exe) { UseShellExecute = false, WorkingDirectory = Path.GetDirectoryName(exe)! };
        foreach (var a in new[] { "--instalar", carpeta, destino, version.TrimStart('v', 'V'), Environment.ProcessId.ToString() }) psi.ArgumentList.Add(a);
        System.Diagnostics.Process.Start(psi);
    }

    /// <summary>Borra lo que dejaron actualizaciones anteriores en la carpeta temporal.</summary>
    public static void LimpiarTemporales()
    {
        try
        {
            var dir = Path.Combine(Path.GetTempPath(), "Ryses");
            if (!Directory.Exists(dir)) return;
            foreach (var d in Directory.GetDirectories(dir))
            {
                var n = Path.GetFileName(d);
                if (n.StartsWith("actualizacion-") || n.StartsWith("respaldo-")) try { Directory.Delete(d, true); } catch { }
            }
            foreach (var f in Directory.GetFiles(dir, "*.cmd")) try { File.Delete(f); } catch { }
        }
        catch { }
    }

    /// <summary>Versión guardada en el respaldo (la anterior a la actual), o null si no hay una que se pueda recuperar.</summary>
    public static (string version, string carpeta)? Respaldo(string actual)
    {
        Version.TryParse(actual.Trim().TrimStart('V', 'v', ' '), out var hoy);
        try
        {
            var dir = Ventanas.Instalador.CarpetaRespaldos;
            if (!Directory.Exists(dir)) return null;
            foreach (var d in Directory.GetDirectories(dir))
            {
                var exe = Path.Combine(d, "publicar", "Ryses.exe");
                var dll = Path.Combine(d, "publicar", "Ryses.dll");
                if (!File.Exists(exe) || !File.Exists(dll)) continue;
                if (!Version.TryParse(System.Diagnostics.FileVersionInfo.GetVersionInfo(dll).FileVersion, out var v)) continue;
                // El instalador que sabe volver atrás llegó en la 0.2.4
                if (v < new Version(0, 2, 4) || (hoy != null && v.ToString(3) == hoy.ToString(3))) continue;
                return (v.ToString(3), d);
            }
        }
        catch { }
        return null;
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
