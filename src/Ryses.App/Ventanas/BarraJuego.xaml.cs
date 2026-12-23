using System.IO;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Imaging;

namespace Ryses.App.Ventanas;

/// <summary>
/// Barra lateral integrada a la ventana con la imagen del iPhone: se pega a su borde derecho sin
/// separación, tiene su misma altura y la sigue al instante al moverla. Se puede expandir (iconos + nombres)
/// o contraer (solo iconos).
/// </summary>
public partial class BarraJuego : Window
{
    public const double AnchoExpandida = 224, AnchoCompacta = 64;

    private readonly SesionJuego _s;
    private IntPtr _hwnd;
    private readonly ContadorFlotante _hud = new();
    private IntPtr _juego;
    private Win32.RECT _ultimo;
    private bool _ultimoDentro, _ultimoArriba;
    private bool _ajustando;
    private bool _expandida;
    private bool _primerPlano, _encima;
    private IntPtr _ganchoMover;
    private WinEventProc? _alMover;   // referencia viva para que el GC no recoja el delegado

    public static readonly DependencyProperty EtiquetasProperty = DependencyProperty.Register(nameof(Etiquetas), typeof(double), typeof(BarraJuego), new PropertyMetadata(1.0));
    public static readonly DependencyProperty DispositivoProperty = DependencyProperty.Register(nameof(Dispositivo), typeof(string), typeof(BarraJuego), new PropertyMetadata("iPhone"));
    public static readonly DependencyProperty LogoProperty = DependencyProperty.Register(nameof(Logo), typeof(ImageSource), typeof(BarraJuego));
    public static readonly DependencyProperty PlanProperty = DependencyProperty.Register(nameof(Plan), typeof(string), typeof(BarraJuego), new PropertyMetadata("PLAN GRATIS"));

    /// <summary>Opacidad de los nombres: 1 expandida, 0 compacta (se anima).</summary>
    public double Etiquetas { get => (double)GetValue(EtiquetasProperty); set => SetValue(EtiquetasProperty, value); }
    public string Dispositivo { get => (string)GetValue(DispositivoProperty); set => SetValue(DispositivoProperty, value); }
    public ImageSource? Logo { get => (ImageSource?)GetValue(LogoProperty); set => SetValue(LogoProperty, value); }
    public string Plan { get => (string)GetValue(PlanProperty); set => SetValue(PlanProperty, value); }

    public BarraJuego(SesionJuego sesion)
    {
        _s = sesion;
        InitializeComponent();
        Logo = CargarLogo();
        _expandida = _s.BarraExpandida;
        Marco.Width = _expandida ? AnchoExpandida : AnchoCompacta;
        CajaCifras.Width = AnchoCifras(_expandida);
        Etiquetas = _expandida ? 1 : 0;
        ZonaVisibilidad.IsHitTestVisible = _expandida;
        SourceInitialized += (_, _) =>
        {
            _hwnd = new WindowInteropHelper(this).Handle;
            Win32.EstiloExtendido(_hwnd, Win32.WS_EX_TOOLWINDOW | Win32.WS_EX_NOACTIVATE, 0);
        };
        IsVisibleChanged += (_, _) =>
        {
            if (!IsVisible) return;
            var t = new TranslateTransform(-10, 0);
            Cuerpo.RenderTransform = t;
            t.BeginAnimation(TranslateTransform.XProperty, new DoubleAnimation(-10, 0, TimeSpan.FromMilliseconds(300)) { EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut } });
            BeginAnimation(OpacityProperty, new DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(240)));
        };
        Closed += (_, _) => { QuitarGancho(); _hud.Cerrar(); };
    }

    public IntPtr Hwnd => _hwnd;
    public void ActualizarPlan(string estado) => Plan = estado;

    /// <summary>Ancho visible en píxeles (para colocar el panel del editor a continuación).</summary>
    public int AnchoVisiblePx
    {
        get
        {
            if (!IsVisible || _ultimoDentro) return 0;
            var dpi = VisualTreeHelper.GetDpi(this);
            return (int)Math.Round((_expandida ? AnchoExpandida : AnchoCompacta) * dpi.DpiScaleX);
        }
    }

    /// <summary>Ancho actual de la barra en píxeles, esté o no en pantalla.</summary>
    public int AnchoActualPx
    {
        get
        {
            var dpi = VisualTreeHelper.GetDpi(this);
            return (int)Math.Round((_expandida ? AnchoExpandida : AnchoCompacta) * dpi.DpiScaleX);
        }
    }

    private static ImageSource? CargarLogo()
    {
        try
        {
            var ruta = Rutas.Img("ryses-app.png");
            if (!File.Exists(ruta)) return null;
            var bmp = new BitmapImage();
            bmp.BeginInit();
            bmp.CacheOption = BitmapCacheOption.OnLoad;
            bmp.DecodePixelWidth = 64;
            bmp.UriSource = new Uri(ruta);
            bmp.EndInit();
            bmp.Freeze();
            return bmp;
        }
        catch { return null; }
    }

    public void Estado(string latencia, string fps, bool mapeo, bool marcas, bool encima, bool conectado, bool editando = false, int opacidad = 60, string? dispositivo = null, int fpsIphone = -1, int saltados = 0, int perdidos = 0)
    {
        TxLatencia.Text = latencia;
        _fpsIphone = fpsIphone; _saltados = saltados; _perdidos = perdidos;
        Medir(latencia, fps, conectado);
        BtnMapeo.IsChecked = mapeo;
        BtnMarcas.IsChecked = marcas;
        BtnEncima.IsChecked = encima;
        BtnEditar.IsChecked = editando;
        _encima = encima;
        if (!string.IsNullOrWhiteSpace(dispositivo)) Dispositivo = dispositivo;
        _ajustando = true;
        Deslizador.Value = opacidad;
        _ajustando = false;
        TxVisibilidad.Text = $"{opacidad} %";
    }

    public void HabilitarMapeador(bool habilitado)
    {
        BtnMapeo.IsEnabled = habilitado;
        BtnEditar.IsEnabled = habilitado;
        if (!habilitado) { BtnMapeo.IsChecked = false; BtnEditar.IsChecked = false; }
    }

    // ------------------------------------------------------------------ Monitor de FPS y latencia en vivo

    private readonly List<int> _historial = new();   // un valor de FPS por muestra (~1 por segundo), último minuto
    private DateTime _ultimaMuestra;
    private int _fpsBajos, _latAltas;
    private int _fpsIphone = -1, _saltados, _perdidos;

    private static int Numero(string? t)
    {
        if (string.IsNullOrEmpty(t)) return -1;
        var dig = new string(t.Where(char.IsDigit).ToArray());
        return int.TryParse(dig, out var n) ? n : -1;
    }

    /// <summary>
    /// Anota FPS y latencia, dibuja la curva y avisa con el led y el texto si la imagen va lenta
    /// (menos de 30 FPS durante 3 s) o el control va con retraso (más de 40 ms durante 3 s).
    /// </summary>
    private void Medir(string latencia, string fps, bool conectado)
    {
        var f = Numero(fps);
        var ms = latencia.StartsWith('<') ? 0 : Numero(latencia);
        if (f >= 0 && DateTime.Now - _ultimaMuestra > TimeSpan.FromMilliseconds(800))
        {
            _ultimaMuestra = DateTime.Now;
            _historial.Add(f);
            if (_historial.Count > 60) _historial.RemoveAt(0);
            _fpsBajos = f < 30 ? _fpsBajos + 1 : 0;
            _latAltas = ms > 40 ? _latAltas + 1 : 0;
            DibujarCurva();
        }

        // Cifras grandes de abajo y contador flotante de pantalla completa: siempre a la vista
        var fpsTexto = f >= 0 ? f.ToString() : "—";
        var msTexto = latencia.StartsWith('<') ? "<1" : ms >= 0 ? ms.ToString() : "—";
        TxFpsGrande.Text = fpsTexto;
        TxMsGrande.Text = msTexto;
        TxFpsMini.Text = f >= 0 ? $"{f} fps" : "— fps";
        TxFpsGrande.Foreground = (Brush)FindResource(f >= 0 && f < 30 ? "Error" : "OroClaro");
        TxFpsMini.Foreground = (Brush)FindResource(f >= 0 && f < 30 ? "Error" : "Sobre.Oscuro");
        TxMsGrande.Foreground = (Brush)FindResource(ms > 40 ? "Error" : "Sobre.Oscuro");
        _hud.Poner(fpsTexto, msTexto, f >= 0 && f < 30, ms > 40);

        var minimo = _historial.Count > 0 ? _historial.Min() : 0;
        var promedio = _historial.Count > 0 ? (int)Math.Round(_historial.Average()) : 0;
        TxFps.Text = f < 0 ? "" : _historial.Count > 3 ? $"{f} fps · prom {promedio} · mín {minimo}" : $"{f} fps";
        if (f >= 0 && _fpsIphone >= 0) TxFps.Text = $"PC {f} · iPhone {_fpsIphone} fps" + (_historial.Count > 3 ? $" · mín {minimo}" : "");
        TxFps.ToolTip = _fpsIphone < 0 ? null :
            $"iPhone: {_fpsIphone} cuadros por segundo enviados (medido antes de decodificar)\n" +
            $"PC: {Math.Max(f, 0)} cuadros por segundo dibujados en la ventana\n" +
            (_saltados > 0 ? $"Saltados por la PC: {_saltados} (llegaron pero no dio tiempo a dibujarlos)\n" : "") +
            (_perdidos > 0 ? $"Paquetes perdidos en el último segundo: {_perdidos}\n" : "") +
            "El iPhone transmite como máximo 60 FPS aunque el juego vaya a 120.";

        string estado; string recurso; Color brillo;
        if (!conectado) { estado = "Control sin conexión"; recurso = "Error"; brillo = Color.FromRgb(0xC0, 0x39, 0x2B); }
        else if (_fpsBajos >= 3) { estado = "Imagen lenta"; recurso = "Oro"; brillo = Tema.Acento; }
        else if (_latAltas >= 3) { estado = "Control con retraso"; recurso = "Oro"; brillo = Tema.Acento; }
        else { estado = "Todo fluido"; recurso = "Ok"; brillo = Color.FromRgb(0x2E, 0x9E, 0x6B); }
        TxEstado.Text = estado;
        Led.Fill = (Brush)FindResource(recurso);
        LedBrillo.Color = brillo;
        Curva.Stroke = (Brush)FindResource(_fpsBajos >= 3 ? "Error" : "Oro");
    }

    private void DibujarCurva()
    {
        var ancho = Lienzo.ActualWidth > 0 ? Lienzo.ActualWidth : AnchoExpandida - 40;
        var alto = Lienzo.ActualHeight > 0 ? Lienzo.ActualHeight : 24;
        var tope = Math.Max(65, _historial.Count > 0 ? _historial.Max() + 5 : 65);
        double Y(int v) => alto - Math.Clamp(v, 0, tope) / (double)tope * alto;
        var paso = ancho / 59.0;
        var inicio = ancho - (_historial.Count - 1) * paso;
        var puntos = new PointCollection(_historial.Count);
        for (var i = 0; i < _historial.Count; i++) puntos.Add(new Point(inicio + i * paso, Y(_historial[i])));
        Curva.Points = puntos;
        var relleno = new PointCollection(puntos) { new Point(ancho, alto), new Point(Math.Max(0, inicio), alto) };
        Relleno.Points = relleno;
        Ref60.X1 = 0; Ref60.X2 = ancho; Ref60.Y1 = Ref60.Y2 = Y(60);
    }

    // ------------------------------------------------------------------ Posición pegada a la imagen

    /// <summary>
    /// Se pega al borde derecho de la ventana del iPhone, de arriba abajo. Si no cabe (pantalla completa o
    /// ventana al borde del monitor) va por dentro del borde derecho.
    /// </summary>
    public void Seguir(IntPtr juego, bool visible, bool primerPlano)
    {
        if (juego != _juego) { _juego = juego; InstalarGancho(juego); _encajarPendiente = true; }
        // Pantalla completa (Alt+F): la imagen ocupa todo el monitor y la barra se aparta, como en un emulador
        var completa = PantallaCompleta(juego);
        // En pantalla completa la barra se aparta, pero FPS y ms siguen visibles en un contador flotante
        if (visible && completa) _hud.Mostrar(Win32.Monitor(juego, trabajo: false)); else _hud.Ocultar();
        if (!visible || completa) { if (IsVisible) Hide(); _ultimo = default; return; }
        if (!IsVisible) Show();
        _primerPlano = primerPlano;
        // Maximizada o recién abierta: la imagen se ajusta para dejar sitio a la barra (nunca la tapa)
        if (_encajarPendiente)
        {
            // Primera vez con esta ventana: vuelve a donde la dejaste la última vez
            _encajarPendiente = false;
            RestaurarPosicion();
            Encajar();
            GuardarPosicion();
        }
        else if (Win32.IsZoomed(juego)) { Encajar(); GuardarPosicion(); }
        Colocar(forzar: false);
    }

    private bool _encajarPendiente;

    // ------------------------------------------------------------------ Recordar posición y tamaño

    /// <summary>
    /// Guarda dónde está la imagen (rectángulo visible, sin el panel del editor) para abrirla ahí la próxima vez.
    /// Se guarda aparte para horizontal y vertical.
    /// </summary>
    public void GuardarPosicion()
    {
        if (_juego == IntPtr.Zero || Reserva > 0 || Win32.IsIconic(_juego) || Win32.IsZoomed(_juego) || PantallaCompleta(_juego)) return;
        if (!MarcoVisible(_juego, out var v) || v.Ancho < 100 || v.Alto < 100) return;
        _s.GuardarVentana($"{v.Left},{v.Top},{v.Ancho},{v.Alto},{(_llenando ? 1 : 0)}");
    }

    private void RestaurarPosicion()
    {
        var texto = _s.VentanaGuardada();
        if (string.IsNullOrWhiteSpace(texto)) return;
        var p = texto.Split(',');
        if (p.Length < 5 || !int.TryParse(p[0], out var x) || !int.TryParse(p[1], out var y) ||
            !int.TryParse(p[2], out var w) || !int.TryParse(p[3], out var h) || w < 100 || h < 100) return;
        // Solo si ese lugar sigue estando en un monitor (por si se desconectó una pantalla)
        var centro = new Win32.POINT { X = x + w / 2, Y = y + h / 2 };
        if (MonitorFromPoint(centro, 0) == IntPtr.Zero) return;
        if (Win32.IsZoomed(_juego)) ShowWindow(_juego, SW_RESTORE);
        if (!Bordes(_juego, out var b)) return;
        Mover(_juego, b, x, y, w, h);
        _llenando = p[4] == "1";
    }

    /// <summary>
    /// Quita las franjas negras: la ventana toma exactamente la forma de la imagen del iPhone
    /// (misma altura, ancho justo), y la barra queda pegada a la imagen.
    /// </summary>
    public void AjustarAImagen(Win32.RECT imagen)
    {
        if (_juego == IntPtr.Zero || imagen.Ancho <= 0 || imagen.Alto <= 0 || PantallaCompleta(_juego)) return;
        if (Win32.IsZoomed(_juego)) ShowWindow(_juego, SW_RESTORE);
        if (Win32.AreaCliente(_juego) is not { } cliente || !Win32.GetWindowRect(_juego, out var w)) return;
        var extraAncho = w.Ancho - cliente.Ancho;
        var extraAlto = w.Alto - cliente.Alto;
        // Se conserva la esquina de arriba a la izquierda donde empieza la imagen
        var x = w.Left + (imagen.Left - cliente.Left);
        var y = w.Top + (imagen.Top - cliente.Top);
        _llenando = false;
        Win32.SetWindowPos(_juego, IntPtr.Zero, x, y, imagen.Ancho + extraAncho, imagen.Alto + extraAlto, Win32.SWP_NOZORDER | Win32.SWP_NOACTIVATE);
        Encajar();
        Colocar(forzar: true);
        GuardarPosicion();
    }
    private bool _llenando;   // la imagen ocupa el área de trabajo menos la barra (venía maximizada)

    private static bool PantallaCompleta(IntPtr h)
    {
        if (Win32.IsZoomed(h) || !Win32.GetWindowRect(h, out var w)) return false;
        var mon = Win32.Monitor(h, trabajo: false);
        return w.Left <= mon.Left && w.Top <= mon.Top && w.Right >= mon.Right && w.Bottom >= mon.Bottom;
    }

    /// <summary>
    /// Deja sitio a la barra dentro del área de trabajo: si la ventana está maximizada pasa a ocupar
    /// todo menos la franja de la barra; si se sale por la derecha se corre (o se estrecha) hacia la izquierda.
    /// Así la barra queda a un costado, integrada, sin tapar nada de la imagen.
    /// </summary>
    private void Encajar()
    {
        if (_juego == IntPtr.Zero || _hwnd == IntPtr.Zero || PantallaCompleta(_juego)) return;
        var barra = AnchoActualPx + Reserva;   // barra + panel del editor si está abierto
        var trabajo = Win32.Monitor(_juego, trabajo: true);
        if (Win32.IsZoomed(_juego))
        {
            ShowWindow(_juego, SW_RESTORE);
            if (!Bordes(_juego, out var b0)) return;
            Mover(_juego, b0, trabajo.Left, trabajo.Top, trabajo.Ancho - barra, trabajo.Alto);
            _llenando = true;
            return;
        }
        if (!MarcoVisible(_juego, out var v) || !Bordes(_juego, out var b)) return;
        if (_llenando && v.Left == trabajo.Left && v.Top == trabajo.Top)
        {
            // Venía de maximizada: sigue ocupando todo el ancho libre al expandir o contraer la barra
            Mover(_juego, b, trabajo.Left, trabajo.Top, trabajo.Ancho - barra, trabajo.Alto);
            return;
        }
        _llenando = false;
        if (v.Right + barra <= trabajo.Right) return;
        var ancho = Math.Min(v.Ancho, trabajo.Ancho - barra);
        var alto = v.Alto;
        if (ancho < v.Ancho) alto = Math.Min(trabajo.Alto, (int)Math.Round(v.Alto * (double)ancho / v.Ancho));
        var x = Math.Max(trabajo.Left, trabajo.Right - barra - ancho);
        var y = Math.Clamp(v.Top, trabajo.Top, Math.Max(trabajo.Top, trabajo.Bottom - alto));
        Mover(_juego, b, x, y, ancho, alto);
    }

    /// <summary>Grosor de los bordes invisibles (rectángulo de Windows menos el visible).</summary>
    private static bool Bordes(IntPtr h, out Win32.RECT b)
    {
        b = default;
        if (!Win32.GetWindowRect(h, out var w) || !MarcoVisible(h, out var v)) return false;
        b = new Win32.RECT { Left = v.Left - w.Left, Top = v.Top - w.Top, Right = w.Right - v.Right, Bottom = w.Bottom - v.Bottom };
        return true;
    }

    private static void Mover(IntPtr h, Win32.RECT b, int x, int y, int ancho, int alto) =>
        Win32.SetWindowPos(h, IntPtr.Zero, x - b.Left, y - b.Top, ancho + b.Left + b.Right, alto + b.Top + b.Bottom,
            Win32.SWP_NOZORDER | Win32.SWP_NOACTIVATE);

    private void Colocar(bool forzar)
    {
        if (_hwnd == IntPtr.Zero || _juego == IntPtr.Zero || !IsVisible) return;
        if (!MarcoVisible(_juego, out var v)) return;
        var arriba = _primerPlano || _encima;
        var cambio = forzar || v.Left != _ultimo.Left || v.Top != _ultimo.Top || v.Right != _ultimo.Right || v.Bottom != _ultimo.Bottom;
        if (cambio)
        {
            _ultimo = v;
            var dpi = VisualTreeHelper.GetDpi(this);
            var anchoPx = (int)Math.Round(AnchoExpandida * dpi.DpiScaleX);
            var visiblePx = (int)Math.Round((_expandida ? AnchoExpandida : AnchoCompacta) * dpi.DpiScaleX);
            var mon = Win32.Monitor(_juego, trabajo: false);
            var dentro = v.Right + Reserva + visiblePx > mon.Right;
            if (dentro != _ultimoDentro || forzar) AplicarLado(dentro);
            _ultimoDentro = dentro;
            var x = dentro ? v.Right - anchoPx : v.Right + Reserva;
            var z = arriba ? Win32.HWND_TOPMOST : JustoEncima();
            var flags = Win32.SWP_NOACTIVATE | (z == _hwnd ? Win32.SWP_NOZORDER : 0);
            Win32.SetWindowPos(_hwnd, z == _hwnd ? IntPtr.Zero : z, x, v.Top, anchoPx, Math.Max(1, v.Alto), flags);
            _ultimoArriba = arriba;
            Movida?.Invoke(v);
            return;
        }
        // Mismo sitio: solo se corrige el orden si cambió el foco
        if (arriba != _ultimoArriba || !arriba)
        {
            var z = arriba ? Win32.HWND_TOPMOST : JustoEncima();
            if (z != _hwnd) Win32.SetWindowPos(_hwnd, z, 0, 0, 0, 0, Win32.SWP_NOMOVE | Win32.SWP_NOSIZE | Win32.SWP_NOACTIVATE);
            _ultimoArriba = arriba;
        }
    }

    /// <summary>
    /// Espacio (en píxeles) que se reserva entre la imagen y la barra para el panel de controles.
    /// Al abrirlo la imagen se encoge o se corre para dejarle sitio, igual que con la barra; al cerrarlo vuelve.
    /// </summary>
    public int Reserva { get; private set; }

    /// <summary>Se dispara cada vez que la imagen se mueve o cambia de tamaño (rectángulo visible).</summary>
    public event Action<Win32.RECT>? Movida;

    public void Reservar(int px)
    {
        if (px == Reserva) return;
        Reserva = Math.Max(0, px);
        Encajar();
        Colocar(forzar: true);
    }

    /// <summary>Rectángulo visible de la imagen del iPhone (sin bordes invisibles).</summary>
    public bool ZonaVideo(out Win32.RECT v)
    {
        v = default;
        return _juego != IntPtr.Zero && IsVisible && !_ultimoDentro && MarcoVisible(_juego, out v);
    }

    /// <summary>Sin foco la barra no flota sobre otras apps: queda justo encima de la imagen, como parte de ella.</summary>
    private IntPtr JustoEncima()
    {
        var previa = GetWindow(_juego, GW_HWNDPREV);
        if (previa == _hwnd) return _hwnd;             // ya está en su sitio
        if (previa == IntPtr.Zero) return IntPtr.Zero; // la imagen está arriba de todo: HWND_TOP
        return previa;
    }

    /// <summary>Por fuera: unida a la izquierda (recta) y redondeada a la derecha. Por dentro: al revés.</summary>
    private void AplicarLado(bool dentro)
    {
        Marco.HorizontalAlignment = dentro ? HorizontalAlignment.Right : HorizontalAlignment.Left;
        Marco.CornerRadius = dentro ? new CornerRadius(10, 0, 0, 10) : new CornerRadius(0, 10, 10, 0);
        Marco.BorderThickness = dentro ? new Thickness(1, 1, 0, 1) : new Thickness(0, 1, 1, 1);
    }

    /// <summary>Rectángulo visible de la ventana (sin los bordes invisibles de Windows 11).</summary>
    private static bool MarcoVisible(IntPtr h, out Win32.RECT r)
    {
        try
        {
            if (DwmGetWindowAttribute(h, DWMWA_EXTENDED_FRAME_BOUNDS, out r, Marshal.SizeOf<Win32.RECT>()) == 0 && r.Ancho > 0) return true;
        }
        catch { }
        return Win32.GetWindowRect(h, out r);
    }

    // ------------------------------------------------------------------ Seguimiento instantáneo

    /// <summary>Escucha los movimientos de la ventana del iPhone para moverse con ella en el mismo instante.</summary>
    private void InstalarGancho(IntPtr juego)
    {
        QuitarGancho();
        if (juego == IntPtr.Zero) return;
        Win32.GetWindowThreadProcessId(juego, out var pid);
        _alMover = (_, _, hwnd, idObjeto, _, _, _) =>
        {
            if (hwnd == _juego && idObjeto == 0) Colocar(forzar: false);
        };
        _ganchoMover = SetWinEventHook(EVENT_OBJECT_LOCATIONCHANGE, EVENT_OBJECT_LOCATIONCHANGE, IntPtr.Zero, _alMover, pid, 0, WINEVENT_OUTOFCONTEXT | WINEVENT_SKIPOWNPROCESS);
        // Al soltar la ventana tras moverla o cambiarle el tamaño: si quedó pegada al borde derecho, se le hace sitio a la barra
        _alSoltar = (_, _, hwnd, idObjeto, _, _, _) =>
        {
            if (hwnd == _juego && idObjeto == 0) { _llenando = false; Encajar(); Colocar(forzar: true); GuardarPosicion(); }
        };
        _ganchoSoltar = SetWinEventHook(EVENT_SYSTEM_MOVESIZEEND, EVENT_SYSTEM_MOVESIZEEND, IntPtr.Zero, _alSoltar, pid, 0, WINEVENT_OUTOFCONTEXT | WINEVENT_SKIPOWNPROCESS);
    }

    private IntPtr _ganchoSoltar;
    private WinEventProc? _alSoltar;

    private void QuitarGancho()
    {
        if (_ganchoMover != IntPtr.Zero) UnhookWinEvent(_ganchoMover);
        if (_ganchoSoltar != IntPtr.Zero) UnhookWinEvent(_ganchoSoltar);
        _ganchoMover = _ganchoSoltar = IntPtr.Zero;
    }

    // ------------------------------------------------------------------ Expandir / contraer

    private void Expandir_Click(object sender, RoutedEventArgs e) => Expandir(!_expandida);

    /// <summary>La caja de FPS/ms ocupa lo visible de la barra; si fuera más ancha, sus cifras quedarían recortadas.</summary>
    private static double AnchoCifras(bool expandida) => (expandida ? AnchoExpandida : AnchoCompacta) - 16;

    public void Expandir(bool expandida)
    {
        _expandida = expandida;
        _s.BarraExpandida = expandida;
        ZonaVisibilidad.IsHitTestVisible = expandida;   // compacta: el deslizador invisible no debe tapar los iconos
        var curva = new CubicEase { EasingMode = EasingMode.EaseInOut };
        var duracion = TimeSpan.FromMilliseconds(240);
        Marco.BeginAnimation(WidthProperty, new DoubleAnimation(expandida ? AnchoExpandida : AnchoCompacta, duracion) { EasingFunction = curva });
        CajaCifras.BeginAnimation(WidthProperty, new DoubleAnimation(AnchoCifras(expandida), duracion) { EasingFunction = curva });
        BeginAnimation(EtiquetasProperty, new DoubleAnimation(expandida ? 1 : 0, TimeSpan.FromMilliseconds(expandida ? 260 : 120))
        {
            BeginTime = expandida ? TimeSpan.FromMilliseconds(80) : TimeSpan.Zero
        });
        Encajar();          // al ensancharse, la imagen se corre para que la barra no la tape
        Colocar(forzar: true);
        GuardarPosicion();
    }

    // ------------------------------------------------------------------ Acciones

    private void Mapeo_Click(object sender, RoutedEventArgs e) => _s.AlternarMapeo();
    private void Editar_Click(object sender, RoutedEventArgs e) => _s.AlternarEditor();
    private void Marcas_Click(object sender, RoutedEventArgs e) => _s.AlternarMarcas();
    private void Marcas_Rueda(object sender, System.Windows.Input.MouseWheelEventArgs e) { _s.CambiarVisibilidad(e.Delta > 0 ? 1 : -1); e.Handled = true; }
    private void Deslizador_Valor(object sender, RoutedPropertyChangedEventArgs<double> e)
    {
        if (_ajustando) return;
        TxVisibilidad.Text = $"{(int)e.NewValue} %";
        _s.CambiarVisibilidadAbs((int)e.NewValue);
    }
    private void Inicio_Click(object sender, RoutedEventArgs e) => _s.Boton("inicio");
    private void VolMas_Click(object sender, RoutedEventArgs e) => _s.Boton("vol_mas");
    private void VolMenos_Click(object sender, RoutedEventArgs e) => _s.Boton("vol_menos");
    private void Captura_Click(object sender, RoutedEventArgs e) => _s.Captura();
    private void Encima_Click(object sender, RoutedEventArgs e) => _s.AlternarEncima();
    private void Completa_Click(object sender, RoutedEventArgs e) => _s.PantallaCompleta();
    private void Reabrir_Click(object sender, RoutedEventArgs e) => _s.Reabrir();
    private void Ajustar_Click(object sender, RoutedEventArgs e) => _s.AjustarAImagen();
    private void Cerrar_Click(object sender, RoutedEventArgs e) => _s.Cerrar();

    // ------------------------------------------------------------------ Nativo (solo de esta ventana)

    private const int DWMWA_EXTENDED_FRAME_BOUNDS = 9;
    private const uint GW_HWNDPREV = 3;
    private const uint EVENT_OBJECT_LOCATIONCHANGE = 0x800B, EVENT_SYSTEM_MOVESIZEEND = 0x000B;
    private const int SW_RESTORE = 9;
    private const uint WINEVENT_OUTOFCONTEXT = 0x0, WINEVENT_SKIPOWNPROCESS = 0x2;

    private delegate void WinEventProc(IntPtr hook, uint evento, IntPtr hwnd, int idObjeto, int idHijo, uint hilo, uint tiempo);

    [DllImport("dwmapi.dll")] private static extern int DwmGetWindowAttribute(IntPtr hwnd, int attr, out Win32.RECT valor, int size);
    [DllImport("user32.dll")] private static extern IntPtr GetWindow(IntPtr hWnd, uint cmd);
    [DllImport("user32.dll")] private static extern bool ShowWindow(IntPtr hWnd, int cmd);
    [DllImport("user32.dll")] private static extern IntPtr MonitorFromPoint(Win32.POINT p, uint flags);
    [DllImport("user32.dll")] private static extern IntPtr SetWinEventHook(uint min, uint max, IntPtr hmod, WinEventProc fn, uint pid, uint tid, uint flags);
    [DllImport("user32.dll")] private static extern bool UnhookWinEvent(IntPtr hook);
}
