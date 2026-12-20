using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Security.Principal;
using Microsoft.Win32;
using Microsoft.Win32.SafeHandles;
using static Ryses.Driver.SetupApi;

namespace Ryses.Driver;

/// <summary>
/// Ayudante de Ryses para el video Legacy (QuickTime por USB).
/// Pone el driver WinUSB de Windows (winusb.inf, firmado por Microsoft) en las interfaces del iPhone que el
/// video Legacy necesita: la de QuickTime (clase FF, subclase 2A) y la de fotos (clase 06), desde donde se
/// manda el pedido para encenderlo. Solo toca interfaces de Apple (VID 05AC).
///
///   RysesDriver.exe instalar [DOMINIO\usuario]  (con permiso de administrador, una vez)
///       Se copia a %ProgramFiles%\Ryses\Driver y crea la tarea «Ryses\PrepararLegacy», que Ryses inicia sin avisos.
///   RysesDriver.exe preparar [segundos]   pone WinUSB donde falte (espera hasta N s a que aparezca la interfaz)
///   RysesDriver.exe estado                dice qué driver tiene cada interfaz del iPhone
///   RysesDriver.exe quitar                borra la tarea y la copia, y devuelve las interfaces a su driver normal
/// </summary>
internal static class Program
{
    public const string Tarea = @"Ryses\PrepararLegacy";
    // Identificadores de las interfaces WinUSB que abre el motor (propios de Ryses)
    public const string GuidQt = "{52595345-2D51-5454-8A0E-727973657351}";
    public const string GuidFotos = "{52595345-2D46-4F54-8A0E-727973654650}";
    private const string ClaseUsbDevice = "{88BAE032-5A81-49F0-BC3D-A4FF138216D6}";
    private static readonly string Carpeta = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), "Ryses", "Driver");
    private static readonly string Registro = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData), "Ryses", "driver.log");

    private static int Main(string[] args)
    {
        var orden = args.Length > 0 ? args[0].ToLowerInvariant() : "estado";
        try
        {
            return orden switch
            {
                "instalar" => Instalar(args.Length > 1 ? args[1] : null),
                "preparar" => Preparar(args.Length > 1 && int.TryParse(args[1], out var s) ? s : 20),
                "quitar" => Quitar(),
                _ => Estado(),
            };
        }
        catch (Exception ex)
        {
            Anotar($"{orden}: error {ex.GetType().Name}: {ex.Message}");
            return 1;
        }
    }

    private static bool EsAdmin() => new WindowsPrincipal(WindowsIdentity.GetCurrent()).IsInRole(WindowsBuiltInRole.Administrator);

    private static void Anotar(string texto)
    {
        var linea = $"{DateTime.Now:yyyy-MM-dd HH:mm:ss}  {texto}";
        Console.WriteLine(linea);
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(Registro)!);
            if (File.Exists(Registro) && new FileInfo(Registro).Length > 512 * 1024) File.Delete(Registro);
            File.AppendAllText(Registro, linea + Environment.NewLine);
        }
        catch { }
    }

    // ------------------------------------------------------------------ instalar / quitar
    private static int Instalar(string? usuario)
    {
        if (!EsAdmin()) { Anotar("instalar: hace falta permiso de administrador"); return 5; }
        var origen = AppContext.BaseDirectory;
        Directory.CreateDirectory(Carpeta);
        foreach (var nombre in new[] { "RysesDriver.exe", "RysesDriver.dll", "RysesDriver.runtimeconfig.json", "RysesDriver.deps.json" })
        {
            var desde = Path.Combine(origen, nombre);
            if (File.Exists(desde) && !string.Equals(Path.GetFullPath(desde), Path.GetFullPath(Path.Combine(Carpeta, nombre)), StringComparison.OrdinalIgnoreCase))
                File.Copy(desde, Path.Combine(Carpeta, nombre), true);
        }
        usuario ??= Environment.UserDomainName + "\\" + Environment.UserName;
        var exe = Path.Combine(Carpeta, "RysesDriver.exe");
        var (codigo, salida) = Ejecutar("schtasks.exe",
            $"/Create /F /TN \"{Tarea}\" /TR \"\\\"{exe}\\\" preparar 25\" /SC ONCE /SD 01/01/2000 /ST 00:00 /RL HIGHEST /IT /RU \"{usuario}\"");
        Anotar($"instalar: tarea para {usuario} -> {codigo} {salida.Trim()}");
        if (codigo != 0) return codigo;
        Preparar(0);
        return 0;
    }

    private static int Quitar()
    {
        if (!EsAdmin()) { Anotar("quitar: hace falta permiso de administrador"); return 5; }
        var (codigo, salida) = Ejecutar("schtasks.exe", $"/Delete /F /TN \"{Tarea}\"");
        Anotar($"quitar: tarea -> {codigo} {salida.Trim()}");
        // Las interfaces con WinUSB se quitan para que Windows les vuelva a poner su driver de siempre
        foreach (var d in Interfaces().Where(d => d.Servicio.Equals("WINUSB", StringComparison.OrdinalIgnoreCase)))
        {
            var (c, s) = Ejecutar("pnputil.exe", $"/remove-device \"{d.Instancia}\"");
            Anotar($"quitar: {d.Instancia} -> {c} {s.Trim()}");
        }
        Ejecutar("pnputil.exe", "/scan-devices");
        // La copia se borra al final (el .exe en uso se borra tras salir)
        try { Process.Start(new ProcessStartInfo("cmd.exe", $"/c timeout /t 2 >nul & rmdir /s /q \"{Carpeta}\"") { CreateNoWindow = true, UseShellExecute = false }); } catch { }
        return 0;
    }

    private static (int, string) Ejecutar(string archivo, string argumentos)
    {
        var p = Process.Start(new ProcessStartInfo(archivo, argumentos)
        {
            CreateNoWindow = true, UseShellExecute = false, RedirectStandardOutput = true, RedirectStandardError = true,
        })!;
        var salida = p.StandardOutput.ReadToEnd() + p.StandardError.ReadToEnd();
        p.WaitForExit(30000);
        return (p.HasExited ? p.ExitCode : -1, salida);
    }

    // ------------------------------------------------------------------ interfaces del iPhone
    private sealed record Interfaz(string Instancia, string Servicio, string Tipo);

    /// <summary>Tipo de interfaz que nos interesa: "qt" (QuickTime), "fotos" o null.</summary>
    private static string? TipoDe(string[] hardware, string[] compatibles)
    {
        if (!hardware.Any(h => h.StartsWith("USB\\VID_05AC&", StringComparison.OrdinalIgnoreCase) && h.Contains("&MI_", StringComparison.OrdinalIgnoreCase)))
            return null;
        if (compatibles.Any(c => c.StartsWith("USB\\Class_ff&SubClass_2a", StringComparison.OrdinalIgnoreCase))) return "qt";
        if (compatibles.Any(c => c.StartsWith("USB\\Class_06", StringComparison.OrdinalIgnoreCase))) return "fotos";
        return null;
    }

    private static List<Interfaz> Interfaces()
    {
        var lista = new List<Interfaz>();
        Recorrer((IntPtr set, ref SP_DEVINFO_DATA d, string tipo, string servicio) =>
        {
            lista.Add(new Interfaz(Instancia(set, ref d), servicio, tipo));
            return false;
        });
        return lista;
    }

    private delegate bool Visitar(IntPtr set, ref SP_DEVINFO_DATA d, string tipo, string servicio);

    private static void Recorrer(Visitar visitar)
    {
        var set = SetupDiGetClassDevsW(IntPtr.Zero, "USB", IntPtr.Zero, DIGCF_PRESENT | DIGCF_ALLCLASSES);
        if (set == InvalidHandle) throw new System.ComponentModel.Win32Exception();
        try
        {
            for (uint i = 0; ; i++)
            {
                var d = new SP_DEVINFO_DATA { cbSize = (uint)Marshal.SizeOf<SP_DEVINFO_DATA>() };
                if (!SetupDiEnumDeviceInfo(set, i, ref d)) break;
                var tipo = TipoDe(Lista(set, ref d, SPDRP_HARDWAREID), Lista(set, ref d, SPDRP_COMPATIBLEIDS));
                if (tipo == null) continue;
                var servicio = Lista(set, ref d, SPDRP_SERVICE).FirstOrDefault() ?? "";
                visitar(set, ref d, tipo, servicio);
            }
        }
        finally { SetupDiDestroyDeviceInfoList(set); }
    }

    private static int Estado()
    {
        var lista = Interfaces();
        if (lista.Count == 0) Console.WriteLine("No hay interfaces de QuickTime ni de fotos del iPhone conectadas.");
        foreach (var i in lista) Console.WriteLine($"{i.Tipo,-6} {(string.IsNullOrEmpty(i.Servicio) ? "(sin driver)" : i.Servicio),-10} {i.Instancia}");
        return 0;
    }

    // ------------------------------------------------------------------ preparar
    private static int Preparar(int segundos)
    {
        if (!EsAdmin()) { Anotar("preparar: hace falta permiso de administrador"); return 5; }
        var limite = DateTime.UtcNow.AddSeconds(Math.Clamp(segundos, 0, 60));
        int puestos = 0, fallos = 0;
        bool vioQt = false;
        while (true)
        {
            Recorrer((IntPtr set, ref SP_DEVINFO_DATA d, string tipo, string servicio) =>
            {
                if (tipo == "qt") vioQt = true;
                var guid = tipo == "qt" ? GuidQt : GuidFotos;
                var instancia = Instancia(set, ref d);
                if (servicio.Equals("WINUSB", StringComparison.OrdinalIgnoreCase))
                {
                    // Ya tiene WinUSB: solo se asegura el identificador que busca el motor
                    if (PonerGuid(set, ref d, guid, soloSiFalta: true)) Reiniciar(set, ref d);
                    return false;
                }
                if (PonerWinUsb(set, ref d, guid, out var detalle)) { puestos++; Anotar($"preparar: WinUSB en {tipo} {instancia} (antes: {servicio})"); }
                else { fallos++; Anotar($"preparar: no se pudo poner WinUSB en {tipo} {instancia}: {detalle}"); }
                return false;
            });
            if (vioQt || DateTime.UtcNow >= limite) break;
            Thread.Sleep(250);
        }
        Anotar($"preparar: listo (puestos={puestos}, fallos={fallos}, quicktime={(vioQt ? "visto" : "no visto")})");
        return fallos > 0 ? 2 : 0;
    }

    private static bool PonerGuid(IntPtr set, ref SP_DEVINFO_DATA d, string guid, bool soloSiFalta)
    {
        var hkey = SetupDiOpenDevRegKey(set, ref d, DICS_FLAG_GLOBAL, 0, DIREG_DEV, KEY_ALL_ACCESS);
        if (hkey == InvalidHandle || hkey == IntPtr.Zero) return false;
        using var clave = RegistryKey.FromHandle(new SafeRegistryHandle(hkey, true));
        var actuales = clave.GetValue("DeviceInterfaceGUIDs") as string[] ?? Array.Empty<string>();
        if (soloSiFalta && actuales.Contains(guid, StringComparer.OrdinalIgnoreCase)) return false;
        // Se conserva cualquier identificador anterior (por ejemplo de otra app) y se agrega el de Ryses
        var nuevos = actuales.Where(g => !g.Equals(guid, StringComparison.OrdinalIgnoreCase)).Prepend(guid).ToArray();
        clave.SetValue("DeviceInterfaceGUIDs", nuevos, RegistryValueKind.MultiString);
        return true;
    }

    private static void Reiniciar(IntPtr set, ref SP_DEVINFO_DATA d)
    {
        var p = new SP_PROPCHANGE_PARAMS
        {
            cbSize = 8, InstallFunction = DIF_PROPERTYCHANGE, StateChange = DICS_PROPCHANGE, Scope = DICS_FLAG_GLOBAL, HwProfile = 0,
        };
        if (SetupDiSetClassInstallParamsW(set, ref d, ref p, (uint)Marshal.SizeOf<SP_PROPCHANGE_PARAMS>()))
            SetupDiCallClassInstaller(DIF_PROPERTYCHANGE, set, ref d);
    }

    private static bool PonerWinUsb(IntPtr set, ref SP_DEVINFO_DATA d, string guid, out string detalle)
    {
        detalle = "";
        var inf = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows), "INF", "winusb.inf");
        if (!File.Exists(inf)) { detalle = "Windows no tiene winusb.inf"; return false; }

        // 1) La interfaz pasa a la clase «Dispositivos USB», que es la de winusb.inf
        var clase = System.Text.Encoding.Unicode.GetBytes(ClaseUsbDevice + "\0");
        if (!SetupDiSetDeviceRegistryPropertyW(set, ref d, SPDRP_CLASSGUID, clase, (uint)clase.Length))
        { detalle = "cambiar clase: " + Marshal.GetLastWin32Error(); return false; }

        // 2) Lista de drivers solo de winusb.inf, aunque el modelo no coincida con el identificador del iPhone
        var p = new SP_DEVINSTALL_PARAMS { cbSize = (uint)Marshal.SizeOf<SP_DEVINSTALL_PARAMS>(), DriverPath = "" };
        if (!SetupDiGetDeviceInstallParamsW(set, ref d, ref p)) { detalle = "leer parámetros: " + Marshal.GetLastWin32Error(); return false; }
        p.Flags |= DI_ENUMSINGLEINF;
        p.FlagsEx |= DI_FLAGSEX_ALLOWEXCLUDEDDRVS;
        p.DriverPath = inf;
        if (!SetupDiSetDeviceInstallParamsW(set, ref d, ref p)) { detalle = "poner parámetros: " + Marshal.GetLastWin32Error(); return false; }
        if (!SetupDiBuildDriverInfoList(set, ref d, SPDIT_CLASSDRIVER)) { detalle = "lista de drivers: " + Marshal.GetLastWin32Error(); return false; }
        try
        {
            var drv = new SP_DRVINFO_DATA { cbSize = (uint)Marshal.SizeOf<SP_DRVINFO_DATA>() };
            bool hallado = false;
            for (uint i = 0; SetupDiEnumDriverInfoW(set, ref d, SPDIT_CLASSDRIVER, i, ref drv); i++)
            {
                if (drv.Description.Contains("WinUsb", StringComparison.OrdinalIgnoreCase)) { hallado = true; break; }
                drv = new SP_DRVINFO_DATA { cbSize = (uint)Marshal.SizeOf<SP_DRVINFO_DATA>() };
            }
            if (!hallado) { detalle = "winusb.inf no ofreció el modelo WinUsb Device"; return false; }

            // 3) Identificador de interfaz para que el motor la encuentre, y se instala
            PonerGuid(set, ref d, guid, soloSiFalta: false);
            if (!DiInstallDevice(IntPtr.Zero, set, ref d, ref drv, 0, out _))
            { detalle = "instalar: " + Marshal.GetLastWin32Error(); return false; }
            PonerGuid(set, ref d, guid, soloSiFalta: true);
            Reiniciar(set, ref d);
            return true;
        }
        finally { SetupDiDestroyDriverInfoList(set, ref d, SPDIT_CLASSDRIVER); }
    }
}
