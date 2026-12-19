using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Effects;
using System.Windows.Shapes;

namespace Ryses.App.Ventanas;

/// <summary>
/// Capa de edición encima de la imagen del iPhone: muestra los controles, se arrastran para moverlos,
/// la rueda o la esquina dorada cambian el tamaño y una tarjeta junto al control seleccionado muestra
/// sus propiedades (tecla, modo, posición, tamaño…). Las herramientas y los perfiles están en el panel lateral.
/// </summary>
public sealed class EditorMapeo : Window
{
    private PerfilMapeo _perfil;
    private readonly Canvas _lienzo = new() { ClipToBounds = true };
    private readonly Canvas _capaTarjeta = new() { ClipToBounds = true };
    private readonly Border _tarjeta;
    private readonly StackPanel _contenido = new();
    private IntPtr _hwnd;
    private Win32.RECT _ultimo;

    private object? _sel;                    // BotonMapeo, JoystickMapeo o CamaraMapeo
    private Action<string>? _espera;         // ranura esperando una tecla
    private Button? _ranuraEspera;
    private enum Arrastre { Nada, Mover, Tamano, Fin }
    private Arrastre _arr;
    private Point _desfase;

    private static readonly Brush Oro = Congelar(Tema.Acento);
    private static readonly Brush OroClaro = Congelar(Tema.AcentoClaro);
    private static readonly Brush NegroMarca = Congelar(Tema.ConAlfa(Tema.Oscuro, 0xE6));
    private static readonly Brush Negro = Congelar(Tema.Oscuro);
    private static readonly Brush Velo = Congelar(Color.FromArgb(0x47, 0x00, 0x00, 0x00));
    private static readonly Brush GrisTexto = Congelar(Tema.FondoOscuro ? Color.FromRgb(0xB4, 0xB4, 0xBC) : Color.FromRgb(0x5A, 0x5A, 0x63));
    private static readonly Brush TextoTarjeta = Congelar(Tema.Texto);
    private static readonly Brush FondoTarjeta = Congelar(Tema.FondoOscuro ? Color.FromArgb(0xF5, 0x16, 0x16, 0x1B) : Color.FromArgb(0xF7, 0xFB, 0xFB, 0xFC));

    public event Action? Cambio;
    public bool Modificado { get; private set; }
    public PerfilMapeo Perfil => _perfil;
    public IntPtr Hwnd => _hwnd;

    public EditorMapeo(PerfilMapeo perfil)
    {
        _perfil = perfil;
        Title = "Ryses · editor de controles";
        WindowStyle = WindowStyle.None;
        AllowsTransparency = true;
        Background = Brushes.Transparent;
        ShowInTaskbar = false;
        Topmost = false;
        ShowActivated = true;
        Focusable = true;
        ResizeMode = ResizeMode.NoResize;
        Width = 10; Height = 10;
        FontFamily = (FontFamily)Application.Current.FindResource("Fuente");
        UseLayoutRounding = true;

        _lienzo.Background = Velo;
        _lienzo.MouseLeftButtonDown += Lienzo_Abajo;
        _lienzo.MouseMove += Lienzo_Mover;
        _lienzo.MouseLeftButtonUp += Lienzo_Arriba;
        _lienzo.MouseRightButtonDown += Lienzo_Derecho;
        _lienzo.MouseWheel += Lienzo_Rueda;

        _tarjeta = new Border
        {
            Background = FondoTarjeta,
            BorderBrush = Oro,
            BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(14),
            Padding = new Thickness(16, 12, 16, 14),
            Width = 292,
            // Con muchas opciones (cámara) la tarjeta no cabe: se desplaza con la rueda
            Child = new ScrollViewer
            {
                Content = _contenido,
                VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
                HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled,
                PanningMode = PanningMode.VerticalOnly,
                Focusable = false,
                Padding = new Thickness(0, 0, 4, 0),
            },
            Visibility = Visibility.Collapsed,
            Effect = new DropShadowEffect { BlurRadius = 26, ShadowDepth = 4, Direction = 270, Opacity = 0.35, Color = Colors.Black },
        };
        TextElement.SetForeground(_tarjeta, TextoTarjeta);
        _capaTarjeta.Children.Add(_tarjeta);

        var raiz = new Grid();
        raiz.Children.Add(_lienzo);
        raiz.Children.Add(_capaTarjeta);
        Content = raiz;

        PreviewKeyDown += (_, e) => { if (ManejarTecla(e)) e.Handled = true; };
        SourceInitialized += (_, _) =>
        {
            _hwnd = new WindowInteropHelper(this).Handle;
            Win32.EstiloExtendido(_hwnd, Win32.WS_EX_TOOLWINDOW, 0);
        };
        Loaded += (_, _) =>
        {
            BeginAnimation(OpacityProperty, new DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(220)));
            Activate();
            Keyboard.Focus(this);
        };
        SizeChanged += (_, _) => Dibujar();
    }

    private static Brush Congelar(Color c) { var b = new SolidColorBrush(c); b.Freeze(); return b; }

    /// <summary>Cambia el perfil que se está editando (otro perfil, restablecer, importar…).</summary>
    public void Cargar(PerfilMapeo perfil)
    {
        _perfil = perfil;
        Modificado = false;
        Seleccionar(null);
        Cambio?.Invoke();
    }

    private void Tocado()
    {
        Modificado = true;
        Cambio?.Invoke();
    }

    // ------------------------------------------------------------------ Posición sobre la imagen

    public void Seguir(Win32.RECT imagen)
    {
        if (_hwnd == IntPtr.Zero || imagen.Ancho <= 0) return;
        if (imagen.Left == _ultimo.Left && imagen.Top == _ultimo.Top && imagen.Ancho == _ultimo.Ancho && imagen.Alto == _ultimo.Alto) return;
        _ultimo = imagen;
        Win32.SetWindowPos(_hwnd, Win32.HWND_TOPMOST, imagen.Left, imagen.Top, imagen.Ancho, imagen.Alto, Win32.SWP_NOACTIVATE);
    }

    private double W => Math.Max(1, _lienzo.ActualWidth);
    private double H => Math.Max(1, _lienzo.ActualHeight);
    private double Escala => Math.Clamp(Math.Max(W, H) / 1200.0, 0.6, 1.6);

    private double DiamBoton(BotonMapeo b) => Math.Max(24, b.Tamano * 1.1 * Escala);
    private double RadioJoy(JoystickMapeo j) => Math.Max(26, j.Radio * W * 2.2);
    private double DiamCam(CamaraMapeo c) => Math.Max(40, c.Zona * W);

    private Point Centro(object o) => o switch
    {
        BotonMapeo b => new Point(b.X * W, b.Y * H),
        JoystickMapeo j => new Point(j.Cx * W, j.Cy * H),
        CamaraMapeo c => new Point(c.Cx * W, c.Cy * H),
        _ => default,
    };

    private double Radio(object o) => o switch
    {
        BotonMapeo b => DiamBoton(b) / 2,
        JoystickMapeo j => RadioJoy(j),
        CamaraMapeo c => DiamCam(c) / 2,
        _ => 0,
    };

    // ------------------------------------------------------------------ Dibujo de los controles

    private void Dibujar()
    {
        _lienzo.Children.Clear();
        if (_perfil.Camara is { Activo: true } c)
        {
            var d = DiamCam(c);
            var g = new Grid { Width = d, Height = d, Tag = c, Cursor = Cursors.SizeAll, Opacity = c.Oculto ? 0.45 : 1 };
            g.Children.Add(new Ellipse { Fill = new SolidColorBrush(Tema.ConAlfa(Tema.Acento, 0x26)), Stroke = _sel == c ? OroClaro : Oro, StrokeThickness = _sel == c ? 2.6 : 1.4, StrokeDashArray = new DoubleCollection { 4, 3 } });
            var txt = new StackPanel { HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center, IsHitTestVisible = false };
            txt.Children.Add(new TextBlock { Text = _perfil.TeclaActivar, Foreground = OroClaro, FontSize = 12 * Escala, FontWeight = FontWeights.Bold, HorizontalAlignment = HorizontalAlignment.Center });
            txt.Children.Add(new TextBlock { Text = "cámara", Foreground = Congelar(Tema.SobreOscuro), Opacity = 0.75, FontSize = 9 * Escala, HorizontalAlignment = HorizontalAlignment.Center });
            g.Children.Add(txt);
            Poner(g, Centro(c), d);
        }
        if (_perfil.Joystick is { Activo: true } j)
        {
            var r = RadioJoy(j);
            var p = Centro(j);
            var g = new Grid { Width = r * 2, Height = r * 2, Tag = j, Cursor = Cursors.SizeAll, Opacity = j.Oculto ? 0.45 : 1 };
            g.Children.Add(new Ellipse { Fill = new SolidColorBrush(Color.FromArgb(0x33, 0x0D, 0x0D, 0x0F)), Stroke = _sel == j ? OroClaro : Oro, StrokeThickness = _sel == j ? 2.6 : 1.6 });
            g.Children.Add(new Ellipse { Width = 14 * Escala, Height = 14 * Escala, Fill = Oro, IsHitTestVisible = false });
            Poner(g, p, r * 2);
            foreach (var (tecla, v) in j.Teclas)
                if (v.Length >= 2)
                    Etiqueta(new Point(p.X + v[0] * (r + 14 * Escala), p.Y + v[1] * (r + 14 * Escala)), Corto(tecla), 24 * Escala, j, _sel == j, j.Oculto);
        }
        foreach (var b in _perfil.Botones)
        {
            var p = Centro(b);
            if (string.Equals(b.Modo, "swipe", StringComparison.OrdinalIgnoreCase))
            {
                var fin = new Point(b.X2 * W, b.Y2 * H);
                _lienzo.Children.Add(new Line { X1 = p.X, Y1 = p.Y, X2 = fin.X, Y2 = fin.Y, Stroke = Oro, StrokeThickness = 1.4, StrokeDashArray = new DoubleCollection { 3, 3 }, IsHitTestVisible = false });
                Poner(new Ellipse { Width = 14, Height = 14, Fill = Oro, Tag = ("fin", b), Cursor = Cursors.Hand, ToolTip = "Final del deslizamiento" }, fin, 14);
            }
            Etiqueta(p, string.IsNullOrEmpty(b.Tecla) ? "?" : b.TextoTecla, DiamBoton(b), b, _sel == b, b.Oculto);
        }
        if (_sel != null)
        {
            var p = Centro(_sel);
            var r = Radio(_sel);
            var asa = new Border
            {
                Width = 14, Height = 14, Background = Oro, BorderBrush = Negro, BorderThickness = new Thickness(2), CornerRadius = new CornerRadius(3),
                Tag = "tamano", Cursor = Cursors.SizeNWSE, ToolTip = "Arrastra para cambiar el tamaño",
            };
            Poner(asa, new Point(p.X + r * 0.7071, p.Y + r * 0.7071), 14);
        }
        ColocarTarjeta();
    }

    private void Poner(FrameworkElement e, Point centro, double d)
    {
        Canvas.SetLeft(e, centro.X - d / 2);
        Canvas.SetTop(e, centro.Y - d / 2);
        _lienzo.Children.Add(e);
    }

    private void Etiqueta(Point centro, string texto, double d, object tag, bool resaltado, bool oculto)
    {
        var g = new Grid { Width = d, Height = d, Tag = tag, Cursor = Cursors.SizeAll, Opacity = oculto ? 0.45 : 1 };
        g.Children.Add(new Ellipse { Fill = NegroMarca, Stroke = resaltado ? OroClaro : Oro, StrokeThickness = resaltado ? 3 : 1.5 });
        g.Children.Add(new TextBlock
        {
            Text = texto,
            Foreground = OroClaro,
            FontSize = Math.Max(9, d * (texto.Length > 2 ? 0.3 : 0.42)),
            FontWeight = FontWeights.SemiBold,
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center,
            IsHitTestVisible = false,
        });
        if (resaltado) g.Effect = new DropShadowEffect { BlurRadius = 16, ShadowDepth = 0, Color = Tema.AcentoClaro, Opacity = 0.9 };
        Poner(g, centro, d);
    }

    private static string Corto(string tecla) => new BotonMapeo { Tecla = tecla }.TextoTecla;

    // ------------------------------------------------------------------ Tarjeta de propiedades

    private void ColocarTarjeta()
    {
        if (_sel == null || _tarjeta.Visibility != Visibility.Visible) return;
        _tarjeta.MaxHeight = Math.Max(160, H - 16);
        _tarjeta.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
        var tw = _tarjeta.DesiredSize.Width;
        var th = _tarjeta.DesiredSize.Height;
        var c = Centro(_sel);
        var r = Radio(_sel) + 16;
        // A la derecha del control; si no cabe, a la izquierda. Siempre dentro de la imagen.
        var x = c.X + r + tw <= W - 8 ? c.X + r : c.X - r - tw;
        x = Math.Clamp(x, 8, Math.Max(8, W - tw - 8));
        var y = Math.Clamp(c.Y - th / 2, 8, Math.Max(8, H - th - 8));
        Canvas.SetLeft(_tarjeta, x);
        Canvas.SetTop(_tarjeta, y);
    }

    private void RehacerTarjeta()
    {
        _contenido.Children.Clear();
        _ranuraEspera = null;
        if (_sel == null) { _tarjeta.Visibility = Visibility.Collapsed; return; }
        var nueva = _tarjeta.Visibility != Visibility.Visible;
        _tarjeta.Visibility = Visibility.Visible;

        switch (_sel)
        {
            case BotonMapeo b:
                Cabecera(TituloModo(b.Modo));
                Seccion("Tecla");
                Fila("Tecla", Ranura(string.IsNullOrEmpty(b.Tecla) ? "Pulsa una tecla" : b.TextoTecla, t => b.Tecla = t,
                    "Con este control seleccionado, pulsa cualquier tecla para asignarla"));
                var ratones = new WrapPanel { Margin = new Thickness(0, 4, 0, 2) };
                foreach (var (k, n) in new[] { ("mouse_left", "Clic izq."), ("mouse_right", "Clic der."), ("mouse_middle", "Rueda"), ("mouse_x1", "Lateral 1"), ("mouse_x2", "Lateral 2"), ("wheel_up", "Rueda ↑"), ("wheel_down", "Rueda ↓") })
                    ratones.Children.Add(Chip(n, b.Tecla == k, () => { b.Tecla = k; Tocado(); RehacerTarjeta(); Dibujar(); }));
                _contenido.Children.Add(ratones);
                Seccion("Modo");
                var modos = new WrapPanel { Margin = new Thickness(0, 2, 0, 2) };
                foreach (var (clave, nombre) in new[] { ("tap", "Toque"), ("hold", "Mantener"), ("repeat", "Repetir"), ("swipe", "Deslizar") })
                    modos.Children.Add(Chip(nombre, (b.Modo ?? "tap").Equals(clave, StringComparison.OrdinalIgnoreCase), () => CambiarModo(b, clave)));
                _contenido.Children.Add(modos);
                if (b.Modo == "repeat") Fila("Cada (ms)", Numero(b.RepetirMs, v => b.RepetirMs = (int)Math.Clamp(v, 30, 5000), "0"));
                Seccion("Propiedades");
                Fila("Nombre", Caja(b.Etiqueta ?? "", t => b.Etiqueta = t));
                Fila("X", Numero(b.X * 100, v => b.X = Math.Clamp(v / 100, 0, 1)));
                Fila("Y", Numero(b.Y * 100, v => b.Y = Math.Clamp(v / 100, 0, 1)));
                Deslizador("Tamaño", 14, 120, b.Tamano, v => b.Tamano = v);
                Interruptor("Mostrar en pantalla", !b.Oculto, v => b.Oculto = !v);
                break;

            case JoystickMapeo j:
                Cabecera("D-pad (joystick)");
                Seccion("Teclas");
                foreach (var (nombre, dx, dy) in new[] { ("Arriba", 0, -1), ("Abajo", 0, 1), ("Izquierda", -1, 0), ("Derecha", 1, 0) })
                {
                    var actual = j.Teclas.FirstOrDefault(t => t.Value.Length >= 2 && Math.Abs(t.Value[0] - dx) < 0.01 && Math.Abs(t.Value[1] - dy) < 0.01).Key;
                    var dir = new[] { (double)dx, dy };
                    Fila(nombre, Ranura(actual == null ? "—" : Corto(actual), t =>
                    {
                        if (actual != null) j.Teclas.Remove(actual);
                        j.Teclas.Remove(t);
                        j.Teclas[t] = dir;
                    }, "Haz clic y pulsa la tecla para esta dirección"));
                }
                Fila("Caminar", Ranura(string.IsNullOrEmpty(j.TeclaCaminar) ? "—" : Corto(j.TeclaCaminar), t => j.TeclaCaminar = t,
                    "Mientras la mantienes, el personaje camina (el joystick se mueve menos)"));
                Deslizador("Al caminar", 0.2, 0.9, j.FactorCaminar, v => j.FactorCaminar = v);
                Interruptor("Última tecla gana (A + D)", j.UltimaGana, v => j.UltimaGana = v);
                Seccion("Propiedades");
                Fila("X", Numero(j.Cx * 100, v => j.Cx = Math.Clamp(v / 100, 0, 1)));
                Fila("Y", Numero(j.Cy * 100, v => j.Cy = Math.Clamp(v / 100, 0, 1)));
                Deslizador("Tamaño", 0.01, 0.15, j.Radio, v => j.Radio = v);
                Interruptor("Mostrar en pantalla", !j.Oculto, v => j.Oculto = !v);
                break;

            case CamaraMapeo c:
                Cabecera("Apuntar y disparar");
                Seccion("Teclas");
                Fila("Iniciar / detener", Ranura(_perfil.TeclaActivar, t => _perfil.TeclaActivar = t, "Haz clic y pulsa la tecla que activa el mapeador"));
                Fila("Liberar cursor", Ranura(c.TeclaMouseLibre, t => c.TeclaMouseLibre = t, "Haz clic y pulsa la tecla que suelta el mouse"));
                Interruptor("Liberar con 1 pulsada", c.MouseLibreAlternar, v => c.MouseLibreAlternar = v);
                Fila("Subir sensib.", Ranura(string.IsNullOrEmpty(c.TeclaSensMas) ? "—" : Corto(c.TeclaSensMas), t => c.TeclaSensMas = t, "Sube la sensibilidad un 5% en plena partida"));
                Fila("Bajar sensib.", Ranura(string.IsNullOrEmpty(c.TeclaSensMenos) ? "—" : Corto(c.TeclaSensMenos), t => c.TeclaSensMenos = t, "Baja la sensibilidad un 5% en plena partida"));
                Seccion("Mira (ADS)");
                Fila("Tecla mira", Ranura(string.IsNullOrEmpty(c.TeclaMira) ? "—" : Corto(c.TeclaMira), t => c.TeclaMira = t, "La tecla con la que apuntas; sigue tocando su botón en el juego"));
                var miraRaton = new WrapPanel { Margin = new Thickness(0, 4, 0, 2) };
                foreach (var (k, n) in new[] { ("mouse_right", "Clic der."), ("mouse_x1", "Lateral 1"), ("mouse_x2", "Lateral 2") })
                    miraRaton.Children.Add(Chip(n, c.TeclaMira == k, () => { c.TeclaMira = k; Tocado(); RehacerTarjeta(); }));
                foreach (var (k, n) in new[] { ("toggle", "Pulsar"), ("hold", "Mantener") })
                    miraRaton.Children.Add(Chip(n, (c.ModoMira ?? "toggle") == k, () => { c.ModoMira = k; Tocado(); RehacerTarjeta(); }));
                _contenido.Children.Add(miraRaton);
                Deslizador("Sensib. con mira", 0.2, 1.5, c.SensMira, v => c.SensMira = Math.Round(v, 2));
                Seccion("Propiedades");
                Fila("X", Numero(c.Cx * 100, v => c.Cx = Math.Clamp(v / 100, 0, 1)));
                Fila("Y", Numero(c.Cy * 100, v => c.Cy = Math.Clamp(v / 100, 0, 1)));
                Fila("Sensibilidad X", Numero(c.SensX, v => c.SensX = Math.Clamp(v, 0.05, 5)));
                Fila("Sensibilidad Y", Numero(c.SensY, v => c.SensY = Math.Clamp(v, 0.05, 5)));
                Fila("DPI del mouse", Numero(c.Dpi, v => c.Dpi = (int)Math.Clamp(v, 100, 32000), "0"));
                Deslizador(App.Ctl.Plus.Activa ? "Suavizado" : "Suavizado · Plus", 0, 100, c.Suavizado, v => c.Suavizado = (int)Math.Round(v));
                Deslizador("Zona", 0.05, 0.6, c.Zona, v => c.Zona = v);
                Seccion("Disparo");
                var disparo = _perfil.Botones.FirstOrDefault(x => x.Tecla == "mouse_left");
                Interruptor("Disparar con clic izquierdo", disparo != null, v =>
                {
                    var d = _perfil.Botones.FirstOrDefault(x => x.Tecla == "mouse_left");
                    if (v && d == null) _perfil.Botones.Add(new BotonMapeo { Tecla = "mouse_left", X = Math.Clamp(c.Cx - 0.01, 0, 1), Y = Math.Clamp(c.Cy + 0.1, 0, 1), Modo = "hold", Etiqueta = "Disparar" });
                    if (!v && d != null) _perfil.Botones.Remove(d);
                    RehacerTarjeta();
                });
                if (disparo != null)
                {
                    Interruptor("Apuntar mientras disparas", c.ApuntarDesdeDisparo, v => c.ApuntarDesdeDisparo = v);
                    Fila("Disparo X", Numero(disparo.X * 100, v => disparo.X = Math.Clamp(v / 100, 0, 1)));
                    Fila("Disparo Y", Numero(disparo.Y * 100, v => disparo.Y = Math.Clamp(v / 100, 0, 1)));
                }
                Interruptor("Mostrar en pantalla", !c.Oculto, v => c.Oculto = !v);
                break;
        }

        if (nueva)
        {
            _tarjeta.BeginAnimation(OpacityProperty, new DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(160)));
            var t = new TranslateTransform();
            _tarjeta.RenderTransform = t;
            t.BeginAnimation(TranslateTransform.YProperty, new DoubleAnimation(8, 0, TimeSpan.FromMilliseconds(220)) { EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut } });
        }
        ColocarTarjeta();
    }

    private static string TituloModo(string? modo) => (modo ?? "tap").ToLowerInvariant() switch
    {
        "hold" => "Mantener",
        "repeat" => "Toque repetido",
        "swipe" => "Deslizar",
        _ => "Toque",
    };

    private void Cabecera(string titulo)
    {
        var g = new Grid { Margin = new Thickness(0, 0, 0, 2) };
        g.Children.Add(new TextBlock { Text = titulo, FontSize = 15, FontWeight = FontWeights.Bold, Foreground = TextoTarjeta, VerticalAlignment = VerticalAlignment.Center });
        var acciones = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right };
        acciones.Children.Add(IconoBoton("I.Basura", "Borrar este control (Supr)", Borrar));
        acciones.Children.Add(IconoBoton("I.Cerrar", "Cerrar", () => Seleccionar(null)));
        g.Children.Add(acciones);
        _contenido.Children.Add(g);
    }

    private static Button IconoBoton(string icono, string ayuda, Action clic)
    {
        var b = new Button
        {
            Style = (Style)Application.Current.FindResource("Boton.Icono"),
            Width = 28, Height = 28, Margin = new Thickness(6, 0, 0, 0), Focusable = false, ToolTip = ayuda,
        };
        Ui.SetIco(b, (Geometry)Application.Current.FindResource(icono));
        b.Click += (_, _) => clic();
        return b;
    }

    private void Seccion(string t) => _contenido.Children.Add(new TextBlock
    {
        Text = t, Foreground = Oro, FontSize = 12, FontWeight = FontWeights.Bold, Margin = new Thickness(0, 10, 0, 4),
    });

    private void Fila(string etiqueta, FrameworkElement control)
    {
        var g = new Grid { Margin = new Thickness(0, 3, 0, 3) };
        g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(112) });
        g.ColumnDefinitions.Add(new ColumnDefinition());
        g.Children.Add(new TextBlock { Text = etiqueta, Foreground = GrisTexto, FontSize = 12.5, VerticalAlignment = VerticalAlignment.Center });
        Grid.SetColumn(control, 1);
        g.Children.Add(control);
        _contenido.Children.Add(g);
    }

    /// <summary>Casilla de tecla: al pulsarla espera la siguiente tecla.</summary>
    private Button Ranura(string texto, Action<string> poner, string ayuda)
    {
        var b = new Button
        {
            Content = texto,
            Style = (Style)Application.Current.FindResource("Boton.Sec"),
            Focusable = false, Padding = new Thickness(10, 5, 10, 5), FontSize = 12.5, Margin = new Thickness(0),
            HorizontalAlignment = HorizontalAlignment.Stretch, HorizontalContentAlignment = HorizontalAlignment.Left, ToolTip = ayuda,
        };
        b.Click += (_, _) =>
        {
            if (_ranuraEspera != null && _ranuraEspera != b) RehacerTarjeta();
            _espera = t => { poner(t); Tocado(); };
            _ranuraEspera = b;
            b.Content = "Pulsa una tecla…";
            b.Style = (Style)Application.Current.FindResource("Boton.Oro");
            Keyboard.Focus(this);
        };
        return b;
    }

    private static Button Chip(string texto, bool activo, Action clic)
    {
        var b = new Button
        {
            Content = texto,
            Style = (Style)Application.Current.FindResource(activo ? "Boton" : "Boton.Sec"),
            Focusable = false, Padding = new Thickness(10, 4, 10, 4), FontSize = 11.5, Margin = new Thickness(0, 0, 6, 6),
        };
        b.Click += (_, _) => clic();
        return b;
    }

    private TextBox Caja(string valor, Action<string> poner)
    {
        var t = new TextBox { Text = valor, Style = (Style)Application.Current.FindResource("Caja"), Padding = new Thickness(10, 5, 10, 5), MinWidth = 0, FontSize = 12.5 };
        void Aplicar()
        {
            if (t.Text == valor) return;
            valor = t.Text;
            poner(t.Text.Trim());
            Tocado();
            Dibujar();
        }
        t.LostKeyboardFocus += (_, _) => Aplicar();
        t.KeyDown += (_, e) => { if (e.Key == Key.Enter) { Aplicar(); Keyboard.Focus(this); e.Handled = true; } };
        return t;
    }

    private TextBox Numero(double valor, Action<double> poner, string formato = "0.##") =>
        Caja(valor.ToString(formato, CultureInfo.InvariantCulture), s =>
        {
            if (double.TryParse(s.Replace(',', '.'), NumberStyles.Float, CultureInfo.InvariantCulture, out var v)) poner(v);
        });

    private void Deslizador(string nombre, double min, double max, double valor, Action<double> poner)
    {
        var s = new Slider
        {
            Minimum = min, Maximum = max, Value = Math.Clamp(valor, min, max), Focusable = false,
            Style = (Style)Application.Current.FindResource("Deslizador"), VerticalAlignment = VerticalAlignment.Center,
        };
        s.ValueChanged += (_, e) => { poner(e.NewValue); Tocado(); Dibujar(); };
        Fila(nombre, s);
    }

    private void Interruptor(string texto, bool valor, Action<bool> poner)
    {
        var c = new CheckBox { Content = texto, IsChecked = valor, Style = (Style)Application.Current.FindResource("Interruptor"), Focusable = false, Margin = new Thickness(0, 8, 0, 0) };
        c.Click += (_, _) => { poner(c.IsChecked == true); Tocado(); Dibujar(); };
        _contenido.Children.Add(c);
    }

    // ------------------------------------------------------------------ Acciones (también desde el panel)

    private void Seleccionar(object? o)
    {
        _espera = null;
        _sel = o;
        RehacerTarjeta();
        Dibujar();
    }

    /// <summary>Agrega un control del tipo pedido y lo selecciona: tap, repeat, hold, swipe, dpad, apuntar, vista.</summary>
    public void Agregar(string tipo)
    {
        switch (tipo)
        {
            case "dpad":
                _perfil.Joystick ??= new JoystickMapeo { Cx = 0.14, Cy = 0.72, Radio = 0.04 };
                _perfil.Joystick.Activo = true;
                _perfil.Joystick.Oculto = false;
                if (_perfil.Joystick.Teclas.Count == 0)
                    _perfil.Joystick.Teclas = new() { ["W"] = new[] { 0d, -1 }, ["S"] = new[] { 0d, 1 }, ["A"] = new[] { -1d, 0 }, ["D"] = new[] { 1d, 0 } };
                Tocado();
                Seleccionar(_perfil.Joystick);
                return;
            case "apuntar":
            case "vista":
                _perfil.Camara ??= new CamaraMapeo();
                _perfil.Camara.Activo = true;
                _perfil.Camara.Oculto = false;
                if (tipo == "apuntar" && !_perfil.Botones.Any(b => b.Tecla == "mouse_left"))
                    _perfil.Botones.Add(new BotonMapeo { Tecla = "mouse_left", X = 0.8, Y = 0.7, Modo = "hold", Etiqueta = "Disparar" });
                Tocado();
                Seleccionar(_perfil.Camara);
                return;
        }
        var nuevo = new BotonMapeo { X = 0.5, Y = 0.5, Tamano = 30, Modo = tipo };
        if (tipo == "repeat") nuevo.RepetirMs = 120;
        if (tipo == "swipe") { nuevo.X2 = 0.58; nuevo.Y2 = 0.5; nuevo.DuracionMs = 160; }
        _perfil.Botones.Add(nuevo);
        Tocado();
        Seleccionar(nuevo);
    }

    private void AgregarEn(Point p)
    {
        var b = new BotonMapeo { X = Math.Clamp(p.X / W, 0.01, 0.99), Y = Math.Clamp(p.Y / H, 0.01, 0.99), Tamano = 30, Modo = "tap" };
        _perfil.Botones.Add(b);
        Tocado();
        Seleccionar(b);
    }

    public void Vaciar()
    {
        _perfil.Botones.Clear();
        if (_perfil.Joystick != null) _perfil.Joystick.Activo = false;
        if (_perfil.Camara != null) _perfil.Camara.Activo = false;
        Tocado();
        Seleccionar(null);
    }

    private void Borrar()
    {
        switch (_sel)
        {
            case BotonMapeo b: _perfil.Botones.Remove(b); break;
            case JoystickMapeo j: j.Activo = false; break;
            case CamaraMapeo c: c.Activo = false; break;
        }
        Tocado();
        Seleccionar(null);
    }

    private void CambiarModo(BotonMapeo b, string modo)
    {
        b.Modo = modo;
        if (modo == "repeat" && b.RepetirMs <= 0) b.RepetirMs = 120;
        if (modo == "swipe" && b.X2 == 0 && b.Y2 == 0) { b.X2 = Math.Clamp(b.X + 0.08, 0, 1); b.Y2 = b.Y; b.DuracionMs = Math.Max(b.DuracionMs, 160); }
        Tocado();
        RehacerTarjeta();
        Dibujar();
    }

    // ------------------------------------------------------------------ Teclado

    /// <summary>Teclas del editor. El panel lateral también las envía aquí.</summary>
    public bool ManejarTecla(KeyEventArgs e)
    {
        if (Keyboard.FocusedElement is TextBox && e.Key != Key.Escape) return false;
        var k = e.Key == Key.System ? e.SystemKey : e.Key;
        if (k == Key.Escape)
        {
            if (_espera != null) { _espera = null; RehacerTarjeta(); }
            else if (_sel != null) Seleccionar(null);
            Keyboard.Focus(this);
            return true;
        }
        if (k == Key.Delete && _sel != null && _espera == null) { Borrar(); return true; }
        var nombre = NombreTecla(k);
        if (nombre == null) return true;
        if (_espera != null)
        {
            var poner = _espera;
            _espera = null;
            poner(nombre);
        }
        else if (_sel is BotonMapeo b)
        {
            b.Tecla = nombre;
            Tocado();
        }
        else return true;
        RehacerTarjeta();
        Dibujar();
        return true;
    }

    /// <summary>Nombre de la tecla tal como lo reconoce el motor del mapeador.</summary>
    public static string? NombreTecla(Key k) => k switch
    {
        Key.None or Key.ImeProcessed or Key.DeadCharProcessed => null,
        >= Key.D0 and <= Key.D9 => ((int)(k - Key.D0)).ToString(),
        >= Key.NumPad0 and <= Key.NumPad9 => "Num" + (int)(k - Key.NumPad0),
        Key.LeftShift or Key.RightShift => "Shift",
        Key.LeftCtrl or Key.RightCtrl => "Ctrl",
        Key.LeftAlt or Key.RightAlt => "Alt",
        Key.Return => "Enter",
        Key.CapsLock => "CapsLock",
        _ => k.ToString(),
    };

    // ------------------------------------------------------------------ Mouse

    private object? Objetivo(object fuente)
    {
        var d = fuente as DependencyObject;
        while (d != null && d != _lienzo)
        {
            if (d is FrameworkElement { Tag: not null } fe) return fe.Tag;
            d = VisualTreeHelper.GetParent(d);
        }
        return null;
    }

    private void Lienzo_Abajo(object sender, MouseButtonEventArgs e)
    {
        Keyboard.Focus(this);
        var p = e.GetPosition(_lienzo);
        var t = Objetivo(e.OriginalSource);
        if (t == null)
        {
            if (e.ClickCount == 2) AgregarEn(p);
            else Seleccionar(null);
            return;
        }
        if (t is string s && s == "tamano") _arr = Arrastre.Tamano;
        else if (t is ValueTuple<string, BotonMapeo> fin) { if (!ReferenceEquals(_sel, fin.Item2)) Seleccionar(fin.Item2); _arr = Arrastre.Fin; }
        else
        {
            if (!ReferenceEquals(_sel, t)) Seleccionar(t);
            _arr = Arrastre.Mover;
            var c = Centro(t);
            _desfase = new Point(p.X - c.X, p.Y - c.Y);
        }
        _lienzo.CaptureMouse();
        e.Handled = true;
    }

    private void Lienzo_Mover(object sender, MouseEventArgs e)
    {
        if (_arr == Arrastre.Nada || _sel == null) return;
        var p = e.GetPosition(_lienzo);
        _tarjeta.Opacity = 0.2;   // mientras se arrastra, la tarjeta no tapa el juego
        switch (_arr)
        {
            case Arrastre.Mover:
                var nx = Math.Clamp((p.X - _desfase.X) / W, 0.005, 0.995);
                var ny = Math.Clamp((p.Y - _desfase.Y) / H, 0.005, 0.995);
                switch (_sel)
                {
                    case BotonMapeo b:
                        if (string.Equals(b.Modo, "swipe", StringComparison.OrdinalIgnoreCase))
                        {
                            b.X2 = Math.Clamp(b.X2 + nx - b.X, 0, 1);
                            b.Y2 = Math.Clamp(b.Y2 + ny - b.Y, 0, 1);
                        }
                        b.X = nx; b.Y = ny;
                        break;
                    case JoystickMapeo j: j.Cx = nx; j.Cy = ny; break;
                    case CamaraMapeo c: c.Cx = nx; c.Cy = ny; break;
                }
                break;
            case Arrastre.Fin when _sel is BotonMapeo bf:
                bf.X2 = Math.Clamp(p.X / W, 0, 1);
                bf.Y2 = Math.Clamp(p.Y / H, 0, 1);
                break;
            case Arrastre.Tamano:
                PonerRadio(_sel, Math.Max(8, (p - Centro(_sel)).Length));
                break;
        }
        Modificado = true;
        Dibujar();
    }

    private void Lienzo_Arriba(object sender, MouseButtonEventArgs e)
    {
        if (_arr == Arrastre.Nada) return;
        _arr = Arrastre.Nada;
        _lienzo.ReleaseMouseCapture();
        _tarjeta.Opacity = 1;
        Tocado();
        RehacerTarjeta();   // X, Y y tamaño nuevos en la tarjeta
    }

    private void Lienzo_Derecho(object sender, MouseButtonEventArgs e)
    {
        var t = Objetivo(e.OriginalSource);
        if (t is BotonMapeo or JoystickMapeo or CamaraMapeo) Seleccionar(t);
        e.Handled = true;
    }

    private void Lienzo_Rueda(object sender, MouseWheelEventArgs e)
    {
        var t = Objetivo(e.OriginalSource) ?? _sel;
        if (t is not (BotonMapeo or JoystickMapeo or CamaraMapeo)) return;
        if (!ReferenceEquals(_sel, t)) Seleccionar(t);
        PonerRadio(t, Radio(t) * (e.Delta > 0 ? 1.08 : 1 / 1.08));
        Tocado();
        RehacerTarjeta();
        Dibujar();
        e.Handled = true;
    }

    private void PonerRadio(object o, double r)
    {
        switch (o)
        {
            case BotonMapeo b: b.Tamano = Math.Clamp(r * 2 / (1.1 * Escala), 14, 120); break;
            case JoystickMapeo j: j.Radio = Math.Clamp(r / (W * 2.2), 0.01, 0.15); break;
            case CamaraMapeo c: c.Zona = Math.Clamp(r * 2 / W, 0.05, 0.6); break;
        }
    }
}
