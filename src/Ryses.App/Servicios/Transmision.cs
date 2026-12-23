using System.Diagnostics;
using System.IO;
using System.Text.RegularExpressions;

namespace Ryses.App;

/// <summary>
/// Ventana con la imagen del iPhone. Usa el motor de video incluido en bin\scrcpy (scrcpy 5.1 modificado,
/// decodifica por GPU con D3D11VA) conectado al puerto que abre el puente: la imagen aparece
/// en cuanto el puente avisa "video", sin pasar por adb.
/// </summary>
public sealed partial class Transmision
{
    public const string Titulo = "Ryses iPhone";
    private Process? _proc;
    private readonly object _candado = new();

    public bool Abierta { get { lock (_candado) return _proc is { HasExited: false }; } }
    public IntPtr Hwnd { get; private set; }
    public int Puerto { get; private set; }

    public event Action<string>? Salida;
    /// <summary>Cuadros mostrados por segundo en la PC y cuadros que llegaron pero se saltaron (la PC no alcanzó a dibujarlos).</summary>
    public event Action<int, int>? Fps;
    public event Action<IntPtr>? VentanaLista;
    public event Action? Cerrada;

    public static IReadOnlyList<string> Argumentos(int puerto, Perfil p)
    {
        var a = new List<string>
        {
            $"--iphone-video={puerto}",
            $"--window-title={Titulo}",
            "--print-fps",
        };
        if (p.Audio) a.Add("--iphone-audio");
        if (p.VideoBuffer > 0) a.Add($"--video-buffer={p.VideoBuffer}");
        if (p.PantallaCompleta) a.Add("--fullscreen");
        if (p.SinBordes) a.Add("--window-borderless");
        if (p.SiempreEncima) a.Add("--always-on-top");
        if (p.VentanaAncho > 0) a.Add($"--window-width={p.VentanaAncho}");
        if (p.VentanaAlto > 0) a.Add($"--window-height={p.VentanaAlto}");
        if (!string.IsNullOrEmpty(p.RenderDriver)) a.Add($"--render-driver={p.RenderDriver}");
        return a;
    }

    public static string Comando(int puerto, Perfil p) =>
        "scrcpy " + string.Join(" ", Argumentos(puerto <= 0 ? 0 : puerto, p).Select(x => x.Contains(' ') ? $"\"{x}\"" : x));

    public bool Abrir(int puerto, Perfil perfil)
    {
        if (Rutas.Scrcpy == null) { Salida?.Invoke("No se encontró el motor de video. Vuelve a instalar Ryses."); return false; }
        Cerrar();
        var psi = new ProcessStartInfo(Rutas.Scrcpy)
        {
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            WorkingDirectory = Path.GetDirectoryName(Rutas.Scrcpy)!,
        };
        foreach (var x in Argumentos(puerto, perfil)) psi.ArgumentList.Add(x);
        if (Rutas.Adb != null) psi.Environment["ADB"] = Rutas.Adb;
        // SDL pone el icono al crear la ventana: le damos nuestro zorro desde el inicio.
        var iconos = Path.Combine(Rutas.Raiz, "bin", "scrcpy", "iconos");
        if (Directory.Exists(iconos)) psi.Environment["SCRCPY_ICON_DIR"] = iconos;
        psi.Environment["SDL_HINT_VIDEO_MINIMIZE_ON_FOCUS_LOSS"] = "0";

        var proc = new Process { StartInfo = psi, EnableRaisingEvents = true };
        proc.OutputDataReceived += (_, e) => Linea(e.Data);
        proc.ErrorDataReceived += (_, e) => Linea(e.Data);
        proc.Exited += (_, _) =>
        {
            bool mio;
            lock (_candado) { mio = ReferenceEquals(proc, _proc); if (mio) _proc = null; }
            if (mio) { Hwnd = IntPtr.Zero; Cerrada?.Invoke(); }
        };
        try
        {
            proc.Start();
            // Perfiles Plus de juego: el motor de video va con prioridad alta para no bajar de FPS
            proc.PriorityClass = perfil.ModoJuego ? ProcessPriorityClass.High : ProcessPriorityClass.AboveNormal;
            proc.BeginOutputReadLine();
            proc.BeginErrorReadLine();
        }
        catch (Exception ex) { Salida?.Invoke("No se pudo abrir la ventana de video: " + ex.Message); return false; }
        lock (_candado) _proc = proc;
        Puerto = puerto;
        _ = BuscarVentanaAsync(proc);
        return true;
    }

    private async Task BuscarVentanaAsync(Process proc)
    {
        try { await BuscarVentanaInternaAsync(proc); }
        catch (InvalidOperationException) { /* la ventana se cerró mientras se buscaba */ }
    }

    private async Task BuscarVentanaInternaAsync(Process proc)
    {
        for (var i = 0; i < 150 && !proc.HasExited; i++)
        {
            var h = Win32.VentanaDeProceso(proc.Id);
            if (h != IntPtr.Zero)
            {
                Hwnd = h;
                VentanaLista?.Invoke(h);
                return;
            }
            await Task.Delay(i < 40 ? 50 : 200);
        }
    }

    private void Linea(string? l)
    {
        if (string.IsNullOrWhiteSpace(l)) return;
        var m = RxFps().Match(l);
        if (m.Success) { Fps?.Invoke(int.Parse(m.Groups[1].Value), m.Groups[2].Success ? int.Parse(m.Groups[2].Value) : 0); return; }
        Salida?.Invoke(l.Trim());
    }

    public void Cerrar()
    {
        Process? p;
        lock (_candado) { p = _proc; _proc = null; }
        Hwnd = IntPtr.Zero;
        if (p == null) return;
        try
        {
            if (!p.HasExited)
            {
                p.CloseMainWindow();
                if (!p.WaitForExit(1500)) p.Kill(entireProcessTree: true);
            }
        }
        catch { }
        finally { p.Dispose(); }
        Cerrada?.Invoke();
    }

    [GeneratedRegex(@"(\d+)\s*fps(?:\s*\(\+(\d+)\s*frames? skipped\))?", RegexOptions.IgnoreCase)]
    private static partial Regex RxFps();
}
