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
    /// <summary>
    /// null = aún no se sabe; true = la cámara lee Raw Input (conteos reales del sensor, lineal);
    /// false = Raw Input no llega en esta PC y se usa el desplazamiento del gancho (respaldo).
    /// </summary>
    private bool? _modoRaw;
    private int _movsSinRaw;        // movimientos vistos por el gancho sin que llegue Raw Input
    private readonly HashSet<int> _botonesAbajo = new();
    private readonly Dictionary<int, CancellationTokenSource> _repeticiones = new();
    private bool _joyAbajo;
    private (double x, double y) _joyPos;
    private bool _camAbajo;
    private ulong _punteroCam = 10;
    private (double x, double y) _camPos;      // a dónde quiere ir el dedo de la cámara (lo mueve el mouse)
    private (double x, double y) _camEnviado;  // dónde está de verdad el dedo (lo mueve el ritmo fijo)
    private readonly object _camCerrojo = new();
    private Thread? _ritmo;
    private volatile bool _ritmoVivo;
    /// <summary>Cada cuánto se manda la posición de la cámara: 4 ms = 250 por segundo, parejo y más rápido que los 120 Hz del iPhone.</summary>
    private const int RitmoMs = 4;
    private Win32.POINT _ancla;

    public IntPtr Ventana { get; set; }
    /// <summary>Área de la imagen en pantalla (píxeles físicos), la calcula la capa de marcas.</summary>
    public Win32.RECT Imagen { get; set; }
    public double Sensibilidad { get; set; } = 1.0;
    /// <summary>Ryses Plus: suavizado de cámara a tu medida. Gratis usa el suavizado básico fijo.</summary>
    public bool SuavizadoAvanzado { get; set; } = true;
    public const int SuavizadoBasico = 30;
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
        if (_ritmo == null)
        {
            _ritmoVivo = true;
            _ritmo = new Thread(BucleRitmo) { IsBackground = true, Name = "ryses-camara", Priority = ThreadPriority.Highest };
            _ritmo.Start();
        }
    }

    /// <summary>
    /// Ritmo fijo de la cámara: el mouse llega a saltos (125–1000 Hz, con huecos) y el juego lee el toque a 60/120 Hz.
    /// Si cada movimiento se manda tal cual, hay cuadros que reciben dos y otros ninguno: eso se siente a tirones.
    /// Aquí la posición se manda a un ritmo parejo (cada 4 ms) y con un suavizado ligero de subpíxeles.
    /// </summary>
    private void BucleRitmo()
    {
        var temporizador = Win32.CrearTemporizadorPreciso();
        try
        {
            while (_ritmoVivo)
            {
                if (!Activo || Libre) { Thread.Sleep(30); continue; }
                Win32.Esperar(temporizador, RitmoMs);
                lock (_camCerrojo)
                {
                    if (!_camAbajo) continue;
                    // Recién apoyado: se espera un poco antes de deslizar, para que el juego vea el dedo quieto primero
                    if (_reloj.ElapsedMilliseconds - _ultimoRecentrado < 6) continue;
                    var c = _perfil?.Camara;
                    var suave = SuavizadoAvanzado ? Math.Clamp(c?.Suavizado ?? 0, 0, 100) : SuavizadoBasico;
                    var alfa = 1 - 0.9 * suave / 100.0;
                    var ex = _camPos.x - _camEnviado.x;
                    var ey = _camPos.y - _camEnviado.y;
                    if (Math.Abs(ex) < 1e-6 && Math.Abs(ey) < 1e-6) continue;
                    _camEnviado = Math.Abs(ex) + Math.Abs(ey) < 2e-5
                        ? _camPos
                        : (_camEnviado.x + ex * alfa, _camEnviado.y + ey * alfa);
                    _canal.Tocar(_punteroCam, 2, _camEnviado.x, _camEnviado.y);
                }
            }
        }
        catch { }
        finally { Win32.CerrarTemporizador(temporizador); }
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
        _movsSinRaw = 0;
    }

    private IntPtr MensajeRaw(IntPtr hwnd, int msg, IntPtr w, IntPtr l, ref bool handled)
    {
        if (msg != Win32.WM_INPUT) return IntPtr.Zero;
        try
        {
            if (Win32.LeerMovimientoRaw(l, out var dx, out var dy) && (dx != 0 || dy != 0) && Activo && !Libre && EnFoco)
            {
                if (_modoRaw != true) { _modoRaw = true; _movsSinRaw = 0; }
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
        _ritmoVivo = false;
        _ritmo = null;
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
        if (_modoRaw == false) _modoRaw = null;   // se vuelve a probar Raw Input en cada activación
        _movsSinRaw = 0;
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
        var todos = new List<ulong> { PunteroJoystick, 10, 11, 12 };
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

    /// <summary>
    /// Con Raw Input el cursor se encierra en 1 píxel en el centro de la imagen: no se mueve ni se ve,
    /// y el gancho deja pasar el movimiento (si el gancho lo bloquea, Windows tampoco genera Raw Input).
    /// En modo respaldo el cursor se encierra en la imagen y el gancho bloquea y mide el desplazamiento.
    /// </summary>
    private void CapturarMouse()
    {
        var r = Imagen.Ancho > 0 ? Imagen : (Win32.AreaCliente(Ventana) ?? default);
        if (r.Ancho <= 0) return;
        _ancla = new Win32.POINT { X = r.Left + r.Ancho / 2, Y = r.Top + r.Alto / 2 };
        Win32.SetCursorPos(_ancla.X, _ancla.Y);
        if (_modoRaw != false && _raw != null)
        {
            var punto = new Win32.RECT { Left = _ancla.X, Top = _ancla.Y, Right = _ancla.X + 1, Bottom = _ancla.Y + 1 };
            Win32.ClipCursor(ref punto);
        }
        else Win32.ClipCursor(ref r);
    }

    private void SoltarTodo()
    {
        foreach (var c in _repeticiones.Values) c.Cancel();
        _repeticiones.Clear();
        foreach (var i in _botonesAbajo) _canal.Tocar(PunteroBoton + (ulong)i, 1, 0, 0);
        _botonesAbajo.Clear();
        _disparoIdx = -1;
        SoltarDisparoFijo();
        _teclasJoy.Clear();
        if (_joyAbajo) { _canal.Tocar(PunteroJoystick, 1, _joyPos.x, _joyPos.y); _joyAbajo = false; }
        SubirCamara();
    }

    // ------------------------------------------------------------------ Cámara (mouse)

    /// <summary>Margen del borde de la imagen donde el dedo de la cámara deja de deslizarse.</summary>
    private const double BordeCam = 0.03;
    /// <summary>Tiempo mínimo entre dos recentrados: evita ráfagas de toques sobre los botones de alrededor.</summary>
    private const long RecentradoMinimoMs = 90;
    private readonly System.Diagnostics.Stopwatch _reloj = System.Diagnostics.Stopwatch.StartNew();
    private long _ultimoRecentrado = -1000;
    private int _disparoIdx = -1;              // botón de disparo apretado con "apuntar desde el disparo"
    private ulong? _dedoDisparoFijo;           // dedo del disparo que se quedó apretado al llegar al borde
    private (double x, double y) _posDisparoFijo;
    private (double x, double y) _centroCam;

    private void BajarCamara()
    {
        var c = _perfil?.Camara;
        if (c is not { Activo: true } || Libre) return;
        // Dedos de cámara: 10, 11 y 12 (se alterna y se salta el que sigue apretando el disparo)
        var siguiente = _punteroCam;
        do siguiente = siguiente >= 12 ? 10UL : siguiente + 1; while (siguiente == _dedoDisparoFijo);
        _punteroCam = siguiente;
        _centroCam = _disparoIdx >= 0 && _dedoDisparoFijo == null && _disparoIdx < _perfil!.Botones.Count
            ? (_perfil.Botones[_disparoIdx].X, _perfil.Botones[_disparoIdx].Y)
            : (c.Cx, c.Cy);
        lock (_camCerrojo)
        {
            _camPos = _camEnviado = _centroCam;
            _canal.Tocar(_punteroCam, 0, _camPos.x, _camPos.y);
            _camAbajo = true;
        }
        _ultimoRecentrado = _reloj.ElapsedMilliseconds;
    }

    private void SubirCamara()
    {
        lock (_camCerrojo)
        {
            if (!_camAbajo) return;
            _canal.Tocar(_punteroCam, 1, _camEnviado.x, _camEnviado.y);
            _camAbajo = false;
        }
    }

    private void MoverCamara(int dx, int dy)
    {
        lock (_camCerrojo) MoverCamaraBloqueado(dx, dy);
    }

    /// <summary>Solo cambia a dónde va el dedo; el envío lo hace el ritmo fijo (BucleRitmo).</summary>
    private void MoverCamaraBloqueado(int dx, int dy)
    {
        var c = _perfil?.Camara;
        if (c is not { Activo: true } || !_camAbajo) return;
        var dpi = Math.Clamp(c.Dpi <= 0 ? 800 : c.Dpi, 100, 32000);
        var k = FactorCamara * Sensibilidad * (800.0 / dpi) * (_mira ? Math.Clamp(c.SensMira, 0.05, 3) : 1);
        var mx = dx * c.SensX * k * (c.InvertirX ? -1 : 1);
        var my = dy * c.SensY * k * Aspecto * (c.InvertirY ? -1 : 1);
        var nx = _camPos.x + mx;
        var ny = _camPos.y + my;
        // El dedo de la cámara se queda apoyado y solo se desliza: puede recorrer toda la pantalla
        // (un dedo que ya arrastra no pulsa los botones por los que pasa). Solo cuando llega al borde
        // de la imagen hay que levantarlo y volver a apoyarlo en el centro: no queda otra, la pantalla se acaba.
        var fuera = nx is < BordeCam or > 1 - BordeCam || ny is < BordeCam or > 1 - BordeCam;
        if (fuera)
        {
            if (_reloj.ElapsedMilliseconds - _ultimoRecentrado < RecentradoMinimoMs)
            {
                // Recentrado muy seguido: el dedo se queda pegado al borde (nada de toques en ráfaga)
                nx = Math.Clamp(nx, BordeCam, 1 - BordeCam);
                ny = Math.Clamp(ny, BordeCam, 1 - BordeCam);
                _camPos = (nx, ny);
                return;
            }
            if (_disparoIdx >= 0 && _dedoDisparoFijo == null)
            {
                // Disparando y el dedo llegó al borde: NO se levanta (se cortaría el disparo).
                // Se queda apretado donde está y la puntería sigue con otro dedo apoyado en el centro de la cámara.
                _dedoDisparoFijo = _punteroCam;
                _posDisparoFijo = _camEnviado;
                _camAbajo = false;
                BajarCamara();
            }
            else
            {
                // Se levanta el dedo, se vuelve a apoyar en el centro y el movimiento de este evento
                // se aplica desde ahí al instante (sin tirón).
                SubirCamara();
                BajarCamara();
            }
            if (!_camAbajo) return;
            _camPos = (Math.Clamp(_centroCam.x + mx, BordeCam, 1 - BordeCam), Math.Clamp(_centroCam.y + my, BordeCam, 1 - BordeCam));
            return;   // el ritmo fijo lo mueve en el siguiente paso (≥ 4 ms después de apoyarlo)
        }
        _camPos = (nx, ny);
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
            SoltarDisparoFijo();
        }
        SubirCamara();
        BajarCamara();
        return true;
    }

    private void SoltarDisparoFijo()
    {
        lock (_camCerrojo)
        {
            if (_dedoDisparoFijo is not { } d) return;
            _canal.Tocar(d, 1, _posDisparoFijo.x, _posDisparoFijo.y);
            _dedoDisparoFijo = null;
        }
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
                if (soltar && !Libre && _disparoIdx >= 0) { _botonesAbajo.Remove(_disparoIdx); _disparoIdx = -1; SoltarDisparoFijo(); }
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
                            if (_modoRaw == false || _raw == null)
                            {
                                // Respaldo: se mide el desplazamiento del gancho y el cursor no se mueve
                                MoverCamara(d.pt.X - _ancla.X, d.pt.Y - _ancla.Y);
                                return 1;
                            }
                            // Raw Input: el movimiento se deja pasar (el cursor está encerrado en 1 píxel y oculto).
                            // Si tras bastantes movimientos no llegó nada por Raw Input, se pasa al respaldo.
                            if (_modoRaw == null && ++_movsSinRaw > 40)
                            {
                                _modoRaw = false;
                                CapturarMouse();
                                Aviso?.Invoke("Cámara: Raw Input no disponible en esta PC, se usa el modo compatible");
                            }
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
