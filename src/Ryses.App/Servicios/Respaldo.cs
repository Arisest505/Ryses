using System.IO;
using System.Diagnostics;
using System.Text.Json;
using System.Security.Cryptography;

namespace Ryses.App;

internal static class Respaldo
{
    private record Copia(string Version, Dictionary<string, string?> Archivos);
    private static string Base(string destino) => Path.Combine(Rutas.DatosRyses, "respaldos",
        Convert.ToHexString(SHA256.HashData(System.Text.Encoding.UTF8.GetBytes(Path.GetFullPath(destino).ToUpperInvariant()))));
    internal static string Anterior(string destino) => Path.Combine(Base(destino), "anterior");
    private static string Indice(string carpeta) => Path.Combine(carpeta, "indice.json");
    internal static bool Disponible => File.Exists(Indice(Anterior(Rutas.Raiz)));
    private static string Hash(string archivo)
    {
        using var f = File.OpenRead(archivo);
        return Convert.ToHexString(SHA256.HashData(f));
    }

    internal static string Ruta(string raiz, string nombre)
    {
        var rel = nombre.Replace('\\', '/');
        if (!(rel is "Ryses.bat" or "versiones.json" or "NOTICE.md" or "LICENSE" ||
              rel.StartsWith("assets/img/", StringComparison.Ordinal) ||
              rel.StartsWith("engine/LICENCIAS/", StringComparison.Ordinal) ||
              (rel.StartsWith("engine/", StringComparison.Ordinal) && rel.Count(c => c == '/') == 1 && rel.EndsWith(".py")) ||
              (rel.StartsWith("publicar/Ryses", StringComparison.Ordinal) && rel.Count(c => c == '/') == 1)) ||
            rel.Split('/').Any(c => c.Length == 0 || c.EndsWith('.') || c.EndsWith(' ') || c.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0))
            throw new InvalidDataException("Archivo no permitido en el paquete.");
        var ruta = Path.GetFullPath(raiz);
        foreach (var parte in rel.Split('/'))
        {
            ruta = Path.Combine(ruta, parte);
            if ((Directory.Exists(ruta) || File.Exists(ruta)) && File.GetAttributes(ruta).HasFlag(FileAttributes.ReparsePoint))
                throw new InvalidDataException("No se admiten enlaces en la instalación.");
        }
        return ruta;
    }

    private static string VersionLocal(string raiz) =>
        Version.Parse(FileVersionInfo.GetVersionInfo(Ruta(raiz, "publicar/Ryses.dll")).FileVersion!).ToString(3);

    internal static void Comprobar(string raiz, string version)
    {
        foreach (var archivo in new[] { "publicar/Ryses.exe", "publicar/Ryses.dll", "publicar/Ryses.runtimeconfig.json",
            "publicar/Ryses.deps.json", "engine/puente_iphone.py", "versiones.json" })
            if (!File.Exists(Ruta(raiz, archivo))) throw new InvalidDataException("Paquete incompleto.");
        if (VersionLocal(raiz) != Version.Parse(version.TrimStart('v','V')).ToString(3))
            throw new InvalidDataException("La versión no coincide con el paquete.");
    }

    private static Copia Leer(string origen)
    {
        var copia = JsonSerializer.Deserialize<Copia>(File.ReadAllText(Indice(origen))) ?? throw new InvalidDataException();
        foreach (var (rel, huella) in copia.Archivos)
        {
            var ruta = Ruta(origen, rel);
            if (huella != null && Hash(ruta) != huella) throw new InvalidDataException("El respaldo está dañado.");
        }
        Comprobar(origen, copia.Version);
        return copia;
    }

    // El instalador actual dirige la vuelta, incluso si la versión anterior usaba otro protocolo.
    internal static void Volver()
    {
        var origen = Anterior(Rutas.Raiz);
        var copia = Leer(origen);
        var host = Directory.CreateTempSubdirectory("Ryses-update-").FullName;
        Directory.CreateDirectory(Path.Combine(host, "publicar"));
        foreach (var ext in new[] { ".exe", ".dll", ".deps.json", ".runtimeconfig.json" })
        {
            var rel = "publicar/Ryses" + ext;
            File.Copy(Ruta(Rutas.Raiz, rel), Ruta(host, rel));
        }
        Actualizador.IniciarInstalador(host, copia.Version, origen);
    }

    private static void Sustituir(string? fuente, string destino)
    {
        if (fuente == null) { File.Delete(destino); return; }
        Directory.CreateDirectory(Path.GetDirectoryName(destino)!);
        var tmp = destino + "." + Guid.NewGuid().ToString("N") + ".tmp";
        try
        {
            File.Copy(fuente, tmp);
            File.Move(tmp, destino, true);
        }
        finally { File.Delete(tmp); }
    }

    internal static int Aplicar(string origen, string destino, string version, Action<double> progreso, string? pruebas = null)
    {
        if (!Directory.Exists(destino) || File.GetAttributes(destino).HasFlag(FileAttributes.ReparsePoint))
            throw new InvalidDataException("Carpeta de instalación no válida.");
        var raiz = pruebas ?? Base(destino);
        var anterior = Path.Combine(raiz, "anterior");
        var vuelta = string.Equals(origen, anterior, StringComparison.OrdinalIgnoreCase);
        Comprobar(origen, version);
        var cambios = vuelta ? Leer(origen).Archivos :
            Directory.GetFiles(origen, "*", SearchOption.AllDirectories)
                .ToDictionary(f => Path.GetRelativePath(origen, f), f => (string?)Hash(f), StringComparer.OrdinalIgnoreCase);
        var copia = new Copia(VersionLocal(destino), new());
        var nuevo = Path.Combine(raiz, Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(nuevo);
        var hechos = new Stack<string>();
        try
        {
            foreach (var rel in cambios.Keys)
            {
                var actual = Ruta(destino, rel);
                var backup = Ruta(nuevo, rel);
                if (File.Exists(actual))
                {
                    Directory.CreateDirectory(Path.GetDirectoryName(backup)!);
                    File.Copy(actual, backup);
                    copia.Archivos.Add(rel, Hash(backup));
                }
                else copia.Archivos.Add(rel, null);
            }
            File.WriteAllText(Indice(nuevo), JsonSerializer.Serialize(copia));
            Comprobar(nuevo, copia.Version);
            foreach (var (rel, huella) in cambios)
            {
                progreso((double)hechos.Count / cambios.Count);
                var archivo = Ruta(destino, rel);
                Sustituir(huella == null ? null : Ruta(origen, rel), archivo);
                hechos.Push(rel);
                if (huella != null && Hash(archivo) != huella) throw new IOException("Error al verificar la copia.");
            }
            Comprobar(destino, version);
            var viejo = Path.Combine(raiz, Guid.NewGuid().ToString("N"));
            if (Directory.Exists(anterior)) Directory.Move(anterior, viejo);
            try { Directory.Move(nuevo, anterior); }
            catch { if (Directory.Exists(viejo)) Directory.Move(viejo, anterior); throw; }
            try { if (Directory.Exists(viejo)) Directory.Delete(viejo, true); } catch (IOException) { } catch (UnauthorizedAccessException) { }
            return hechos.Count;
        }
        catch
        {
            var errores = new List<Exception>();
            foreach (var rel in hechos)
                try { Sustituir(copia.Archivos[rel] == null ? null : Ruta(nuevo, rel), Ruta(destino, rel)); }
                catch (Exception ex) { errores.Add(ex); }
            if (errores.Count > 0) throw new AggregateException("Recuperación incompleta. Conserva la carpeta de respaldos.", errores);
            try { Directory.Delete(nuevo, true); } catch { }
            throw;
        }
    }
}
