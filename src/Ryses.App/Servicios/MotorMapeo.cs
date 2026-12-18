using System.Runtime.InteropServices;
using System.Windows.Input;

namespace Ryses.App;

/// <summary>
/// Convierte teclado y mouse en toques del iPhone mientras la ventana de transmisión tiene el foco.
/// F1 (o la tecla del perfil) activa/desactiva; Escape sale; Alt deja el mouse libre.
/// Usa ganchos de bajo nivel (WH_KEYBOARD_LL / WH_MOUSE_LL) instalados en el hilo de la interfaz.
/// </summary>
public sealed class MotorMapeo : IDisposable
{
    private const ulong PunteroJoystick = 1;
    private const ulong PunteroBoton = 100;
    private const double FactorCamara = 0.0009;

    private readonly CanalMapeador _canal;
    private readonly Win32.HookProc _procTeclado, _procMouse;
    private IntPtr _ganchoTeclado, _ganchoMouse;

    private PerfilMapeo? _perfil;
    private readonly HashSet<string> _teclasJoy = new(StringComparer.OrdinalIgnoreCase);
    private readonly HashSet<int> _botonesAbajo = new();
    private readonly Dictionary<int, CancellationTokenSource> _repeticiones = new();
    private bool _joyAbajo;
    private (double x, double y) _joyPos;
    private bool _camAbajo;
    private ulong _punteroCam = 10;
    private (double x, double y) _camPos;
    private Win32.POINT _ancla;

    public IntPtr Ventana { get; set; }
    /// <summary>Área de la imagen en pantalla (píxeles físicos), la calcula la capa de marcas.</summary>
    public Win32.RECT Imagen { get; set; }
    public double Sensibilidad { get; set; } = 1.0;
    public bool Activo { get; private set; }
    public bool Libre { get; private set; }
    public PerfilMapeo? Perfil => _perfil;

    public event Action? Cambio;
    public event Action<string>? Aviso;

    public MotorMapeo(CanalMapeador canal)
    {
        _canal = canal;
        _procTeclado = Teclado;
        _procMouse = Mouse;
    }

    public void Cargar(PerfilMapeo? perfil)
    {
        Desactivar();
        _perfil = perfil;
        Cambio?.Invoke();
    }

    public void Instalar()
    {
        if (_ganchoTeclado != IntPtr.Zero) return;
        var mod = Win32.GetModuleHandle(null);
        _ganchoTeclado = Win32.SetWindowsHookEx(Win32.WH_KEYBOARD_LL, _procTeclado, mod, 0);
        _ganchoMouse = Win32.SetWindowsHookEx(Win32.WH_MOUSE_LL, _procMouse, mod, 0);
        if (_ganchoTeclado == IntPtr.Zero || _ganchoMouse == IntPtr.Zero) Aviso?.Invoke("No se pudieron instalar los ganchos del mapeador");
    }

    public void Quitar()
    {
        Desactivar();
        if (_ganchoTeclado != IntPtr.Zero) Win32.UnhookWindowsHookEx(_ganchoTeclado);
        if (_ganchoMouse != IntPtr.Zero) Win32.UnhookWindowsHookEx(_ganchoMouse);
        _ganchoTeclado = _ganchoMouse = IntPtr.Zero;
    }

    private bool EnFoco => Ventana != IntPtr.Zero && Win32.GetForegroundWindow() == Ventana;
    private double Aspecto => Imagen.Alto > 0 ? (double)Imagen.Ancho / Imagen.Alto : (_perfil?.AspectoOrigen > 0 ? _perfil.AspectoOrigen : 2.167);

    // ------------------------------------------------------------------ Activar / desactivar

    public void Alternar() { if (Activo) Desactivar(); else Activar(); }

    public void Activar()
    {
        if (_perfil == null) { Aviso?.Invoke("Elige un perfil de mapeo en la sección Mapeador"); return; }
        if (!_canal.Conectado) { Aviso?.Invoke("El canal del mapeador no está conectado todavía"); return; }
        Activo = true;
        Libre = false;
        CapturarMouse();
        Win32.OcultarCursor();
        BajarCamara();
        Cambio?.Invoke();
    }

    public void Desactivar()
    {
        if (!Activo) return;
        Activo = false;
        Libre = false;
        SoltarTodo();
        Win32.LiberarCursor(IntPtr.Zero);
        Win32.MostrarCursor();
        Cambio?.Invoke();
    }

    /// <summary>Se llama periódicamente: si la ventana pierde el foco se suelta todo.</summary>
    public void Vigilar()
    {
        if (Activo && !EnFoco) { Desactivar(); return; }
        if (Activo) Win32.OcultarCursor();   // los clics pueden volver a mostrarlo
    }

    private void CapturarMouse()
    {
        var r = Imagen.Ancho > 0 ? Imagen : (Win32.AreaCliente(Ventana) ?? default);
        if (r.Ancho <= 0) return;
        Win32.ClipCursor(ref r);
        _ancla = new Win32.POINT { X = r.Left + r.Ancho / 2, Y = r.Top + r.Alto / 2 };
        Win32.SetCursorPos(_ancla.X, _ancla.Y);
    }

    private void SoltarTodo()
    {
        foreach (var c in _repeticiones.Values) c.Cancel();
        _repeticiones.Clear();
        foreach (var i in _botonesAbajo) _canal.Tocar(PunteroBoton + (ulong)i, 1, 0, 0);
        _botonesAbajo.Clear();
        _teclasJoy.Clear();
        if (_joyAbajo) { _canal.Tocar(PunteroJoystick, 1, _joyPos.x, _joyPos.y); _joyAbajo = false; }
        SubirCamara();
    }

    // ------------------------------------------------------------------ Cámara (mouse)

    private void BajarCamara()
    {
        var c = _perfil?.Camara;
        if (c is not { Activo: true } || Libre) return;
        _punteroCam = _punteroCam == 10 ? 11UL : 10UL;
        _camPos = (c.Cx, c.Cy);
        _canal.Tocar(_punteroCam, 0, _camPos.x, _camPos.y);
        _camAbajo = true;
    }

    private void SubirCamara()
    {
        if (!_camAbajo) return;
        _canal.Tocar(_punteroCam, 1, _camPos.x, _camPos.y);
        _camAbajo = false;
    }

    private void MoverCamara(int dx, int dy)
    {
        var c = _perfil?.Camara;
        if (c is not { Activo: true } || !_camAbajo) return;
        var k = FactorCamara * Sensibilidad;
        var nx = _camPos.x + dx * c.SensX * k * (c.InvertirX ? -1 : 1);
        var ny = _camPos.y + dy * c.SensY * k * Aspecto * (c.InvertirY ? -1 : 1);
        var lejos = Math.Sqrt(Math.Pow(nx - c.Cx, 2) + Math.Pow((ny - c.Cy) / Aspecto, 2)) > Math.Max(0.03, c.Zona / 2);
        if (lejos || nx is < 0.01 or > 0.99 || ny is < 0.01 or > 0.99)
        {
            // Se acabó el recorrido: se levanta el dedo y se vuelve a apoyar en el centro de la zona
            SubirCamara();
            BajarCamara();
            return;
        }
        _camPos = (nx, ny);
        _canal.Tocar(_punteroCam, 2, nx, ny);
    }

    // ------------------------------------------------------------------ Joystick

    private void ActualizarJoystick()
    {
        var j = _perfil?.Joystick;
        if (j is not { Activo: true }) return;
        double dx = 0, dy = 0;
        foreach (var t in _teclasJoy)
            if (j.Teclas.TryGetValue(t, out var v) && v.Length >= 2) { dx += v[0]; dy += v[1]; }
        var largo = Math.Sqrt(dx * dx + dy * dy);
        if (largo < 0.01)
        {
            if (_joyAbajo) { _canal.Tocar(PunteroJoystick, 1, _joyPos.x, _joyPos.y); _joyAbajo = false; }
            return;
        }
        dx /= largo; dy /= largo;
        var destino = (j.Cx + dx * j.Radio, j.Cy + dy * j.Radio * Aspecto);
        if (!_joyAbajo)
        {
            _canal.Tocar(PunteroJoystick, 0, j.Cx, j.Cy);
            _joyAbajo = true;
            _joyPos = destino;
            _ = MoverLuego(PunteroJoystick, destino, 16);
            return;
        }
        _joyPos = destino;
        _canal.Tocar(PunteroJoystick, 2, destino.Item1, destino.Item2);
    }

    private async Task MoverLuego(ulong puntero, (double x, double y) p, int ms)
    {
        await Task.Delay(ms);
        if (puntero == PunteroJoystick && !_joyAbajo) return;
        _canal.Tocar(puntero, 2, p.x, p.y);
    }

    // ------------------------------------------------------------------ Botones

    private void Boton(int i, bool abajo)
    {
        var b = _perfil!.Botones[i];
        var modo = (b.Modo ?? "tap").ToLowerInvariant();
        var puntero = PunteroBoton + (ulong)i;
        if (abajo)
        {
            if (!_botonesAbajo.Add(i)) return;   // repetición automática del teclado
            switch (modo)
            {
                case "hold":
                    _canal.Tocar(puntero, 0, b.X, b.Y);
                    break;
                case "repeat":
                    var cts = new CancellationTokenSource();
                    _repeticiones[i] = cts;
                    _ = Repetir(puntero, b, Math.Max(40, b.RepetirMs), cts.Token);
                    break;
                case "swipe":
                    _ = Deslizar(puntero, b);
                    break;
                default:
                    if (b.Sostener) { _canal.Tocar(puntero, 0, b.X, b.Y); break; }
                    _ = Toque(puntero, b.X, b.Y, Math.Max(30, b.DuracionMs));
                    break;
            }
        }
        else
        {
            if (!_botonesAbajo.Remove(i)) return;
            if (_repeticiones.Remove(i, out var c)) c.Cancel();
            if (modo == "hold" || (modo is "tap" && b.Sostener)) _canal.Tocar(puntero, 1, b.X, b.Y);
        }
    }

    private async Task Toque(ulong puntero, double x, double y, int ms)
    {
        _canal.Tocar(puntero, 0, x, y);
        await Task.Delay(ms);
        _canal.Tocar(puntero, 1, x, y);
    }

    private async Task Repetir(ulong puntero, BotonMapeo b, int cada, CancellationToken ct)
    {
        while (!ct.IsCancellationRequested)
        {
            await Toque(puntero, b.X, b.Y, 30);
            try { await Task.Delay(cada, ct); } catch (TaskCanceledException) { }
        }
    }

    private async Task Deslizar(ulong puntero, BotonMapeo b)
    {
        var pasos = 8;
        var ms = Math.Max(80, b.DuracionMs);
        _canal.Tocar(puntero, 0, b.X, b.Y);
        for (var k = 1; k <= pasos; k++)
        {
            await Task.Delay(ms / pasos);
            _canal.Tocar(puntero, 2, b.X + (b.X2 - b.X) * k / pasos, b.Y + (b.Y2 - b.Y) * k / pasos);
        }
        _canal.Tocar(puntero, 1, b.X2, b.Y2);
    }

    // ------------------------------------------------------------------ Nombres de teclas

    private static IEnumerable<string> Nombres(uint vk)
    {
        var k = KeyInterop.KeyFromVirtualKey((int)vk);
        yield return k.ToString();
        switch (k)
        {
            case Key.LeftShift or Key.RightShift: yield return "Shift"; break;
            case Key.LeftCtrl or Key.RightCtrl: yield return "Ctrl"; yield return "Control"; break;
            case Key.LeftAlt or Key.RightAlt or Key.System: yield return "Alt"; break;
            case Key.CapsLock: yield return "CapsLock"; break;
            case Key.Escape: yield return "Esc"; break;
            case Key.Return: yield return "Enter"; break;
            case >= Key.D0 and <= Key.D9: yield return ((int)(k - Key.D0)).ToString(); break;
            case >= Key.NumPad0 and <= Key.NumPad9: yield return "Num" + (int)(k - Key.NumPad0); break;
        }
        if (vk == 0xA4 || vk == 0xA5 || vk == 0x12) yield return "Alt";
    }

    private static bool Es(string? nombre, IEnumerable<string> nombres) =>
        !string.IsNullOrEmpty(nombre) && nombres.Any(n => string.Equals(n, nombre, StringComparison.OrdinalIgnoreCase));

    // ------------------------------------------------------------------ Entrada común

    /// <returns>true si el evento se consume (no llega a la ventana).</returns>
    private bool Entrada(IReadOnlyCollection<string> nombres, bool abajo)
    {
        var p = _perfil;
        if (p == null) return false;
        if (Es(p.TeclaActivar, nombres))
        {
            if (abajo) Alternar();
            return true;
        }
        if (!Activo) return false;
        if (Es(p.TeclaSalir, nombres)) { if (abajo) Desactivar(); return true; }
        if (p.Camara is { Activo: true } c && Es(c.TeclaMouseLibre, nombres))
        {
            if (abajo && !Libre) { Libre = true; SubirCamara(); Win32.LiberarCursor(IntPtr.Zero); Win32.MostrarCursor(); Cambio?.Invoke(); }
            else if (!abajo && Libre) { Libre = false; CapturarMouse(); Win32.OcultarCursor(); BajarCamara(); Cambio?.Invoke(); }
            return true;
        }
        var usado = false;
        if (p.Joystick is { Activo: true } j)
        {
            foreach (var t in j.Teclas.Keys)
                if (Es(t, nombres))
                {
                    if (abajo) _teclasJoy.Add(t); else _teclasJoy.Remove(t);
                    usado = true;
                }
            if (usado) ActualizarJoystick();
        }
        for (var i = 0; i < p.Botones.Count; i++)
            if (Es(p.Botones[i].Tecla, nombres)) { Boton(i, abajo); usado = true; }
        return usado;
    }

    private IntPtr Teclado(int code, IntPtr w, IntPtr l)
    {
        if (code >= 0)
        {
            try
            {
                var d = Marshal.PtrToStructure<Win32.KBDLLHOOKSTRUCT>(l);
                if ((d.flags & Win32.LLKHF_INJECTED) == 0 && EnFoco)
                {
                    var m = (int)w;
                    var abajo = m is Win32.WM_KEYDOWN or Win32.WM_SYSKEYDOWN;
                    var nombres = Nombres(d.vkCode).ToList();
                    if (Entrada(nombres, abajo)) return 1;
                }
            }
            catch (Exception ex) { Aviso?.Invoke("Mapeador: " + ex.Message); }
        }
        return Win32.CallNextHookEx(_ganchoTeclado, code, w, l);
    }

    private IntPtr Mouse(int code, IntPtr w, IntPtr l)
    {
        if (code >= 0)
        {
            try
            {
                var d = Marshal.PtrToStructure<Win32.MSLLHOOKSTRUCT>(l);
                if ((d.flags & Win32.LLMHF_INJECTED) == 0 && EnFoco)
                {
                    var m = (int)w;
                    if (m == Win32.WM_MOUSEMOVE)
                    {
                        if (Activo && !Libre)
                        {
                            MoverCamara(d.pt.X - _ancla.X, d.pt.Y - _ancla.Y);
                            return 1;   // el cursor no se mueve: solo cuenta el desplazamiento
                        }
                    }
                    else
                    {
                        string? nombre = m switch
                        {
                            Win32.WM_LBUTTONDOWN or Win32.WM_LBUTTONUP => "mouse_left",
                            Win32.WM_RBUTTONDOWN or Win32.WM_RBUTTONUP => "mouse_right",
                            Win32.WM_MBUTTONDOWN or Win32.WM_MBUTTONUP => "mouse_middle",
                            Win32.WM_XBUTTONDOWN or Win32.WM_XBUTTONUP => (d.mouseData >> 16) == 1 ? "mouse_x1" : "mouse_x2",
                            _ => null,
                        };
                        if (nombre != null)
                        {
                            var abajo = m is Win32.WM_LBUTTONDOWN or Win32.WM_RBUTTONDOWN or Win32.WM_MBUTTONDOWN or Win32.WM_XBUTTONDOWN;
                            if (!Libre && (Entrada(new[] { nombre }, abajo) || Activo)) return 1;
                        }
                    }
                }
            }
            catch (Exception ex) { Aviso?.Invoke("Mapeador: " + ex.Message); }
        }
        return Win32.CallNextHookEx(_ganchoMouse, code, w, l);
    }

    public void Dispose() => Quitar();
}
