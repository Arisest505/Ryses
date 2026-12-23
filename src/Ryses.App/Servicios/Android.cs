using System.Diagnostics;
using System.IO;
using System.Text;
using System.Text.RegularExpressions;

namespace Ryses.App;

public record DispositivoAndroid(string Serial, string Modelo, string Estado, string Tipo)
{
    public string Titulo => string.IsNullOrEmpty(Modelo) ? Serial : Modelo.Replace('_', ' ');
    public string Detalle => $"{Tipo} · {Serial} · {Estado}";
}

/// <summary>Todo lo de Android: adb (dispositivos, Wi-Fi, resolución, DPI, cursor) y la sesión de scrcpy.</summary>
public sealed partial class Android
{
    private Process? _scrcpy;
    private Process? _control;
    private string _controlSerial = "";
    private int _controlPort;
    private string _controlRemote = "";
    public async Task<bool> AbrirMapeadorAsync(string serial, CanalMapeador canal)
    {
        if (Rutas.Adb == null || Rutas.Scrcpy == null || string.IsNullOrWhiteSpace(serial)) return false;
        await CerrarMapeadorAsync();
        var id = Random.Shared.Next(1, int.MaxValue).ToString("x8");
        var remote = "/data/local/tmp/ryses-control-" + id + ".jar";
        var server = Path.Combine(Path.GetDirectoryName(Rutas.Scrcpy)!, "scrcpy-server");
        if (!File.Exists(server)) return false;
        var (push, _) = await AdbAsync(S(serial) + $"push \"{server}\" {remote}");
        if (push != 0) return false;
        _controlSerial = serial; _controlRemote = remote;
        var (code, output) = await AdbAsync(S(serial) + $"forward tcp:0 localabstract:scrcpy_{id}");
        if (code != 0 || !int.TryParse(output.Trim(), out _controlPort)) { await CerrarMapeadorAsync(); return false; }
        var psi = new ProcessStartInfo(Rutas.Adb, S(serial) + $"shell CLASSPATH={remote} app_process / com.genymobile.scrcpy.Server 5.1 scid={id} video=false audio=false control=true tunnel_forward=true send_device_meta=false clipboard_autosync=false cleanup=false") { UseShellExecute=false, CreateNoWindow=true, RedirectStandardOutput=true, RedirectStandardError=true };
        try {
            _control = Process.Start(psi);
            if (_control == null) { await CerrarMapeadorAsync(); return false; }
            _control.OutputDataReceived += (_,e) => { if (e.Data != null) Salida?.Invoke(e.Data); };
            _control.ErrorDataReceived += (_,e) => { if (e.Data != null) Salida?.Invoke(e.Data); };
            _control.BeginOutputReadLine(); _control.BeginErrorReadLine();
            for (int i=0;i<6 && !_control.HasExited;i++) { await Task.Delay(350); if (await canal.ConectarAndroidAsync(_controlPort)) return true; }
        } catch (Exception ex) { Salida?.Invoke(ex.Message); }
        await CerrarMapeadorAsync(); return false;
    }
    public async Task CerrarMapeadorAsync()
    {
        var p = _control; var serial = _controlSerial; var port = _controlPort; var remote = _controlRemote;
        _control = null; _controlPort = 0; _controlSerial = _controlRemote = "";
        try { if (p != null && !p.HasExited) p.Kill(true); } catch { }
        p?.Dispose();
        if (port > 0) await AdbAsync(S(serial) + $"forward --remove tcp:{port}");
        if (remote.Length > 0) await AdbAsync(S(serial) + $"shell rm -f {remote}");
    }
    public IntPtr Hwnd { get; private set; }

    public bool Disponible => Rutas.Adb != null;
    public bool ScrcpyDisponible => Rutas.Scrcpy != null;
    public bool SesionActiva => _scrcpy is { HasExited: false };

    public event Action<string>? Salida;
    public event Action<int>? Fps;
    public event Action? SesionTerminada;
    public event Action<IntPtr>? VentanaLista;

    // ------------------------------------------------------------------ adb

    public async Task<(int codigo, string texto)> AdbAsync(string argumentos, int msLimite = 15000)
    {
        if (Rutas.Adb == null) return (-1, "adb no encontrado");
        return await EjecutarAsync(Rutas.Adb, argumentos, msLimite);
    }

    private static async Task<(int, string)> EjecutarAsync(string exe, string argumentos, int msLimite)
    {
        var psi = new ProcessStartInfo(exe, argumentos)
        {
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            StandardOutputEncoding = Encoding.UTF8,
            WorkingDirectory = Path.GetDirectoryName(exe) ?? "",
        };
        try
        {
            using var p = Process.Start(psi)!;
            var salida = p.StandardOutput.ReadToEndAsync();
            var error = p.StandardError.ReadToEndAsync();
            using var cts = new CancellationTokenSource(msLimite);
            try { await p.WaitForExitAsync(cts.Token); }
            catch (OperationCanceledException) { try { p.Kill(true); } catch { } return (-2, "Tiempo agotado"); }
            return (p.ExitCode, ((await salida) + (await error)).Trim());
        }
        catch (Exception ex) { return (-1, ex.Message); }
    }

    private static string S(string serial) => string.IsNullOrEmpty(serial) ? "" : $"-s {serial} ";

    public async Task<List<DispositivoAndroid>> DispositivosAsync()
    {
        var (codigo, texto) = await AdbAsync("devices -l");
        if (codigo != 0) return new();
        var lista = new List<DispositivoAndroid>();
        foreach (var linea in texto.Split('\n').Skip(1))
        {
            var partes = linea.Trim().Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries);
            if (partes.Length < 2 || partes[1] is not ("device" or "unauthorized" or "offline" or "recovery" or "sideload")) continue;
            var modelo = partes.FirstOrDefault(x => x.StartsWith("model:"))?[6..] ?? "";
            var serial = partes[0];
            var tipo = serial.StartsWith("emulator-") ? "Emulador" : serial.Contains(':') ? "Wi-Fi" : "USB";
            lista.Add(new DispositivoAndroid(serial, modelo, partes[1], tipo));
        }
        return lista;
    }

    public async Task<string?> DetectarIpAsync(string serial)
    {
        var (_, texto) = await AdbAsync(S(serial) + "shell ip route");
        var m = RxSrc().Match(texto);
        if (m.Success) return m.Groups[1].Value;
        (_, texto) = await AdbAsync(S(serial) + "shell ip -f inet addr show wlan0");
        m = RxInet().Match(texto);
        return m.Success ? m.Groups[1].Value : null;
    }

    public async Task<bool> HabilitarPuertoAsync(string serial, int puerto)
    {
        var (c, t) = await AdbAsync(S(serial) + $"tcpip {puerto}");
        Salida?.Invoke(t);
        return c == 0;
    }

    public async Task<bool> ConectarWifiAsync(string ip, int puerto)
    {
        var (_, t) = await AdbAsync($"connect {ip}:{puerto}", 10000);
        Salida?.Invoke(t);
        return t.Contains("connected", StringComparison.OrdinalIgnoreCase) && !t.Contains("cannot", StringComparison.OrdinalIgnoreCase);
    }

    public async Task DesconectarWifiAsync() => Salida?.Invoke((await AdbAsync("disconnect")).texto);

    public async Task ReiniciarAdbAsync()
    {
        await AdbAsync("kill-server");
        Salida?.Invoke((await AdbAsync("start-server", 20000)).texto);
    }

    public async Task<string> ResolucionAsync(string serial) => (await AdbAsync(S(serial) + "shell wm size")).texto;
    public async Task<string> AplicarResolucionAsync(string serial, string valor) => (await AdbAsync(S(serial) + $"shell wm size {valor}")).texto;
    public async Task<string> RestablecerResolucionAsync(string serial) => (await AdbAsync(S(serial) + "shell wm size reset")).texto;
    public async Task<string> DpiAsync(string serial) => (await AdbAsync(S(serial) + "shell wm density")).texto;
    public async Task<string> AplicarDpiAsync(string serial, int dpi) => (await AdbAsync(S(serial) + $"shell wm density {dpi}")).texto;
    public async Task<string> RestablecerDpiAsync(string serial) => (await AdbAsync(S(serial) + "shell wm density reset")).texto;
    public async Task<string> VelocidadCursorAsync(string serial, int v) => (await AdbAsync(S(serial) + $"shell settings put system pointer_speed {Math.Clamp(v, -7, 7)}")).texto;

    public async Task<int?> BateriaAsync(string serial)
    {
        var (_, t) = await AdbAsync(S(serial) + "shell dumpsys battery", 5000);
        var m = RxNivel().Match(t);
        return m.Success ? int.Parse(m.Groups[1].Value) : null;
    }

    /// <summary>Lista los codificadores de video del teléfono (scrcpy --list-encoders).</summary>
    public async Task<List<string>> CodificadoresAsync(string serial)
    {
        if (Rutas.Scrcpy == null) return new();
        var (_, t) = await EjecutarAsync(Rutas.Scrcpy, S(serial) + "--list-encoders", 20000);
        return RxEncoder().Matches(t).Select(m => $"{m.Groups[1].Value}|{m.Groups[2].Value}").Distinct().ToList();
    }

    // ------------------------------------------------------------------ scrcpy

    private static readonly HashSet<string> ModsValidos = new(StringComparer.OrdinalIgnoreCase)
        { "lctrl", "rctrl", "lalt", "ralt", "lsuper", "rsuper" };

    public static List<string> Argumentos(Perfil p, Config c)
    {
        var a = new List<string> { "--window-title=Ryses Android" };
        if (!string.IsNullOrEmpty(c.Serial)) a.Add($"--serial={c.Serial}");
        if (c.Otg)
        {
            a.Add("--otg");
            return a;
        }

        if (!p.Video) a.Add("--no-video");
        else
        {
            if (p.Fps > 0) a.Add($"--max-fps={p.Fps}");
            if (p.Bitrate > 0) a.Add($"--video-bit-rate={p.Bitrate}M");
            if (p.MaxSize > 0 && !p.PantallaVirtual) a.Add($"--max-size={p.MaxSize}");
            if (!string.IsNullOrEmpty(p.VideoCodec)) a.Add($"--video-codec={p.VideoCodec}");
            if (!string.IsNullOrEmpty(p.VideoEncoder)) a.Add($"--video-encoder={p.VideoEncoder}");
            if (p.VideoBuffer > 0) a.Add($"--video-buffer={p.VideoBuffer}");
            if (p.MostrarFps) a.Add("--print-fps");
        }
        if (p.PantallaVirtual)
        {
            var res = string.IsNullOrWhiteSpace(p.VdResolucion) ? "" : p.VdResolucion.Trim();
            a.Add(p.VdDpi > 0 ? $"--new-display={res}/{p.VdDpi}" : $"--new-display={res}");
        }
        if (!string.IsNullOrWhiteSpace(p.IniciarApp)) a.Add($"--start-app={p.IniciarApp.Trim()}");

        if (!p.Audio) a.Add("--no-audio");
        else
        {
            if (!string.IsNullOrEmpty(p.AudioCodec)) a.Add($"--audio-codec={p.AudioCodec}");
            if (p.AudioBitrate > 0) a.Add($"--audio-bit-rate={p.AudioBitrate}K");
            if (p.AudioBuffer > 0) a.Add($"--audio-buffer={p.AudioBuffer}");
            if (p.AudioDoble) a.Add("--audio-dup");
        }

        if (p.PantallaCompleta) a.Add("--fullscreen");
        if (p.VentanaAncho > 0) a.Add($"--window-width={p.VentanaAncho}");
        if (p.VentanaAlto > 0) a.Add($"--window-height={p.VentanaAlto}");
        if (p.SinBordes) a.Add("--window-borderless");
        if (p.SiempreEncima) a.Add("--always-on-top");
        if (!string.IsNullOrEmpty(p.RenderDriver)) a.Add($"--render-driver={p.RenderDriver}");

        if (p.EvitarSuspensionPc) a.Add("--disable-screensaver");
        if (p.MantenerActivo) a.Add("--stay-awake");
        if (p.ApagarPantalla) a.Add("--turn-screen-off");
        if (ModsValidos.Contains(p.TeclaMod)) a.Add($"--shortcut-mod={p.TeclaMod.ToLowerInvariant()}");

        a.Add($"--keyboard={p.Teclado}");
        a.Add($"--mouse={p.Mouse}");
        if (p.Gamepad != "disabled") a.Add($"--gamepad={p.Gamepad}");
        if (p.PasarClics && p.Mouse != "disabled") a.Add("--mouse-bind=++++");
        return a;
    }

    public static string Comando(Perfil p, Config c) => "scrcpy " + string.Join(" ", Argumentos(p, c));

    public bool IniciarScrcpy(Perfil p, Config c)
    {
        if (Rutas.Scrcpy == null) { Salida?.Invoke("No se encontró el motor de Android. Vuelve a instalar Ryses."); return false; }
        DetenerScrcpy();
        var psi = new ProcessStartInfo(Rutas.Scrcpy)
        {
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            WorkingDirectory = Path.GetDirectoryName(Rutas.Scrcpy)!,
        };
        foreach (var arg in Argumentos(p, c)) psi.ArgumentList.Add(arg);
        if (Rutas.Adb != null) psi.Environment["ADB"] = Rutas.Adb;

        var proc = new Process { StartInfo = psi, EnableRaisingEvents = true };
        proc.OutputDataReceived += (_, e) => Linea(e.Data);
        proc.ErrorDataReceived += (_, e) => Linea(e.Data);
        proc.Exited += (_, _) => { if (ReferenceEquals(proc, _scrcpy)) { _scrcpy = null; Hwnd = IntPtr.Zero; SesionTerminada?.Invoke(); } };
        try
        {
            proc.Start();
            proc.BeginOutputReadLine();
            proc.BeginErrorReadLine();
            _scrcpy = proc;
            _ = BuscarVentanaAsync(proc);
            Salida?.Invoke(Comando(p, c));
            return true;
        }
        catch (Exception ex) { Salida?.Invoke("No se pudo iniciar el motor de Android: " + ex.Message); return false; }
    }

    private async Task BuscarVentanaAsync(Process proc)
    {
        for (var i = 0; i < 150 && ReferenceEquals(proc, _scrcpy) && !proc.HasExited; i++)
        {
            var h = Win32.VentanaDeProceso(proc.Id);
            if (h != IntPtr.Zero) { Hwnd = h; VentanaLista?.Invoke(h); return; }
            await Task.Delay(100);
        }
    }

    private void Linea(string? l)
    {
        if (string.IsNullOrWhiteSpace(l)) return;
        var m = RxFps().Match(l);
        if (m.Success) { Fps?.Invoke(int.Parse(m.Groups[1].Value)); return; }
        Salida?.Invoke(l.Trim());
    }

    public void DetenerScrcpy()
    {
        var p = _scrcpy; _scrcpy = null;
        Hwnd = IntPtr.Zero;
        if (p == null) return;
        try { if (!p.HasExited) p.Kill(true); } catch { }
    }

    [GeneratedRegex(@"src (\d+\.\d+\.\d+\.\d+)")] private static partial Regex RxSrc();
    [GeneratedRegex(@"inet (\d+\.\d+\.\d+\.\d+)")] private static partial Regex RxInet();
    [GeneratedRegex(@"level: (\d+)")] private static partial Regex RxNivel();
    [GeneratedRegex(@"(\d+) fps")] private static partial Regex RxFps();
    [GeneratedRegex(@"--video-codec=(\w+)\s+--video-encoder=([\w.\-]+)")] private static partial Regex RxEncoder();
}
