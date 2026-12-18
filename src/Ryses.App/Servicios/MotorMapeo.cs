using System.Runtime.InteropServices;
using System.Windows.Input;
using System.Windows.Interop;

namespace Ryses.App;

/// <summary>
/// Convierte teclado y mouse en toques del iPhone mientras la ventana de transmisión tiene el foco.
/// F1 (o la tecla del perfil) activa/desactiva y además suelta todos los dedos (tecla de pánico);
/// Escape sale; Alt deja el mouse libre.
/// Usa ganchos de bajo nivel (WH_KEYBOARD_LL / WH_MOUSE_LL) instalados en el hilo de la interfaz.
/// La cámara lee el mouse con Raw Input (conteos reales del sensor, sin la aceleración de Windows);
/// si Raw Input no llega, usa el desplazamiento del gancho como respaldo.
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
    private readonly List<string> _teclasJoy = new();   // en orden de pulsación (para "última tecla gana")
    private bool _caminando;
    private bool _botonesMira;     // la tecla de la mira está abajo (evita que la repetición del teclado alterne)
    private bool _mira;
    private HwndSource? _raw;
    private bool _rawActivo;        // ya llegó movimiento por Raw Input: se ignora el del gancho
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
    /// <summary>Con la mira puesta (ADS).</summary>
    public bool Mira => _mira;
    public bool Activo { get; private set; }
    public bool Libre { get; private set; }
    public PerfilMapeo? Perfil => _perfil;

    public event Action? Cambio;
    public event Action<string>? Aviso;
    /// <summary>Texto corto para mostrar sobre la imagen (sensibilidad, mira…).</summary>
    public event Action<string>? Notificacion;
    /// <summary>La sensibilidad general cambió desde el teclado (para guardarla en la configuración).</summary>
    public event Action<double>? SensibilidadCambiada;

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
        InstalarRaw();
    }

    /// <summary>Ventana invisible que recibe WM_INPUT del mouse aunque el foco esté en la imagen del iPhone.</summary>
    private void InstalarRaw()
    {
        if (_raw != null) return;
        try
        {
            _raw = new HwndSource(new HwndSourceParameters("ryses-raw") { ParentWindow = new IntPtr(-3), WindowStyle = 0, Width = 0, Height = 0 });
            _raw.AddHook(MensajeRaw);
            var dev = new[] { new Win32.RAWINPUTDEVICE { usUsagePage = 1, usUsage = 2, dwFlags = Win32.RIDEV_INPUTSINK, hwndTarget = _raw.Handle } };
            if (!Win32.RegisterRawInputDevices(dev, 1, (uint)Marshal.SizeOf<Win32.RAWINPUTDEVICE>()))
            {
                _raw.Dispose(); _raw = null;
            }
        }
        catch { _raw = null; }
    }

    private void QuitarRaw()
    {
        if (_raw == null) return;
        try
        {
            var dev = new[] { new Win32.RAWINPUTDEVICE { usUsagePage = 1, usUsage = 2, dwFlags = Win32.RIDEV_REMOVE, hwndTarget = IntPtr.Zero } };
            Win32.RegisterRawInputDevices(dev, 1, (uint)Marshal.SizeOf<Win32.RAWINPUTDEVICE>());
            _raw.RemoveHook(MensajeRaw);
            _raw.Dispose();
        }
        catch { }
        _raw = null;
        _rawActivo = false;
    }

    private IntPtr MensajeRaw(IntPtr hwnd, int msg, IntPtr w, IntPtr l, ref bool handled)
    {
        if (msg != Win32.WM_INPUT) return IntPtr.Zero;
        try
        {
            if (Win32.LeerMovimientoRaw(l, out var dx, out var dy) && (dx != 0 || dy != 0) && Activo && !Libre && EnFoco)
            {
                _rawActivo = true;   // desde ahora la cámara usa solo Raw Input
                MoverCamara(dx, dy);
            }
        }
        catch { }
        return IntPtr.Zero;
    }

    public void Quitar()
    {
        Desactivar();
        if (_ganchoTeclado != IntPtr.Zero) Win32.UnhookWindowsHookEx(_ganchoTeclado);
        if (_ganchoMouse != IntPtr.Zero) Win32.UnhookWindowsHookEx(_ganchoMouse);
        _ganchoTeclado = _ganchoMouse = IntPtr.Zero;
        QuitarRaw();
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
        _rawActivo = false;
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
        _mira = false;
        _caminando = false;
        SoltarTodo();
        // Tecla de pánico: se sueltan también los dedos que pudieran haber quedado apoyados
        var todos = new List<ulong> { PunteroJoystick, 10, 11 };
        for (var i = 0; i < (_perfil?.Botones.Count ?? 0); i++) todos.Add(PunteroBoton + (ulong)i);
        _canal.Soltar(todos);
        Win32.LiberarCursor(IntPtr.Zero);
        Win32.MostrarCursor();
        Cambio?.Invoke();
    }

    /// <summary>Se llama periódicamente: si la ventana pierde el foco se suelta todo.</summary>
    public void Vigilar()
    {
        if (Activo && !EnFoco) { Desactivar(); return; }
        if (Activo && !Libre) Win32.OcultarCursor();   // los clics pueden volver a mostrarlo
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
        _disparoIdx = -1;
        _teclasJoy.Clear();
        if (_joyAbajo) { _canal.Tocar(PunteroJoystick, 1, _joyPos.x, _joyPos.y); _joyAbajo = false; }
        SubirCamara();
    }

    // ------------------------------------------------------------------ Cámara (mouse)

    /// <summary>Recorrido mínimo del dedo de la cámara antes de recentrar (fracción del ancho de la imagen).</summary>
    private const double RecorridoMinimo = 0.12;
    /// <summary>Tiempo mínimo entre dos recentrados: evita ráfagas de toques sobre los botones de alrededor.</summary>
    private const long RecentradoMinimoMs = 90;
    private readonly System.Diagnostics.Stopwatch _reloj = System.Diagnostics.Stopwatch.StartNew();
    private long _ultimoRecentrado = -1000;
    private int _disparoIdx = -1;              // botón de disparo apretado con "apuntar desde el disparo"
    private (double x, double y) _centroCam;

    private void BajarCamara()
    {
        var c = _perfil?.Camara;
        if (c is not { Activo: true } || Libre) return;
        _punteroCam = _punteroCam == 10 ? 11UL : 10UL;
        _centroCam = _disparoIdx >= 0 && _disparoIdx < _perfil!.Botones.Count
            ? (_perfil.Botones[_disparoIdx].X, _perfil.Botones[_disparoIdx].Y)
            : (c.Cx, c.Cy);
        _camPos = _centroCam;
        _canal.Tocar(_punteroCam, 0, _camPos.x, _camPos.y);
        _camAbajo = true;
        _ultimoRecentrado = _reloj.ElapsedMilliseconds;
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
        var dpi = Math.Clamp(c.Dpi <= 0 ? 800 : c.Dpi, 100, 32000);
        var k = FactorCamara * Sensibilidad * (800.0 / dpi) * (_mira ? Math.Clamp(c.SensMira, 0.05, 3) : 1);
        var mx = dx * c.SensX * k * (c.InvertirX ? -1 : 1);
        var my = dy * c.SensY * k * Aspecto * (c.InvertirY ? -1 : 1);
        var nx = _camPos.x + mx;
        var ny = _camPos.y + my;
        // Recorrido amplio aunque la zona dibujada sea chica: así casi nunca hay que levantar el dedo
        var radio = Math.Max(RecorridoMinimo, c.Zona / 2);
        var ex = nx - _centroCam.x;
        var ey = (ny - _centroCam.y) / Aspecto;
        var fuera = Math.Sqrt(ex * ex + ey * ey) > radio || nx is < 0.02 or > 0.98 || ny is < 0.02 or > 0.98;
        if (fuera)
        {
            if (_reloj.ElapsedMilliseconds - _ultimoRecentrado < RecentradoMinimoMs)
            {
                // Recentrado muy seguido: el dedo se queda en el borde (nada de toques en ráfaga)
                var largo = Math.Sqrt(ex * ex + ey * ey);
                if (largo > radio) { ex *= radio / largo; ey *= radio / largo; }
                nx = Math.Clamp(_centroCam.x + ex, 0.02, 0.98);
                ny = Math.Clamp(_centroCam.y + ey * Aspecto, 0.02, 0.98);
                if (Math.Abs(nx - _camPos.x) + Math.Abs(ny - _camPos.y) < 1e-5) return;
                _camPos = (nx, ny);
                _canal.Tocar(_punteroCam, 2, nx, ny);
                return;
            }
            // Se acabó el recorrido: se levanta el dedo, se vuelve a apoyar en el centro
            // y el movimiento de este evento se aplica desde ahí (sin tirón).
            SubirCamara();
            BajarCamara();
            if (!_camAbajo) return;
            _camPos = (Math.Clamp(_centroCam.x + mx, 0.02, 0.98), Math.Clamp(_centroCam.y + my, 0.02, 0.98));
            _ = MoverLuego(_punteroCam, _camPos, 8);
            return;
        }
        _camPos = (nx, ny);
        _canal.Tocar(_punteroCam, 2, nx, ny);
    }

    /// <summary>Clic izquierdo con "apuntar desde el disparo": el dedo de la cámara pasa al botón de disparo.</summary>
    private bool DisparoConApuntado(int i, bool abajo)
    {
        var b = _perfil!.Botones[i];
        if (!string.Equals(b.Tecla, "mouse_left", StringComparison.OrdinalIgnoreCase)) return false;
        if (_perfil.Camara is not { Activo: true, ApuntarDesdeDisparo: true } || Libre) return false;
        if (abajo)
        {
            if (!_botonesAbajo.Add(i)) return true;
            _disparoIdx = i;
        }
        else
        {
            if (!_botonesAbajo.Remove(i)) return true;
            _disparoIdx = -1;
        }
        SubirCamara();
        BajarCamara();
        return true;
    }

    // ------------------------------------------------------------------ Joystick

    private void ActualizarJoystick()
    {
        var j = _perfil?.Joystick;
        if (j is not { Activo: true }) return;
        double dx = 0, dy = 0;
        if (j.UltimaGana)
        {
            // SOCD "última tecla gana": en cada eje manda la tecla pulsada más recientemente
            bool hayX = false, hayY = false;
            for (var i = _teclasJoy.Count - 1; i >= 0 && !(hayX && hayY); i--)
            {
                if (!j.Teclas.TryGetValue(_teclasJoy[i], out var v) || v.Length < 2) continue;
                if (!hayX && Math.Abs(v[0]) > 0.001) { dx = v[0]; hayX = true; }
                if (!hayY && Math.Abs(v[1]) > 0.001) { dy = v[1]; hayY = true; }
            }
        }
        else
        {
            foreach (var t in _teclasJoy)
                if (j.Teclas.TryGetValue(t, out var v) && v.Length >= 2) { dx += v[0]; dy += v[1]; }
        }
        var largo = Math.Sqrt(dx * dx + dy * dy);
        if (largo < 0.01)
        {
            if (_joyAbajo) { _canal.Tocar(PunteroJoystick, 1, _joyPos.x, _joyPos.y); _joyAbajo = false; }
            return;
        }
        dx /= largo; dy /= largo;
        var radio = j.Radio * (_caminando ? Math.Clamp(j.FactorCaminar, 0.1, 1) : 1);
        var destino = (j.Cx + dx * radio, j.Cy + dy * radio * Aspecto);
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
        if (puntero is 10 or 11)
        {
            if (!_camAbajo || puntero != _punteroCam) return;
            p = _camPos;   // la posición más nueva
        }
        _canal.Tocar(puntero, 2, p.x, p.y);
    }

    // ------------------------------------------------------------------ Botones

    private void Boton(int i, bool abajo)
    {
        var b = _perfil!.Botones[i];
        var modo = (b.Modo ?? "tap").ToLowerInvariant();
        var puntero = PunteroBoton + (ulong)i;
        if (DisparoConApuntado(i, abajo)) return;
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
            case Key.PageUp: yield return "PageUp"; yield return "Prior"; break;
            case Key.PageDown: yield return "PageDown"; yield return "Next"; break;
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
        if (p.Camara is { Activo: true } c)
        {
            if (Es(c.TeclaMouseLibre, nombres))
            {
                var soltar = c.MouseLibreAlternar ? (abajo ? !Libre : Libre) : abajo;
                if (soltar && !Libre) { Libre = true; SubirCamara(); Win32.LiberarCursor(IntPtr.Zero); Win32.MostrarCursor(); Cambio?.Invoke(); }
                else if (!soltar && Libre) { Libre = false; CapturarMouse(); Win32.OcultarCursor(); BajarCamara(); Cambio?.Invoke(); }
                return true;
            }
            if (Es(c.TeclaSensMas, nombres) || Es(c.TeclaSensMenos, nombres))
            {
                if (abajo)
                {
                    var paso = Es(c.TeclaSensMas, nombres) ? 0.05 : -0.05;
                    Sensibilidad = Math.Round(Math.Clamp(Sensibilidad + paso, 0.1, 5), 2);
                    SensibilidadCambiada?.Invoke(Sensibilidad);
                    Notificacion?.Invoke($"Sensibilidad {Sensibilidad * 100:0}%");
                }
                return true;
            }
            if (Es(c.TeclaMira, nombres) && Math.Abs(c.SensMira - 1) > 0.001)
            {
                // No se consume: la misma tecla sigue tocando el botón de la mira en el juego
                var antes = _mira;
                if ((c.ModoMira ?? "toggle").Equals("hold", StringComparison.OrdinalIgnoreCase)) _mira = abajo;
                else if (abajo && !_botonesMira) _mira = !_mira;
                _botonesMira = abajo;
                if (antes != _mira) Notificacion?.Invoke(_mira ? $"Mira · sensibilidad {c.SensMira * 100:0}%" : "Sin mira");
            }
        }
        var usado = false;
        if (p.Joystick is { Activo: true } j)
        {
            if (Es(j.TeclaCaminar, nombres))
            {
                if (_caminando != abajo) { _caminando = abajo; ActualizarJoystick(); }
                usado = true;
            }
            foreach (var t in j.Teclas.Keys)
                if (Es(t, nombres))
                {
                    _teclasJoy.Remove(t);
                    if (abajo) _teclasJoy.Add(t);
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
                            // Respaldo: si Raw Input no está llegando se usa el desplazamiento del gancho
                            if (!_rawActivo) MoverCamara(d.pt.X - _ancla.X, d.pt.Y - _ancla.Y);
                            return 1;   // el cursor no se mueve: solo cuenta el desplazamiento
                        }
                    }
                    else if (m == Win32.WM_MOUSEWHEEL)
                    {
                        if (Activo && !Libre)
                        {
                            var nombre = (short)(d.mouseData >> 16) > 0 ? "wheel_up" : "wheel_down";
                            if (Entrada(new[] { nombre }, true)) _ = SoltarRueda(nombre);
                            return 1;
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

    /// <summary>La rueda no tiene "soltar": se suelta sola tras un toque corto.</summary>
    private async Task SoltarRueda(string nombre)
    {
        await Task.Delay(60);
        try { Entrada(new[] { nombre }, false); } catch { }
    }

    public void Dispose() => Quitar();
}
