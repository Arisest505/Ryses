using System.ComponentModel;
using System.IO;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Imaging;
using System.Windows.Threading;

namespace Ryses.App;

public partial class MainWindow : Window
{
    private readonly Controlador _c = App.Ctl;
    private readonly Dictionary<string, Func<FrameworkElement>> _fabricas;
    private readonly Dictionary<string, FrameworkElement> _vistas = new();
    private readonly DispatcherTimer _autoguardado = new() { Interval = TimeSpan.FromMilliseconds(700) };
    private readonly DispatcherTimer _toastTimer = new() { Interval = TimeSpan.FromSeconds(3.2) };
    private Storyboard? _pulso;
    private string _actual = "";

    private static readonly (string tag, string titulo, string bajada)[] Secciones =
    {
        ("inicio", "Inicio", "Todo lo que importa de Ryses, en una sola pantalla."),
        ("conexion", "Conexión", "Cómo llega tu iPhone a la PC: modo, conexión instantánea y sonido."),
        ("video", "Video", "Fluidez, FPS, ventana de juego y motor de la imagen del iPhone."),
        ("mapeador", "Mapeador", "Teclas y mouse convertidos en toques sobre la pantalla."),
        ("perfiles", "Perfiles", "Guarda, cambia y comparte tus configuraciones."),
        ("apariencia", "Apariencia", "Fondo oscuro o claro, color de los bordes, negros y blur."),
        ("extras", "Sistema", "Windows, notificaciones y diagnóstico."),
        ("plus", "Ryses Plus", "Tu suscripción y las funciones extra para quienes apoyan Ryses."),
        ("redes", "Redes sociales", "Encuentra Ryses en TikTok y Discord."),
        ("info", "Información", "Versión, componentes, rutas y licencias."),
    };

    // Palabras clave para el buscador (sección → términos)
    private static readonly Dictionary<string, string> Claves = new()
    {
        ["inicio"] = "iniciar detener estado pasos registros botones captura volumen",
        ["conexion"] = "conexion conectar transmision legacy new modo instantanea preparar audio sonido pausa reiniciar cable confiar",
        ["video"] = "video imagen fps latencia buffer fluidez retraso pantalla completa ventana render direct3d opengl siempre encima bordes comando motor posicion",
        ["mapeador"] = "mapeo teclas joystick free fire perfiles mapeador controles atajos f1 toque mantener deslizar camara",
        ["perfiles"] = "perfil importar exportar duplicar restaurar oficial",
        ["apariencia"] = "tema apariencia color colores fondo oscuro claro blur transparente bordes rojo dorado negro acento opacidad imagen personaje png",
        ["extras"] = "sistema windows notificaciones avisos suspension apagar pantalla debug registros diagnostico",
        ["plus"] = "plus suscripcion premium licencia clave pagar comprar fondo imagen",
        ["redes"] = "redes sociales tiktok discord comunidad enlaces",
        ["info"] = "version licencias rutas python scrcpy creditos",
    };

    public MainWindow()
    {
        InitializeComponent();
        try
        {
            var icono = Rutas.Img("ryses-app.ico");
            if (File.Exists(icono)) Icon = new BitmapImage(new Uri(icono, UriKind.Absolute));
        }
        catch { }
        DataContext = _c;

        _fabricas = new()
        {
            ["inicio"] = () => new Vistas.InicioVista(),
            ["conexion"] = () => _c.EsIphone ? new Vistas.EnlaceVista() : new Vistas.ConexionVista(),
            ["video"] = () => _c.EsIphone ? new Vistas.VideoVista() : new Vistas.PantallaVista(),
            ["mapeador"] = () => new Vistas.MapeadorVista(),
            ["perfiles"] = () => new Vistas.PerfilesVista(),
            ["apariencia"] = () => new Vistas.AparienciaVista(),
            ["extras"] = () => new Vistas.ExtrasVista(),
            ["plus"] = () => new Vistas.PlusVista(),
            ["redes"] = () => new Vistas.RedesVista(),
            ["info"] = () => new Vistas.InfoVista(),
        };

        CargarImagenes();
        AjustarAPantalla();
        SizeChanged += (_, e) => Adaptar(e.NewSize);

        SourceInitialized += (_, _) => AplicarFondoTransparente();
        // Ventana por capas maximizada: sin esto taparía la barra de tareas
        MaxHeight = SystemParameters.MaximizedPrimaryScreenHeight;
        MaxWidth = SystemParameters.MaximizedPrimaryScreenWidth;
        Loaded += (_, _) => { Mostrar("inicio", primera: true); _c.Precalentar(); DibujarManchas(); PrepararVistas(); };
        _manchasReloj.Tick += (_, _) => { _manchasReloj.Stop(); DibujarManchas(); };
        SizeChanged += (_, _) => { _manchasReloj.Stop(); _manchasReloj.Start(); };
        DpiChanged += (_, _) => { _manchasReloj.Stop(); _manchasReloj.Start(); };
        StateChanged += (_, _) =>
        {
            var max = WindowState == WindowState.Maximized;
            BtnMax.SetValue(Ui.IcoProperty, FindResource(max ? "I.Restaurar" : "I.Maximizar"));
            // Con WindowChrome la ventana maximizada se sale unos píxeles de la pantalla: se compensa
            var b = SystemParameters.WindowResizeBorderThickness;
            Raiz.Margin = max ? new Thickness(b.Left + 2, b.Top + 2, b.Right + 2, b.Bottom + 2) : new Thickness(0);
        };
        Closing += AlCerrar;

        _autoguardado.Tick += (_, _) => { _autoguardado.Stop(); _c.Guardar(); };
        EngancharPerfil(_c.Perfil);
        _c.PropertyChanged += AlCambiarControlador;
        _c.Config.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName is nameof(Config.Fondo) or nameof(Config.OpacidadFondo) or nameof(Config.Degradado)) { AplicarMaterial(); _autoguardado.Stop(); _autoguardado.Start(); }
            if (e.PropertyName is nameof(Config.ImagenFondo) or nameof(Config.ImagenFondoOpacidad) or nameof(Config.ImagenFondoTamano) or nameof(Config.ImagenFondoPosicion))
            { AplicarImagenFondo(e.PropertyName == nameof(Config.ImagenFondo)); _autoguardado.Stop(); _autoguardado.Start(); }
            if (e.PropertyName is nameof(Config.ConectarAlAbrir) or nameof(Config.AbrirImagenAlConectar)) { _autoguardado.Stop(); _autoguardado.Start(); }
        };
        _c.Plus.PropertyChanged += (_, e) => { if (e.PropertyName == nameof(Suscripcion.Activa)) { AplicarImagenFondo(true); AplicarMaterial(); } };
        SizeChanged += (_, _) => AplicarImagenFondo(false);
        AplicarImagenFondo(true);
        _c.Registros.CollectionChanged += (_, e) =>
        {
            if (_c.Config.Notificaciones && e.NewItems?.Count > 0 && e.NewItems[0] is Registro r && r.Tipo is "ok" or "aviso") MostrarToast(r.Texto);
        };
        _toastTimer.Tick += (_, _) => { _toastTimer.Stop(); Animar(Toast, OpacityProperty, 0, 220); AnimarTraslado(Toast, 16, 220); };
        ActualizarLed();
        ContentRendered += (_, _) => AvisarActualizada();
        _c.PlusTerminado += (cambios, reiniciar) =>
        {
            const string titulo = "Tu Ryses Plus terminó";
            var texto = "Sigues usando Ryses gratis. Esto vuelve a lo de la versión gratis:";
            if (reiniciar)
            {
                if (Ventanas.Dialogo.Preguntar(titulo, texto + "\n\nLos colores cambian al volver a abrir Ryses.", "Reiniciar ahora", "Más tarde", cambios, "I.Corona"))
                    App.Reiniciar();
            }
            else Ventanas.Dialogo.Informar(titulo, texto, cambios, "Entendido", "I.Corona");
        };
    }

    /// <summary>Después de actualizar, avisa una vez con qué versión se abrió Ryses.</summary>
    private void AvisarActualizada()
    {
        _ = Task.Delay(TimeSpan.FromSeconds(20)).ContinueWith(_ => Actualizador.LimpiarTemporales());
        var ahora = _c.VersionCorta;
        var antes = _c.Config.UltimaVersion;
        if (antes == ahora) return;
        _c.Config.UltimaVersion = ahora;
        _c.Guardar();
        if (antes.Length == 0) return;
        _c.Anotar($"Ryses se actualizó de {antes} a {ahora}", "ok");
        Ventanas.Dialogo.Informar($"Ryses se actualizó a {ahora}", $"Antes tenías {antes}. Esto es lo nuevo:", Actualizador.NotasLocales(ahora), "Entendido", "I.Descarga");
    }

    // ------------------------------------------------------------------ Diseño adaptable (4K, 1080p, 1600×1024, 1600×900, 1440×1080)

    private double _escala = 1;
    private string _modo = "";

    /// <summary>
    /// Tamaño inicial según el área libre del monitor. En pantallas muy grandes con escala 100 % (4K)
    /// todo se agranda para que no quede diminuto.
    /// </summary>
    private void AjustarAPantalla()
    {
        var wa = SystemParameters.WorkArea;
        _escala = wa.Width >= 3200 ? 1.5 : wa.Width >= 2400 ? 1.25 : 1;
        if (_escala > 1) Lienzo.LayoutTransform = new ScaleTransform(_escala, _escala);
        Width = Math.Min(1320 * _escala, wa.Width - 48);
        Height = Math.Min(900 * _escala, wa.Height - 40);
        MinWidth = Math.Min(880 * _escala, wa.Width - 24);
        MinHeight = Math.Min(600 * _escala, wa.Height - 24);
    }

    /// <summary>
    /// Ajusta la ventana a su tamaño: menú solo con iconos cuando es angosta, cabecera sin chips,
    /// título más chico en pantallas bajas y contenido centrado en pantallas muy anchas.
    /// </summary>
    private void Adaptar(Size tam)
    {
        var w = tam.Width / _escala;
        var h = tam.Height / _escala;
        var compacto = w < 1180;
        var bajo = h < 800;
        var modo = $"{compacto}{bajo}{w >= 1180 && w < 1320}{w > 1900}";
        if (modo == _modo) return;
        _modo = modo;

        // Menú lateral: solo iconos (con su nombre al pasar el mouse) cuando falta espacio
        ColMenu.Width = new GridLength(compacto ? 92 : 236);
        MenuGrid.Margin = compacto ? new Thickness(14, 22, 14, 18) : new Thickness(18, 26, 18, 20);
        Application.Current.Resources["Nav.Texto"] = compacto ? Visibility.Collapsed : Visibility.Visible;
        foreach (var rb in Menu.Children.OfType<RadioButton>()) rb.ToolTip = compacto ? rb.Content : null;
        var v = compacto ? Visibility.Collapsed : Visibility.Visible;
        MarcaNombre.Visibility = MarcaPunto.Visibility = MarcaVersion.Visibility = v;
        PerfilTexto.Visibility = PerfilIr.Visibility = v;
        Marca.Margin = compacto ? new Thickness(8, 0, 0, 26) : new Thickness(12, 0, 0, 34);

        // Cabecera: en ventanas medianas sobran los chips (el estado ya está en Inicio)
        ChipRendimiento.Visibility = w < 1320 ? Visibility.Collapsed : Visibility.Visible;
        ChipDispositivo.Visibility = w < 1050 ? Visibility.Collapsed : Visibility.Visible;
        AvatarCab.Visibility = w < 1000 ? Visibility.Collapsed : Visibility.Visible;
        FilaCabecera.Height = new GridLength(bajo ? 70 : 84);
        CabeceraGrid.Margin = compacto ? new Thickness(20, 0, 14, 0) : new Thickness(30, 0, 22, 0);

        // Título y márgenes: más compactos en pantallas bajas (1600×900, 1440×1080 con escala)
        Titulo.FontSize = bajo ? 32 : (double)FindResource("T.Display");
        Encabezado.Margin = bajo ? new Thickness(0, 0, 16, 12) : new Thickness(0, 0, 16, 18);
        Bajada.Visibility = h < 700 ? Visibility.Collapsed : Visibility.Visible;
        Desplazar.Padding = compacto ? new Thickness(20, 16, 6, 8) : new Thickness(30, 24, 14, 10);

        // Pantallas muy anchas: el contenido no se estira de lado a lado
        Contenido.MaxWidth = w > 1900 ? 1560 : double.PositiveInfinity;
    }

    // ------------------------------------------------------------------ Fondo blur transparente (Windows 11 Acrylic)

    [DllImport("dwmapi.dll")] private static extern int DwmSetWindowAttribute(IntPtr hwnd, int attr, ref int value, int size);
    [DllImport("dwmapi.dll")] private static extern int DwmExtendFrameIntoClientArea(IntPtr hwnd, ref Margenes m);
    [StructLayout(LayoutKind.Sequential)] private struct Margenes { public int Izq, Der, Arr, Aba; }

    private IntPtr _hwnd;
    private bool _sinAcrilico;

    [DllImport("user32.dll", EntryPoint = "GetWindowLongPtrW")] private static extern IntPtr GetWindowLongPtr(IntPtr h, int i);
    [DllImport("user32.dll", EntryPoint = "SetWindowLongPtrW")] private static extern IntPtr SetWindowLongPtr(IntPtr h, int i, IntPtr v);

    private void AplicarFondoTransparente()
    {
        var hwnd = _hwnd = new WindowInteropHelper(this).Handle;
        var fuente = HwndSource.FromHwnd(hwnd);
        if (fuente?.CompositionTarget != null) fuente.CompositionTarget.BackgroundColor = Colors.Transparent;
        // Sin WS_SYSMENU Windows no dibuja sus propios botones de minimizar/maximizar/cerrar
        // debajo de los de Ryses (eso era lo que se veía "doble").
        var estilo = GetWindowLongPtr(hwnd, -16).ToInt64();
        SetWindowLongPtr(hwnd, -16, new IntPtr(estilo & ~0x00080000L));
        try
        {
            int claro = Tema.FondoOscuro ? 1 : 0; DwmSetWindowAttribute(hwnd, 20, ref claro, sizeof(int));   // modo claro u oscuro
            int esquinas = 2; DwmSetWindowAttribute(hwnd, 33, ref esquinas, sizeof(int));     // esquinas redondeadas
        }
        catch { }
        AplicarMaterial();
    }

    // Blur clásico de Windows (funciona aunque la ventana no tenga el foco, en Windows 10 y 11)
    [StructLayout(LayoutKind.Sequential)] private struct Acento { public int Estado, Banderas, Color, Animacion; }
    [StructLayout(LayoutKind.Sequential)] private struct DatosComposicion { public int Atributo; public IntPtr Datos; public int Tamano; }
    [DllImport("user32.dll")] private static extern int SetWindowCompositionAttribute(IntPtr hwnd, ref DatosComposicion d);

    private bool PonerAcento(int estado, uint colorAbgr)
    {
        var acento = new Acento { Estado = estado, Banderas = 2, Color = unchecked((int)colorAbgr) };
        var tam = Marshal.SizeOf(acento);
        var ptr = Marshal.AllocHGlobal(tam);
        try
        {
            Marshal.StructureToPtr(acento, ptr, false);
            var d = new DatosComposicion { Atributo = 19, Datos = ptr, Tamano = tam };   // WCA_ACCENT_POLICY
            return SetWindowCompositionAttribute(_hwnd, ref d) != 0;
        }
        catch { return false; }
        finally { Marshal.FreeHGlobal(ptr); }
    }

    /// <summary>Aplica el material (blur acrílico / Mica) y la opacidad elegidos en Apariencia.</summary>
    // ------------------------------------------------------------------ Fluidez

    private readonly DispatcherTimer _manchasReloj = new() { Interval = TimeSpan.FromMilliseconds(160) };

    /// <summary>
    /// Pinta las manchas difuminadas del fondo en una imagen fija (a media resolución, como el caché de antes).
    /// La ventana es por capas, así que cada cuadro de cualquier animación vuelve a componer la ventana entera;
    /// con el blur ya hecho imagen, ese cuadro sale mucho más barato y la app se siente más fluida. El aspecto es el mismo.
    /// </summary>
    private void DibujarManchas()
    {
        try
        {
            var w = Raiz.ActualWidth; var h = Raiz.ActualHeight;
            if (w < 1 || h < 1) return;
            if (ManchasFuente.Parent is Grid padre) padre.Children.Remove(ManchasFuente);
            ManchasFuente.Measure(new Size(w, h));
            ManchasFuente.Arrange(new Rect(0, 0, w, h));
            ManchasFuente.UpdateLayout();
            var dpi = VisualTreeHelper.GetDpi(this);
            var escala = 0.5;
            var rtb = new RenderTargetBitmap(
                Math.Max(1, (int)Math.Ceiling(w * dpi.DpiScaleX * escala)), Math.Max(1, (int)Math.Ceiling(h * dpi.DpiScaleY * escala)),
                96 * dpi.DpiScaleX * escala, 96 * dpi.DpiScaleY * escala, PixelFormats.Pbgra32);
            rtb.Render(ManchasFuente);
            rtb.Freeze();
            ManchasFoto.Source = rtb;
        }
        catch
        {
            // Si no se pudo hacer la imagen, las manchas vuelven a dibujarse en vivo como antes
            ManchasFoto.Source = null;
            if (ManchasFuente.Parent == null) Manchas.Children.Add(ManchasFuente);
        }
    }

    /// <summary>Crea las vistas que faltan cuando la app está libre, para que abrir cada módulo sea inmediato.</summary>
    private readonly HashSet<string> _sinPreparar = new();

    private void PrepararVistas()
    {
        var pendiente = _fabricas.Keys.FirstOrDefault(k => !_vistas.ContainsKey(k) && !_sinPreparar.Contains(k));
        if (pendiente == null) return;
        Dispatcher.BeginInvoke(DispatcherPriority.ApplicationIdle, () =>
        {
            try { if (!_vistas.ContainsKey(pendiente)) _vistas[pendiente] = _fabricas[pendiente](); }
            catch { _sinPreparar.Add(pendiente); }   // se intentará de nuevo al abrir el módulo
            PrepararVistas();
        });
    }

    public void AplicarMaterial()
    {
        if (_hwnd == IntPtr.Zero) return;
        // "claro" = transparente sin difuminar; cualquier otro valor = blur detrás de la ventana
        var oscuro = Tema.FondoOscuro;
        var acento = _c.Config.Fondo == "claro" ? PonerAcento(0, 0) : PonerAcento(4, oscuro ? 0x01100D0Du : 0x01F6F3F3u);
        _sinAcrilico = !acento;
        RegistrarFondo(acento, 0);

        // 0 % = solo lo que hay detrás; 100 % = blanco sólido. Barra y tarjetas siguen al fondo.
        // El velo nunca llega a alfa 0: en una ventana por capas eso dejaría pasar los clics al escritorio.
        var o = _c.Config.OpacidadFondo / 100.0;
        // Oscuro (tipo iPhone): velo negro translúcido sobre el blur; claro: velo blanco
        var baseVelo = oscuro ? Color.FromRgb(0x0B, 0x0B, 0x0E) : Color.FromRgb(0xF3, 0xF3, 0xF6);
        var baseSup = oscuro ? Color.FromRgb(0x22, 0x22, 0x28) : Colors.White;
        var alfaVelo = (byte)Math.Max(1, Math.Round((oscuro ? 90 : 0) + (oscuro ? 150 : 230) * o));
        Velo.Background = new SolidColorBrush(Tema.ConAlfa(baseVelo, alfaVelo));
        // Ryses Plus: degradado de hasta 3 colores encima del blur (la opacidad del fondo decide cuánto se ve el blur)
        if (_c.Config.Fondo == "degradado" && _c.Plus.Activa)
        {
            var colores = _c.Config.Degradado.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
                                             .Where(Tema.EsHex).Take(3).Select(h => Tema.Hex(h)).ToList();
            if (colores.Count == 1) colores.Add(colores[0]);
            if (colores.Count >= 2)
            {
                var alfa = (byte)Math.Clamp(Math.Round(70 + 185 * o), 1, 255);
                var g = new LinearGradientBrush { StartPoint = new Point(0, 0), EndPoint = new Point(1, 1) };
                for (var i = 0; i < colores.Count; i++) g.GradientStops.Add(new GradientStop(Tema.ConAlfa(colores[i], alfa), i / (double)(colores.Count - 1)));
                g.Freeze();
                Velo.Background = g;
            }
        }
        Manchas.Opacity = Math.Clamp((oscuro ? 0.35 : 0) + o * 0.9, 0, 0.9);
        if (Velo.Background is LinearGradientBrush) Manchas.Opacity *= 0.3;   // el degradado manda
        Application.Current.Resources["Sup.Barra"] = new SolidColorBrush(Tema.ConAlfa(baseSup, (byte)Math.Round((oscuro ? 60 : 30) + 140 * o)));
        Application.Current.Resources["Sup.Tarjeta"] = new SolidColorBrush(Tema.ConAlfa(baseSup, (byte)Math.Round((oscuro ? 90 : 70) + 140 * o)));
    }

    private void RegistrarFondo(bool acento, int r38)
    {
        try
        {
            var dir = System.IO.Path.Combine(Rutas.Raiz, "registros");
            System.IO.Directory.CreateDirectory(dir);
            var fuente = HwndSource.FromHwnd(_hwnd);
            System.IO.File.AppendAllText(System.IO.Path.Combine(dir, "fondo.log"),
                $"{DateTime.Now:yyyy-MM-dd HH:mm:ss} windows={Environment.OSVersion.Version} material={_c.Config.Fondo} opacidad={_c.Config.OpacidadFondo} " +
                $"acento={acento} capas={AllowsTransparency} render={RenderCapability.Tier >> 16} fondoHwnd={fuente?.CompositionTarget?.BackgroundColor}\r\n");
        }
        catch { }
    }

    private void CargarImagenes()
    {
        BitmapImage? Img(string n)
        {
            var r = Rutas.Img(n);
            if (!File.Exists(r)) return null;
            var b = new BitmapImage();
            b.BeginInit(); b.UriSource = new Uri(r); b.CacheOption = BitmapCacheOption.OnLoad; b.DecodePixelWidth = 160; b.EndInit(); b.Freeze();
            return b;
        }
        Logo.Source = Img("ryses-icono-512.png");
        var avatar = Img("perfil-ryes.png");
        AvatarGrande.ImageSource = avatar;
        AvatarCabecera.ImageSource = avatar;
        var ico = Rutas.Img("ryses-app.ico");
        if (File.Exists(ico)) Icon = BitmapFrame.Create(new Uri(ico));
    }

    // ------------------------------------------------------------------ Fondo con imagen (Ryses Plus)

    /// <summary>Carga una imagen sin bloquear el archivo. Devuelve null si no existe o no se puede leer.</summary>
    public static BitmapImage? CargarImagen(string? ruta, int ancho = 0)
    {
        if (string.IsNullOrWhiteSpace(ruta) || !File.Exists(ruta)) return null;
        try
        {
            var b = new BitmapImage();
            b.BeginInit();
            b.UriSource = new Uri(ruta);
            b.CacheOption = BitmapCacheOption.OnLoad;
            b.CreateOptions = BitmapCreateOptions.IgnoreImageCache;
            if (ancho > 0) b.DecodePixelWidth = ancho;
            b.EndInit();
            b.Freeze();
            return b;
        }
        catch { return null; }
    }

    /// <summary>
    /// Pone la imagen del usuario delante del blur (solo con Plus activo). No lleva efectos, así que
    /// el blur de Windows y las manchas difuminadas quedan detrás y la imagen se ve nítida.
    /// </summary>
    private void AplicarImagenFondo(bool recargar)
    {
        var cfg = _c.Config;
        if (!_c.Plus.Activa || string.IsNullOrWhiteSpace(cfg.ImagenFondo))
        {
            ImagenFondo.Source = null;
            ImagenFondo.Visibility = Visibility.Collapsed;
            return;
        }
        if (recargar || ImagenFondo.Source == null)
            ImagenFondo.Source = CargarImagen(cfg.ImagenFondo, (int)Math.Min(2560, SystemParameters.PrimaryScreenWidth));
        if (ImagenFondo.Source == null) { ImagenFondo.Visibility = Visibility.Collapsed; return; }

        ImagenFondo.Visibility = Visibility.Visible;
        ImagenFondo.Opacity = cfg.ImagenFondoOpacidad / 100.0;
        var alto = Raiz.ActualHeight > 0 ? Raiz.ActualHeight : Height;
        switch (cfg.ImagenFondoPosicion)
        {
            case "llenar":
                ImagenFondo.Stretch = Stretch.UniformToFill;
                ImagenFondo.Height = double.NaN;
                ImagenFondo.HorizontalAlignment = HorizontalAlignment.Stretch;
                ImagenFondo.VerticalAlignment = VerticalAlignment.Stretch;
                break;
            default:
                ImagenFondo.Stretch = Stretch.Uniform;
                ImagenFondo.Height = Math.Max(80, alto * cfg.ImagenFondoTamano / 100.0);
                ImagenFondo.HorizontalAlignment = cfg.ImagenFondoPosicion switch
                {
                    "abajo-izquierda" => HorizontalAlignment.Left,
                    "centro" => HorizontalAlignment.Center,
                    _ => HorizontalAlignment.Right,
                };
                ImagenFondo.VerticalAlignment = cfg.ImagenFondoPosicion == "centro" ? VerticalAlignment.Center : VerticalAlignment.Bottom;
                break;
        }
    }

    // ------------------------------------------------------------------ Navegación

    private void Nav_Checked(object sender, RoutedEventArgs e)
    {
        if (sender is RadioButton { Tag: string tag } && IsLoaded) Mostrar(tag);
    }

    public void Ir(string tag)
    {
        foreach (var rb in Menu.Children.OfType<RadioButton>())
            if ((string)rb.Tag == tag) rb.IsChecked = true;
    }

    private void IrPerfiles(object sender, RoutedEventArgs e) => Ir("perfiles");
    private void IrPlus_Click(object sender, RoutedEventArgs e) => Ir("plus");
    private void IrInicioRegistros(object sender, RoutedEventArgs e) { _c.NoLeidos = 0; Ir("inicio"); }

    private void Mostrar(string tag, bool primera = false)
    {
        if (tag == _actual) return;
        _actual = tag;
        var sec = Secciones.First(s => s.tag == tag);
        if (!_vistas.TryGetValue(tag, out var vista)) _vistas[tag] = vista = _fabricas[tag]();

        Titulo.Text = sec.titulo;
        Bajada.Text = !_c.EsIphone && tag == "conexion" ? "Conecta Android por USB o Wi-Fi." : !_c.EsIphone && tag == "video" ? "Ajustes de pantalla y resolución de Android." : sec.bajada;
        Vista.Content = vista;
        Desplazar.ScrollToTop();

        // Entrada: título se desliza, subrayado crece, contenido sube con fundido y las tarjetas entran en cascada
        AnimarTraslado(Titulo, 14, 0, 260, eje: 'x');
        var sub = (ScaleTransform)Subrayado.RenderTransform;
        sub.BeginAnimation(ScaleTransform.ScaleXProperty, new DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(380)) { EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut } });
        Vista.Opacity = 0;
        Animar(Vista, OpacityProperty, 1, 240);
        AnimarTraslado(Vista, 12, 0, 280);
        Cascada(vista);
    }

    /// <summary>Hace entrar las tarjetas de una vista una tras otra (70 ms de separación).</summary>
    private static void Cascada(FrameworkElement vista)
    {
        var tarjetas = Descendientes<Border>(vista).Where(b => b.Tag as string == "tarjeta").Take(12).ToList();
        for (var i = 0; i < tarjetas.Count; i++)
        {
            var t = tarjetas[i];
            if (t.RenderTransform is not TranslateTransform tr) t.RenderTransform = tr = new TranslateTransform();
            var inicio = TimeSpan.FromMilliseconds(60 + i * 70);
            t.Opacity = 0;
            t.BeginAnimation(OpacityProperty, new DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(320)) { BeginTime = inicio });
            tr.BeginAnimation(TranslateTransform.YProperty, new DoubleAnimation(16, 0, TimeSpan.FromMilliseconds(380)) { BeginTime = inicio, EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut } });
        }
    }

    public static IEnumerable<T> Descendientes<T>(DependencyObject raiz) where T : DependencyObject
    {
        foreach (var hijo in LogicalTreeHelper.GetChildren(raiz).OfType<DependencyObject>())
        {
            if (hijo is T t) yield return t;
            foreach (var n in Descendientes<T>(hijo)) yield return n;
        }
    }

    // ------------------------------------------------------------------ Estado y LED

    private void Pausa_Click(object sender, RoutedEventArgs e) => _ = _c.AlternarPausa();

    private void AlCambiarControlador(object? s, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(Controlador.EsIphone))
        {
            _vistas.Remove("conexion"); _vistas.Remove("video");
            if (_actual is "conexion" or "video") { var tag = _actual; _actual = ""; Mostrar(tag); }
        }
        if (e.PropertyName == nameof(Controlador.Pausado))
        {
            BtnPausaCab.SetValue(Ui.IcoProperty, FindResource(_c.Pausado ? "I.Play" : "I.Pausa"));
            BtnPausaCab.ToolTip = _c.Pausado ? "Reanudar la conexión con el iPhone" : "Pausar: deja de conectarse al iPhone";
        }
        if (e.PropertyName == nameof(Controlador.Fase)) ActualizarLed();
        if (e.PropertyName == nameof(Controlador.Perfil)) EngancharPerfil(_c.Perfil);
        if (e.PropertyName == nameof(Controlador.NoLeidos) && _c.NoLeidos > 0)
        {
            var st = (ScaleTransform)Insignia.RenderTransform;
            var a = new DoubleAnimation(1.35, 1, TimeSpan.FromMilliseconds(380)) { EasingFunction = new BackEase { EasingMode = EasingMode.EaseOut } };
            st.BeginAnimation(ScaleTransform.ScaleXProperty, a);
            st.BeginAnimation(ScaleTransform.ScaleYProperty, a);
        }
    }

    private Perfil? _perfilEnganchado;
    private void EngancharPerfil(Perfil p)
    {
        if (_perfilEnganchado != null) _perfilEnganchado.PropertyChanged -= PerfilCambio;
        _perfilEnganchado = p;
        p.PropertyChanged += PerfilCambio;
    }

    private void PerfilCambio(object? s, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(Perfil.Modificado)) return;
        _c.RefrescarComando();
        _autoguardado.Stop(); _autoguardado.Start();
    }

    private void ActualizarLed()
    {
        var (color, pulso) = _c.Fase switch
        {
            "conectado" or "transmitiendo" => ((Brush)FindResource("Ok"), false),
            "conectando" => ((Brush)FindResource("Oro"), true),
            "error" => ((Brush)FindResource("Error"), false),
            _ => ((Brush)FindResource("GrisClaro"), false),
        };
        Led.Fill = color;
        _pulso?.Stop(LedPulso);
        LedPulso.Opacity = 0;
        if (!pulso) return;
        // Pulso suave mientras conecta (se detiene al conectar)
        _pulso = new Storyboard { RepeatBehavior = RepeatBehavior.Forever };
        Timeline.SetDesiredFrameRate(_pulso, 30);   // pulso lento: 30 cuadros bastan y la ventana trabaja la mitad
        var esc = new DoubleAnimation(1, 2.4, TimeSpan.FromMilliseconds(1100));
        var op = new DoubleAnimation(0.8, 0, TimeSpan.FromMilliseconds(1100));
        Storyboard.SetTarget(esc, LedPulso); Storyboard.SetTargetProperty(esc, new PropertyPath("RenderTransform.ScaleX"));
        var escY = esc.Clone(); Storyboard.SetTarget(escY, LedPulso); Storyboard.SetTargetProperty(escY, new PropertyPath("RenderTransform.ScaleY"));
        Storyboard.SetTarget(op, LedPulso); Storyboard.SetTargetProperty(op, new PropertyPath(OpacityProperty));
        _pulso.Children.Add(esc); _pulso.Children.Add(escY); _pulso.Children.Add(op);
        _pulso.Begin(LedPulso, true);
    }

    public void MostrarToast(string texto)
    {
        ToastTexto.Text = texto;
        Animar(Toast, OpacityProperty, 1, 200);
        AnimarTraslado(Toast, 16, 0, 260);
        _toastTimer.Stop(); _toastTimer.Start();
    }

    // ------------------------------------------------------------------ Buscador

    private void Buscar_Changed(object sender, TextChangedEventArgs e)
    {
        var q = Buscar.Text.Trim().ToLowerInvariant();
        BuscarPista.Visibility = q.Length == 0 ? Visibility.Visible : Visibility.Collapsed;
        if (q.Length == 0) { Sugerencias.IsOpen = false; return; }
        var r = Secciones.Where(s => s.titulo.ToLowerInvariant().Contains(q) || Claves[s.tag].Contains(q))
            .Select(s => new ListBoxItem { Content = s.titulo, Tag = s.tag, Style = (Style)FindResource("Fila") }).ToList();
        ListaSugerencias.ItemsSource = r;
        Sugerencias.IsOpen = r.Count > 0;
    }

    private void Buscar_KeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Enter && ListaSugerencias.Items.Count > 0 && ListaSugerencias.Items[0] is ListBoxItem { Tag: string t }) IrBusqueda(t);
        if (e.Key == Key.Escape) { Buscar.Clear(); Sugerencias.IsOpen = false; }
    }

    private void Sugerencia_Click(object sender, MouseButtonEventArgs e)
    {
        if (ListaSugerencias.SelectedItem is ListBoxItem { Tag: string t }) IrBusqueda(t);
    }

    private void IrBusqueda(string tag) { Sugerencias.IsOpen = false; Buscar.Clear(); Ir(tag); }

    private void Notificaciones_Click(object sender, RoutedEventArgs e)
    {
        var ultimo = _c.Registros.FirstOrDefault();
        MostrarToast(ultimo == null ? "Sin notificaciones nuevas" : $"{ultimo.Hora} · {ultimo.Texto}");
        _c.NoLeidos = 0;
    }

    // ------------------------------------------------------------------ Ventana

    private void Arrastrar(object sender, MouseButtonEventArgs e)
    {
        if (e.OriginalSource is not (Border or Grid or TextBlock or StackPanel)) return;
        if (e.ClickCount == 2) { Max_Click(sender, e); return; }
        if (e.ButtonState == MouseButtonState.Pressed) DragMove();
    }

    private void Min_Click(object sender, RoutedEventArgs e) => WindowState = WindowState.Minimized;
    private void Max_Click(object sender, RoutedEventArgs e) =>
        WindowState = WindowState == WindowState.Maximized ? WindowState.Normal : WindowState.Maximized;
    private void Cerrar_Click(object sender, RoutedEventArgs e) => Close();

    private void AlCerrar(object? sender, CancelEventArgs e)
    {
        _c.Guardar();
        _c.Android.DetenerScrcpy();
        _c.Apagar();
    }

    // ------------------------------------------------------------------ Utilidades de animación

    private static void Animar(UIElement el, DependencyProperty prop, double a, int ms) =>
        el.BeginAnimation(prop, new DoubleAnimation(a, TimeSpan.FromMilliseconds(ms)) { EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut } });

    private static void AnimarTraslado(UIElement el, double a, int ms) => AnimarTraslado(el, null, a, ms);

    private static void AnimarTraslado(UIElement el, double? desde, double a, int ms, char eje = 'y')
    {
        if (el.RenderTransform is not TranslateTransform tr) el.RenderTransform = tr = new TranslateTransform();
        var anim = new DoubleAnimation(a, TimeSpan.FromMilliseconds(ms)) { EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut } };
        if (desde is { } d) anim.From = d;
        tr.BeginAnimation(eje == 'x' ? TranslateTransform.XProperty : TranslateTransform.YProperty, anim);
    }
}
