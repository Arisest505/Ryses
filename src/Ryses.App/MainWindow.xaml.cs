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
        ("video", "Transmisión", "Modo de video, ventana de juego, audio y fluidez del iPhone."),
        ("controles", "Controles", "Teclado, mouse, gamepad y panel táctil."),
        ("mapeador", "Mapeador", "Teclas y mouse convertidos en toques sobre la pantalla."),
        ("perfiles", "Perfiles", "Guarda, cambia y comparte tus configuraciones."),
        ("extras", "Opciones extras", "Comportamiento, atajos y diagnóstico."),
        ("info", "Información", "Versión, componentes, rutas y licencias."),
    };

    // Palabras clave para el buscador (sección → términos)
    private static readonly Dictionary<string, string> Claves = new()
    {
        ["inicio"] = "iniciar detener estado pasos registros botones captura volumen",
        ["video"] = "transmision video imagen fps buffer audio legacy new pantalla completa ventana render siempre encima bordes",
        ["controles"] = "teclado mouse raton gamepad uhid sdk aoa clics tactil toque",
        ["mapeador"] = "mapeo teclas joystick free fire perfiles mapeador",
        ["perfiles"] = "perfil importar exportar duplicar restaurar oficial",
        ["extras"] = "suspension bloqueo apagar fps mod atajo cursor debug registros comando",
        ["info"] = "version licencias rutas python scrcpy creditos",
    };

    public MainWindow()
    {
        InitializeComponent();
        DataContext = _c;

        _fabricas = new()
        {
            ["inicio"] = () => new Vistas.InicioVista(),
            ["video"] = () => new Vistas.VideoVista(),
            ["controles"] = () => new Vistas.ControlesVista(),
            ["mapeador"] = () => new Vistas.MapeadorVista(),
            ["perfiles"] = () => new Vistas.PerfilesVista(),
            ["extras"] = () => new Vistas.ExtrasVista(),
            ["info"] = () => new Vistas.InfoVista(),
        };

        CargarImagenes();

        SourceInitialized += (_, _) => AplicarFondoTransparente();
        // Ventana por capas maximizada: sin esto taparía la barra de tareas
        MaxHeight = SystemParameters.MaximizedPrimaryScreenHeight;
        MaxWidth = SystemParameters.MaximizedPrimaryScreenWidth;
        Loaded += (_, _) => { Mostrar("inicio", primera: true); _c.Precalentar(); };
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
            if (e.PropertyName is nameof(Config.Fondo) or nameof(Config.OpacidadFondo)) { AplicarMaterial(); _autoguardado.Stop(); _autoguardado.Start(); }
        };
        _c.Registros.CollectionChanged += (_, e) =>
        {
            if (e.NewItems?.Count > 0 && e.NewItems[0] is Registro r && r.Tipo is "ok" or "aviso") MostrarToast(r.Texto);
        };
        _toastTimer.Tick += (_, _) => { _toastTimer.Stop(); Animar(Toast, OpacityProperty, 0, 220); AnimarTraslado(Toast, 16, 220); };
        ActualizarLed();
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
            int claro = 0; DwmSetWindowAttribute(hwnd, 20, ref claro, sizeof(int));          // modo claro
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

    /// <summary>Aplica el material (blur acrílico / Mica) y la opacidad elegidos en Opciones extras.</summary>
    public void AplicarMaterial()
    {
        if (_hwnd == IntPtr.Zero) return;
        // "claro" = transparente sin difuminar; cualquier otro valor = blur detrás de la ventana
        var acento = _c.Config.Fondo == "claro" ? PonerAcento(0, 0) : PonerAcento(4, 0x01F6F3F3);
        _sinAcrilico = !acento;
        RegistrarFondo(acento, 0);

        // 0 % = solo lo que hay detrás; 100 % = blanco sólido. Barra y tarjetas siguen al fondo.
        // El velo nunca llega a alfa 0: en una ventana por capas eso dejaría pasar los clics al escritorio.
        var o = _c.Config.OpacidadFondo / 100.0;
        Velo.Background = new SolidColorBrush(Color.FromArgb((byte)Math.Max(1, Math.Round(230 * o)), 0xF3, 0xF3, 0xF6));
        Manchas.Opacity = Math.Clamp(o * 0.9, 0, 0.9);
        Application.Current.Resources["Sup.Barra"] = new SolidColorBrush(Color.FromArgb((byte)Math.Round(30 + 166 * o), 0xFF, 0xFF, 0xFF));
        Application.Current.Resources["Sup.Tarjeta"] = new SolidColorBrush(Color.FromArgb((byte)Math.Round(70 + 162 * o), 0xFF, 0xFF, 0xFF));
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
        Logo.Source = Img("zorro-ryes.png");
        var avatar = Img("perfil-ryes.png");
        AvatarGrande.ImageSource = avatar;
        AvatarCabecera.ImageSource = avatar;
        var ico = Rutas.Img("ryes.ico");
        if (File.Exists(ico)) Icon = BitmapFrame.Create(new Uri(ico));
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
    private void IrInicioRegistros(object sender, RoutedEventArgs e) { _c.NoLeidos = 0; Ir("inicio"); }

    private void Mostrar(string tag, bool primera = false)
    {
        if (tag == _actual) return;
        _actual = tag;
        var sec = Secciones.First(s => s.tag == tag);
        if (!_vistas.TryGetValue(tag, out var vista)) _vistas[tag] = vista = _fabricas[tag]();

        Titulo.Text = sec.titulo;
        Bajada.Text = sec.bajada;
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
