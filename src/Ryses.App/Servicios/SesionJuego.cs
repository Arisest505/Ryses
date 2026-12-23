using System.IO;
using System.Windows;
using System.Windows.Threading;
using Ryses.App.Ventanas;

namespace Ryses.App;

/// <summary>
/// Todo lo que vive mientras se ve el iPhone: la ventana con la imagen (motor de video),
/// la barra de controles pegada a ella, la capa con las marcas y el mapeador de teclas.
/// </summary>
public sealed partial class SesionJuego
{
    private readonly Controlador _c;
    private readonly Dispatcher _ui;
    private readonly DispatcherTimer _seguir;
    private BarraJuego? _barra;
    private CapaMapeo? _capa;
    private PerfilMapeo? _base;      // perfil completo (horizontal + vertical)
    private bool _vertical;          // orientación actual de la imagen
    private bool _encima;
    private IntPtr _idHwnd;
    private DateTime _inicioGratis;     // Ryses gratis: sesiones de 60 minutos
    private bool _avisoGratis;
    public static readonly TimeSpan SesionGratis = TimeSpan.FromMinutes(60);
    private int _idIntentos;

    public Transmision Video { get; } = new();
    public CanalMapeador Canal { get; } = new();
    public MotorMapeo Mapeo { get; }
    public int Ancho { get; set; } = 1290;
    public int Alto { get; set; } = 2796;
    public int Grados { get; set; }

    public IntPtr Hwnd => _c.EsIphone ? Video.Hwnd : _c.Android.Hwnd;
    public bool Abierta => _c.EsIphone ? Video.Abierta : _c.Android.SesionActiva;
    public string EstadoPlan => _c.Plus.Activa ? "PLAN PLUS" : "PLAN GRATIS";
    public event Action? Cambio;

    public SesionJuego(Controlador c)
    {
        _c = c;
        _ui = Application.Current.Dispatcher;
        Mapeo = new MotorMapeo(Canal);
        Mapeo.Cambio += () => _ui.BeginInvoke(RefrescarEstado);
        Mapeo.Aviso += t => _ui.BeginInvoke(() => _c.Anotar(t, "aviso"));
        Mapeo.Notificacion += t => _ui.BeginInvoke(() => _capa?.Avisar(t));
        Mapeo.SensibilidadCambiada += v => _ui.BeginInvoke(() => _c.Config.SensibilidadMapeo = v);
        Canal.Aviso += t => _ui.BeginInvoke(() => _c.Anotar(t, "aviso"));
        Video.Salida += t => _ui.BeginInvoke(() => AlSalida(t));
        Video.Fps += (f, saltados) => _ui.BeginInvoke(() => _c.AlFps(f, saltados));
        Video.VentanaLista += h => _ui.BeginInvoke(() => AlVentana(h));
        Video.Cerrada += () => _ui.BeginInvoke(AlCerrarse);
        _c.Android.VentanaLista += h => _ui.BeginInvoke(() => AlVentana(h));
        _c.Android.SesionTerminada += () => _ui.BeginInvoke(AlCerrarse);
        _seguir = new DispatcherTimer(DispatcherPriority.Render, _ui) { Interval = TimeSpan.FromMilliseconds(30) };
        _seguir.Tick += (_, _) => Seguir();
        // Si se activa o vence Plus con la imagen abierta, la marca y el suavizado cambian al momento
        _c.Plus.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName != nameof(Suscripcion.Activa)) return;
            _ui.BeginInvoke(() =>
            {
                _barra?.ActualizarPlan(EstadoPlan);
                Mapeo.SuavizadoAvanzado = _c.Plus.Activa;
                AplicarMarcas();
                // Si Plus termina con la imagen abierta, desde ahora cuenta la sesión gratis de 60 minutos
                if (!_c.Plus.Activa && Abierta && _inicioGratis == default) { _inicioGratis = DateTime.Now; _avisoGratis = false; }
            });
        };
        _c.Config.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName is nameof(Config.VerMarcas) or nameof(Config.OpacidadMarcas)) _ui.BeginInvoke(AplicarMarcas);
            if (e.PropertyName is nameof(Config.SensibilidadMapeo)) _ui.BeginInvoke(() => Mapeo.Sensibilidad = _c.Config.SensibilidadMapeo);
        };
    }

    private void AplicarMarcas()
    {
        if (_capa == null) return;
        _capa.MostrarMarcas = _c.Config.VerMarcas && (_c.EsIphone || Canal.Conectado);
        _capa.ConMarca = !_c.Plus.Activa;
        _capa.Visibilidad = _c.Config.OpacidadMarcas / 100.0;
        RefrescarEstado();
    }

    /// <summary>Vuelve a leer el perfil elegido y aplica la disposición de la orientación actual.</summary>
    public void RecargarPerfil()
    {
        _base = CargarPerfilMapeo();
        AplicarOrientacion();
    }

    private void AplicarOrientacion()
    {
        if (_capa != null) _capa.Vertical = _vertical;
        Mapeo.Cargar(_base?.Disposicion(_vertical));
        RefrescarEstado();
    }

    public bool Abrir(int puerto)
    {
        if (_c.EsIphone && puerto <= 0) return false;
        if (_inicioGratis == default) { _inicioGratis = DateTime.Now; _avisoGratis = false; }
        var ok = _c.EsIphone ? Video.Abrir(puerto, _c.Perfil) : _c.Android.IniciarScrcpy(_c.Perfil, _c.Config);
        if (ok) _c.Anotar(_c.EsIphone ? "Abriendo la imagen del iPhone." : "Abriendo la imagen de Android.", "info");
        Cambio?.Invoke();
        return ok;
    }

    public void Reabrir()
    {
        var puerto = _c.EsIphone ? Video.Puerto : 0;
        var inicio = _inicioGratis;   // reabrir por un ajuste no reinicia la sesión gratis
        Cerrar();
        _inicioGratis = inicio;
        Abrir(puerto);
    }

    public void Cerrar()
    {
        _inicioGratis = default;
        CerrarEditor();
        _barra?.GuardarPosicion();
        _seguir.Stop();
        Mapeo.Quitar();
        Canal.Cerrar();
        if (!_c.EsIphone) _ = _c.Android.CerrarMapeadorAsync();
        if (_c.EsIphone) Video.Cerrar(); else _c.Android.DetenerScrcpy();
        _barra?.Hide();
        _capa?.Hide();
        _panel?.Hide();
        Cambio?.Invoke();
    }

    private async void AlVentana(IntPtr h)
    {
        if (h != Hwnd || !Abierta) return;
        _capa ??= new CapaMapeo();
        if (_barra == null)
        {
            _barra = new BarraJuego(this);
            _barra.ActualizarPlan(EstadoPlan);
            _barra.HabilitarMapeador(_c.EsIphone);
            // El panel de controles se mueve junto con la imagen en el mismo instante que la barra
            _barra.Movida += v => { if (_editor != null && _panel != null && _panel.IsVisible) _panel.Acoplar(v, _barra.Reserva); };
        }
        _panel ??= new PanelMapeo(this, _c);
        _barra.HabilitarMapeador(false);
        if (!_c.EsIphone) {
            var dim = await _c.Android.ResolucionAsync(_c.Config.Serial);
            if (Hwnd != h || !Abierta) return;
            var m = System.Text.RegularExpressions.Regex.Matches(dim, @"(\d+)x(\d+)").Cast<System.Text.RegularExpressions.Match>().LastOrDefault();
            if (m != null) { Ancho = int.Parse(m.Groups[1].Value); Alto = int.Parse(m.Groups[2].Value); }
        }
        AplicarMarcas();
        _idHwnd = h;
        _idIntentos = 25;
        AplicarIdentidad(h);
        Mapeo.Ventana = h;
        Mapeo.Sensibilidad = _c.Config.SensibilidadMapeo;
        Mapeo.SuavizadoAvanzado = _c.Plus.Activa;
        var zona = ZonaImagen(h);
        _vertical = zona.Alto > zona.Ancho;
        _base = CargarPerfilMapeo();
        AplicarOrientacion();
        Mapeo.Instalar();
        if (_c.Perfil.SiempreEncima) _encima = true;
        _seguir.Start();
        _c.Anotar(_c.EsIphone ? "Imagen del iPhone en pantalla" : "Imagen de Android en pantalla; teclado y mouse controlan el teléfono directamente.", "ok");
        _c.MarcarImagen();
        RefrescarEstado();
        var listo = _c.EsIphone ? await Canal.ConectarAsync(Video.Puerto) : !_c.Config.Otg && !_c.Perfil.PantallaVirtual && await _c.Android.AbrirMapeadorAsync(_c.Config.Serial, Canal);
        if (Hwnd != h || !Abierta) { Canal.Cerrar(); return; }
        _barra.HabilitarMapeador(listo);
        AplicarMarcas();
        if (!listo && !_c.EsIphone) _c.Anotar("Control directo disponible; no se pudo abrir el canal del mapeador Android.", "aviso");
        RefrescarEstado();
    }

    /// <summary>Reaplica el icono de video y el título: SDL puede sobrescribir el icono al crearse.</summary>
    private void AplicarIdentidad(IntPtr h)
    {
        var ico = File.Exists(Rutas.Img("ryses-video.ico")) ? Rutas.Img("ryses-video.ico") : Rutas.Img("ryses-app.ico");
        Win32.Identidad(h, ico, "Ryses  ·  " + _c.Dispositivo);
        if (_idIntentos > 0) _idIntentos--;
    }

    /// <summary>Ryses gratis: avisa a los 55 minutos y cierra la imagen a los 60. Plus juega sin límite.</summary>
    private bool LimiteGratis()
    {
        if (_c.Plus.Activa || _inicioGratis == default) return false;
        var resta = SesionGratis - (DateTime.Now - _inicioGratis);
        if (!_avisoGratis && resta <= TimeSpan.FromMinutes(5))
        {
            _avisoGratis = true;
            _capa?.Avisar("Quedan 5 min de tu sesión gratis");
            _c.Anotar("Quedan 5 minutos de tu sesión gratis de 60 minutos. Con Ryses Plus juegas sin límite.", "aviso");
        }
        if (resta > TimeSpan.Zero) return false;
        Cerrar();
        _c.Anotar("Terminó tu sesión gratis de 60 minutos. Vuelve a abrir la imagen o pásate a Ryses Plus para jugar sin límite.", "aviso");
        return true;
    }

    private void AlCerrarse()
    {
        _inicioGratis = default;
        CerrarEditor();
        _seguir.Stop();
        Mapeo.Quitar();
        Canal.Cerrar();
        if (!_c.EsIphone) _ = _c.Android.CerrarMapeadorAsync();
        _barra?.Hide();
        _capa?.Hide();
        _panel?.Hide();
        Cambio?.Invoke();
    }

    private void AlSalida(string linea)
    {
        // El motor de video escribe mucho; solo se muestran errores y avisos útiles
        if (linea.Contains("ERROR", StringComparison.OrdinalIgnoreCase) || linea.Contains("WARN", StringComparison.OrdinalIgnoreCase)
            || linea.StartsWith("Could not", StringComparison.OrdinalIgnoreCase))
            _c.Anotar(linea.Replace("INFO: ", ""), "aviso");
        else if (linea.Contains("Texture") || linea.Contains("Renderer"))
            _c.Anotar(linea.Replace("INFO: ", ""), "motor");
    }

    public PerfilMapeo? CargarPerfilMapeo()
    {
        var ruta = Rutas.ArchivoMapeo(_c.Config.MapeadorPerfil, _c.EsIphone)
                   ?? (_c.EsIphone ? Rutas.MapeoActivoRyses : Path.Combine(Rutas.CarpetaMapeadorAndroid, "Predeterminado.json"));
        var p = PerfilMapeo.Cargar(ruta);
        if (p == null && PerfilMapeo.UltimoError != null)
            _c.Anotar("No se pudo leer el perfil " + PerfilMapeo.UltimoError + " · no se modificó el archivo; hay copias en mapeos\\respaldos", "aviso");
        return p;
    }

    // ------------------------------------------------------------------ Seguimiento de la ventana

    private Win32.RECT ZonaImagen(IntPtr h)
    {
        var c = Win32.AreaCliente(h) ?? default;
        if (c.Ancho <= 0 || c.Alto <= 0) return c;
        // El puente informa la rotación como 0, 90, -90, 180 o 270: horizontal si es ±90/270.
        // Si la ventana no ocupa todo el monitor, el motor de video la ajusta a la imagen: manda su forma.
        var horizontal = Math.Abs(Grados) % 180 == 90;
        var mon = Win32.Monitor(h, trabajo: false);
        var llena = Win32.IsZoomed(h) || Math.Abs(c.Ancho - mon.Ancho) <= 2 && Math.Abs(c.Alto - mon.Alto) <= 2;
        if (!llena && Math.Abs((double)c.Ancho / c.Alto - 1) > 0.25) horizontal = c.Ancho > c.Alto;
        double w = horizontal ? Math.Max(Ancho, Alto) : Math.Min(Ancho, Alto);
        double hh = horizontal ? Math.Min(Ancho, Alto) : Math.Max(Ancho, Alto);
        var aspecto = w / hh;
        var cliente = (double)c.Ancho / c.Alto;
        if (Math.Abs(cliente - aspecto) < 0.02) return c;   // ventana ajustada a la imagen
        int iw = c.Ancho, ih = c.Alto;
        if (cliente > aspecto) iw = (int)Math.Round(c.Alto * aspecto); else ih = (int)Math.Round(c.Ancho / aspecto);
        var x = c.Left + (c.Ancho - iw) / 2;
        var y = c.Top + (c.Alto - ih) / 2;
        return new Win32.RECT { Left = x, Top = y, Right = x + iw, Bottom = y + ih };
    }

    private void Seguir()
    {
        var h = _c.EsIphone ? Video.Hwnd : _c.Android.Hwnd;
        if (h == IntPtr.Zero || !Win32.IsWindow(h)) return;
        if (h != _idHwnd) { _idHwnd = h; _idIntentos = 25; }
        if (_idIntentos > 0) AplicarIdentidad(h);
        var fg = Win32.GetForegroundWindow();
        var visible = !Win32.IsIconic(h) && (fg == h || fg == _barra?.Hwnd || (_editor != null && (fg == _editor.Hwnd || fg == _panel?.Hwnd)));
        // Sin foco: se revisa 4 veces por segundo en vez de ~33 (menos CPU mientras usas otra app)
        var intervalo = TimeSpan.FromMilliseconds(visible ? 30 : 250);
        if (_seguir.Interval != intervalo) _seguir.Interval = intervalo;
        var imagen = ZonaImagen(h);
        if (!_c.EsIphone) Canal.DimensionAndroid(imagen.Alto > imagen.Ancho ? Math.Min(Ancho, Alto) : Math.Max(Ancho, Alto), imagen.Alto > imagen.Ancho ? Math.Max(Ancho, Alto) : Math.Min(Ancho, Alto));
        var vertical = imagen.Alto > imagen.Ancho;
        if (imagen.Ancho > 0 && vertical != _vertical && _editor == null)
        {
            // El iPhone giró: se usan los controles de esa orientación
            _vertical = vertical;
            AplicarOrientacion();
        }
        Mapeo.Imagen = imagen;
        Mapeo.Vigilar();
        if (LimiteGratis()) return;
        // La barra lateral es parte de la ventana: se ve mientras la imagen esté en pantalla (con o sin foco)
        // y va pegada a su derecha. Orden: video | barra | panel del editor.
        var enPantalla = !Win32.IsIconic(h) && Win32.IsWindowVisible(h);
        _barra?.Seguir(h, enPantalla, visible);
        var offset = _barra?.AnchoVisiblePx ?? 0;
        if (_editor != null)
        {
            if (visible)
            {
                _editor.Seguir(imagen);
                if (_barra != null && _barra.Reserva > 0 && _barra.ZonaVideo(out var zv)) _panel?.Acoplar(zv, _barra.Reserva);
                else _panel?.Seguir(h, offset);   // pantalla completa: el panel va por dentro
            }
            else { _editor.Hide(); _panel?.Hide(); }
        }
        else
        {
            _capa?.Seguir(imagen, visible);
            _panel?.Hide();
        }
        if (_encima) Win32.SetWindowPos(h, Win32.HWND_TOPMOST, 0, 0, 0, 0, Win32.SWP_NOMOVE | Win32.SWP_NOSIZE | Win32.SWP_NOACTIVATE);
    }

    public void RefrescarEstado()
    {
        _capa?.Actualizar(Mapeo.Perfil, Mapeo.Activo, Mapeo.Libre);
        RefrescarBarra();
    }

    public void RefrescarBarra() => _barra?.Estado(_c.Latencia, _c.Fps, Mapeo.Activo, _c.Config.VerMarcas, _encima, Canal.Conectado, Editando, _c.Config.OpacidadMarcas, _c.Dispositivo, _c.FpsIphone, _c.FpsSaltados, _c.PaquetesPerdidos);

    /// <summary>Posición y tamaño de la imagen guardados para la orientación actual ("x,y,ancho,alto,llena").</summary>
    public string VentanaGuardada() => _vertical ? _c.Config.VentanaVideoV : _c.Config.VentanaVideoH;

    public void GuardarVentana(string valor)
    {
        if (valor == VentanaGuardada()) return;
        if (_vertical) _c.Config.VentanaVideoV = valor; else _c.Config.VentanaVideoH = valor;
        _c.Guardar();
    }

    /// <summary>Ajusta la ventana a la imagen del iPhone: sin franjas negras.</summary>
    public void AjustarAImagen()
    {
        var h = _c.EsIphone ? Video.Hwnd : _c.Android.Hwnd;
        if (h == IntPtr.Zero || _barra == null) return;
        var imagen = ZonaImagen(h);
        _barra.AjustarAImagen(imagen);
        _c.Anotar("Ventana ajustada a la imagen", "info");
    }

    /// <summary>La barra lateral se recuerda expandida (iconos + nombres) o compacta (solo iconos).</summary>
    public bool BarraExpandida
    {
        get => _c.Config.BarraExpandida;
        set { if (_c.Config.BarraExpandida == value) return; _c.Config.BarraExpandida = value; _c.Guardar(); }
    }

    // ------------------------------------------------------------------ Acciones de la barra

    public void AlternarEditor()
    {
        if (_editor != null) CerrarEditorPreguntando(); else EditarMapeo();
    }

    public void AlternarMapeo()
    {
        if (!Canal.Conectado) { _c.Anotar("El canal de mapeo no está disponible", "aviso"); return; }
        Win32.SetForegroundWindow(_c.EsIphone ? Video.Hwnd : _c.Android.Hwnd);
        Mapeo.Alternar();
    }

    public void AlternarMarcas()
    {
        _c.Config.VerMarcas = !_c.Config.VerMarcas;
        _c.Guardar();
    }

    /// <summary>Rueda del mouse sobre el botón de marcas: más o menos visibles.</summary>
    public void CambiarVisibilidad(int pasos) => CambiarVisibilidadAbs(_c.Config.OpacidadMarcas + pasos * 10);

    /// <summary>Barra de visibilidad: 0 = controles completamente invisibles, 100 = opacos.</summary>
    public void CambiarVisibilidadAbs(int valor)
    {
        _c.Config.OpacidadMarcas = valor;
        if (valor > 0 && !_c.Config.VerMarcas) _c.Config.VerMarcas = true;
        _c.Anotar(valor == 0 ? "Controles ocultos" : $"Visibilidad de las marcas: {_c.Config.OpacidadMarcas} %", "info");
        _c.Guardar();
        AplicarMarcas();
        RefrescarBarra();
    }

    public void AlternarEncima()
    {
        _encima = !_encima;
        var h = _c.EsIphone ? Video.Hwnd : _c.Android.Hwnd;
        if (!_encima && h != IntPtr.Zero)
            Win32.SetWindowPos(h, Win32.HWND_NOTOPMOST, 0, 0, 0, 0, Win32.SWP_NOMOVE | Win32.SWP_NOSIZE | Win32.SWP_NOACTIVATE);
        RefrescarEstado();
    }

    public void PantallaCompleta()
    {
        // Atajo propio del motor de video: Alt+F
        Win32.SetForegroundWindow(_c.EsIphone ? Video.Hwnd : _c.Android.Hwnd);
        Win32.keybd_event(0xA4, 0, 0, UIntPtr.Zero);
        Win32.keybd_event(0x46, 0, 0, UIntPtr.Zero);
        Win32.keybd_event(0x46, 0, 2, UIntPtr.Zero);
        Win32.keybd_event(0xA4, 0, 2, UIntPtr.Zero);
    }

    public void Boton(string nombre) => _c.BotonTelefono(nombre);
    public void Captura() => _c.Captura();
}

