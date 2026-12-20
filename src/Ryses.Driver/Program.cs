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
///   RysesDriver.exe reiniciar             reinicia la conexión USB del iPhone (como desconectar y conectar el cable)
///   RysesDriver.exe estado                dice qué driver tiene cada interfaz del iPhone
///   RysesDriver.exe quitar                borra la tarea y la copia, y devuelve las interfaces a su driver normal
/// </summary>
internal static class Program
{
    public const string Tarea = @"Ryses\PrepararLegacy";
    public const string TareaReinicio = @"Ryses\ReiniciarIphone";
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
                "reiniciar" => ReiniciarIphone(),
                "restaurar" => RestaurarApple(),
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
        foreach (var (nombre, argumentos) in new[] { (Tarea, "preparar 25"), (TareaReinicio, "reiniciar") })
        {
            var (codigo, salida) = CrearTarea(nombre, exe, argumentos, usuario);
            Anotar($"instalar: tarea {nombre} para {usuario} -> {codigo} {salida.Trim()}");
            if (codigo != 0) return codigo;
        }
        Preparar(0);
        return 0;
    }

    /// <summary>Tarea a pedido (sin horario) que corre con privilegios para este usuario, también con batería.</summary>
    private static (int, string) CrearTarea(string nombre, string exe, string argumentos, string usuario)
    {
        static string X(string t) => System.Security.SecurityElement.Escape(t) ?? "";
        var xml = $"""
            <?xml version="1.0" encoding="UTF-16"?>
            <Task version="1.2" xmlns="http://schemas.microsoft.com/windows/2004/02/mit/task">
              <RegistrationInfo><Description>Ryses: prepara el iPhone para el video Legacy</Description></RegistrationInfo>
              <Principals>
                <Principal id="Author">
                  <UserId>{X(usuario)}</UserId>
                  <LogonType>InteractiveToken</LogonType>
                  <RunLevel>HighestAvailable</RunLevel>
                </Principal>
              </Principals>
              <Settings>
                <MultipleInstancesPolicy>IgnoreNew</MultipleInstancesPolicy>
                <DisallowStartIfOnBatteries>false</DisallowStartIfOnBatteries>
                <StopIfGoingOnBatteries>false</StopIfGoingOnBatteries>
                <AllowHardTerminate>true</AllowHardTerminate>
                <StartWhenAvailable>false</StartWhenAvailable>
                <RunOnlyIfNetworkAvailable>false</RunOnlyIfNetworkAvailable>
                <IdleSettings><StopOnIdleEnd>false</StopOnIdleEnd><RestartOnIdle>false</RestartOnIdle></IdleSettings>
                <AllowStartOnDemand>true</AllowStartOnDemand>
                <Enabled>true</Enabled>
                <Hidden>false</Hidden>
                <RunOnlyIfIdle>false</RunOnlyIfIdle>
                <ExecutionTimeLimit>PT2M</ExecutionTimeLimit>
                <Priority>4</Priority>
              </Settings>
              <Actions Context="Author">
                <Exec><Command>"{X(exe)}"</Command><Arguments>{X(argumentos)}</Arguments></Exec>
              </Actions>
            </Task>
            """;
        // Se escribe en la carpeta protegida de Ryses (solo administradores) y no en Temp, para que nadie
        // pueda cambiar la definición entre que se escribe y Windows la lee con privilegios
        Directory.CreateDirectory(Carpeta);
        var archivo = Path.Combine(Carpeta, $"tarea-{Guid.NewGuid():N}.xml");
        try
        {
            File.WriteAllText(archivo, xml, System.Text.Encoding.Unicode);
            return Ejecutar("schtasks.exe", $"/Create /F /TN \"{nombre}\" /XML \"{archivo}\"");
        }
        finally { try { File.Delete(archivo); } catch { } }
    }

    private static int Quitar()
    {
        if (!EsAdmin()) { Anotar("quitar: hace falta permiso de administrador"); return 5; }
        foreach (var nombre in new[] { Tarea, TareaReinicio })
        {
            var (codigo, salida) = Ejecutar("schtasks.exe", $"/Delete /F /TN \"{nombre}\"");
            Anotar($"quitar: tarea {nombre} -> {codigo} {salida.Trim()}");
        }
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

    // ------------------------------------------------------------------ reiniciar
    /// <summary>Reinicia el dispositivo USB del iPhone (el compuesto, no sus interfaces). Al salir de QuickTime,
    /// el servicio de Apple a veces deja de verlo hasta reconectar el cable; esto hace lo mismo sin tocarlo.</summary>
    private static int ReiniciarIphone()
    {
        if (!EsAdmin()) { Anotar("reiniciar: hace falta permiso de administrador"); return 5; }
        int n = 0;
        var set = SetupDiGetClassDevsW(IntPtr.Zero, "USB", IntPtr.Zero, DIGCF_PRESENT | DIGCF_ALLCLASSES);
        if (set == InvalidHandle) throw new System.ComponentModel.Win32Exception();
        try
        {
            for (uint i = 0; ; i++)
            {
                var d = new SP_DEVINFO_DATA { cbSize = (uint)Marshal.SizeOf<SP_DEVINFO_DATA>() };
                if (!SetupDiEnumDeviceInfo(set, i, ref d)) break;
                var hw = Lista(set, ref d, SPDRP_HARDWAREID);
                var esIphone = hw.Any(h => h.StartsWith("USB\\VID_05AC&PID_12", StringComparison.OrdinalIgnoreCase))
                               && !hw.Any(h => h.Contains("&MI_", StringComparison.OrdinalIgnoreCase));
                if (!esIphone) continue;
                Reiniciar(set, ref d);
                n++;
                Anotar($"reiniciar: {Instancia(set, ref d)}");
            }
        }
        finally { SetupDiDestroyDeviceInfoList(set); }
        Anotar($"reiniciar: listo ({n})");
        return n > 0 ? 0 : 3;
    }

    /// <summary>
    /// Devuelve el iPhone al estado normal de Apple: restaura los filtros UMDF que quitó Legacy
    /// y reinicia el USB para que Windows vuelva a cargar sus controladores.
    /// </summary>
    private static int RestaurarApple()
    {
        if (!EsAdmin()) { Anotar("restaurar: hace falta permiso de administrador"); return 5; }
        try
        {
            using var baseKey = RegistryKey.OpenBaseKey(RegistryHive.LocalMachine, RegistryView.Registry64);
            using var usb = baseKey.OpenSubKey(@"SYSTEM\CurrentControlSet\Enum\USB");
            if (usb != null)
                foreach (var dispositivo in usb.GetSubKeyNames())
                {
                    if (!dispositivo.StartsWith("VID_05AC&", StringComparison.OrdinalIgnoreCase)) continue;
                    using var key = usb.OpenSubKey(dispositivo);
                    if (key == null) continue;
                    foreach (var instancia in key.GetSubKeyNames())
                    {
                        if (!instancia.Contains("MI_01", StringComparison.OrdinalIgnoreCase)
                            && !instancia.Contains("MI_00", StringComparison.OrdinalIgnoreCase)) continue;
                        using var k = key.OpenSubKey(instancia, true);
                        if (k == null) continue;
                        k.SetValue("UpperFilters", new[] { "WUDFRd", "AppleKmdfFilter" }, RegistryValueKind.MultiString);
                        Anotar($"restaurar: filtros Apple en {dispositivo}\\{instancia}");
                    }
                }
        }
        catch (Exception ex) { Anotar("restaurar: " + ex.Message); }
        Ejecutar("schtasks.exe", @"/Run /TN ""Ryses\ReiniciarIphone""");
        Anotar("restaurar: USB reiniciado");
        return 0;
    }

    /// <summary>
    /// Quita los filtros UMDF de Apple (WUDFRd + AppleKmdfFilter) de las interfaces del iPhone.
    /// Windows los reinstala al cambiar el driver y vuelven a bloquear el controlador en modo de
    /// usuario (evento 10116), que corta usbmux y deja el video Legacy sin cuadros.
    /// </summary>
    private static void QuitarFiltrosUmdf()
    {
        try
        {
            using var baseKey = RegistryKey.OpenBaseKey(RegistryHive.LocalMachine, RegistryView.Registry64);
            using var usb = baseKey.OpenSubKey(@"SYSTEM\CurrentControlSet\Enum\USB");
            if (usb == null) return;
            foreach (var dispositivo in usb.GetSubKeyNames())
            {
                if (!dispositivo.StartsWith("VID_05AC&", StringComparison.OrdinalIgnoreCase)) continue;
                using var key = usb.OpenSubKey(dispositivo);
                if (key == null) continue;
                foreach (var instancia in key.GetSubKeyNames())
                {
                    using var k = key.OpenSubKey(instancia, true);
                    if (k == null) continue;
                    var actuales = k.GetValue("UpperFilters") as string[] ?? Array.Empty<string>();
                    var limpios = actuales.Where(f => !f.Equals("WUDFRd", StringComparison.OrdinalIgnoreCase)
                                                   && !f.Equals("AppleKmdfFilter", StringComparison.OrdinalIgnoreCase)).ToArray();
                    if (limpios.Length == actuales.Length) continue;
                    if (limpios.Length == 0) k.DeleteValue("UpperFilters", false);
                    else k.SetValue("UpperFilters", limpios, RegistryValueKind.MultiString);
                    Anotar($"UMDF: filtros quitados en {dispositivo}\\{instancia}");
                }
            }
        }
        catch (Exception ex) { Anotar("UMDF: no se pudieron quitar los filtros: " + ex.Message); }
    }

    // ------------------------------------------------------------------ preparar
    private static int Preparar(int segundos)
    {
        if (!EsAdmin()) { Anotar("preparar: hace falta permiso de administrador"); return 5; }
        QuitarFiltrosUmdf();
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
