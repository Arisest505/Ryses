using System.IO;

namespace Ryses.App;

/// <summary>Detecta dónde están el repositorio, Python, scrcpy y adb sin rutas fijas de usuario.</summary>
public static class Rutas
{
    private static readonly string Documentos = Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments);

    public static string Raiz { get; } = BuscarRaiz();
    public static string Motor => Path.Combine(Raiz, "engine", "puente_iphone.py");
    public static string Python { get; } = BuscarPython();
    public static string? Scrcpy { get; } = BuscarScrcpy();
    public static string? Adb { get; } = BuscarAdb();
    public static string Img(string nombre) => Path.Combine(Raiz, "assets", "img", nombre);
    // Datos de Ryses junto al proyecto: C:\Users\logan\Documents\Ryses
    public static string DatosRyses { get; } = Path.Combine(Documentos, "Ryses");
    public static string CarpetaRegistrosIphone => Path.Combine(DatosRyses, "registros", "iphone");
    public static string CarpetaMapeadorIphone => Path.Combine(DatosRyses, "mapper_profiles_iphone");
    public static string MapeoActivoRyses => Path.Combine(DatosRyses, "mapper_profile_iphone.json");
    /// <summary>Mapeos guardados con el editor de Ryses (tienen prioridad sobre mapper_profiles_iphone).</summary>
    public static string CarpetaMapeosRyses => Path.Combine(DatosRyses, "mapeos");
    public static string CarpetaMapeos(bool iphone) => iphone ? CarpetaMapeosRyses : CarpetaMapeadorAndroid;
    public static string? ArchivoMapeo(string nombre, bool iphone = true)
    {
        if (string.IsNullOrWhiteSpace(nombre)) return null;
        foreach (var c in iphone ? new[] { CarpetaMapeosRyses, CarpetaMapeadorIphone } : new[] { CarpetaMapeadorAndroid })
        {
            var f = Path.Combine(c, nombre + ".json");
            if (File.Exists(f)) return f;
        }
        return null;
    }
    public static string CarpetaMapeadorAndroid => Path.Combine(DatosRyses, "mapper_profiles");

    private static string BuscarRaiz()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir != null)
        {
            if (File.Exists(Path.Combine(dir.FullName, "engine", "puente_iphone.py"))) return dir.FullName;
            dir = dir.Parent;
        }
        var docs = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments), "Ryses");
        return Directory.Exists(docs) ? docs : AppContext.BaseDirectory;
    }

    private static string BuscarPython()
    {
        var env = Environment.GetEnvironmentVariable("RYSES_PYTHON");
        if (!string.IsNullOrEmpty(env) && File.Exists(env)) return env;
        foreach (var c in new[]
                 {
                     Path.Combine(Raiz, "engine", "runtime", "python.exe"),
                 })
            if (File.Exists(c)) return c;
        return EnPath("python.exe") ?? "python";
    }

    private static string? BuscarScrcpy()
    {
        foreach (var c in new[]
                 {
                     Path.Combine(Raiz, "bin", "scrcpy", "scrcpy.exe"),
                 })
            if (File.Exists(c)) return c;
        return EnPath("scrcpy.exe");
    }

    private static string? BuscarAdb()
    {
        if (Scrcpy != null)
        {
            var junto = Path.Combine(Path.GetDirectoryName(Scrcpy)!, "adb.exe");
            if (File.Exists(junto)) return junto;
        }
        var propio = Path.Combine(Raiz, "bin", "adb", "adb.exe");
        if (File.Exists(propio)) return propio;
        return EnPath("adb.exe");
    }

    private static string? EnPath(string exe) =>
        (Environment.GetEnvironmentVariable("PATH") ?? "")
        .Split(Path.PathSeparator, StringSplitOptions.RemoveEmptyEntries)
        .Select(d => Path.Combine(d.Trim(), exe))
        .FirstOrDefault(File.Exists);
}
