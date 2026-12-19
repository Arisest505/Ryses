using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Data;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Effects;
using System.Windows.Media.Imaging;

namespace Ryses.App.Ventanas;

/// <summary>
/// Panel lateral del editor de controles (junto a la ventana del iPhone): agregar controles,
/// perfiles (nuevo, renombrar, importar, exportar, eliminar), visibilidad, restablecer y guardar.
/// </summary>
public sealed class PanelMapeo : Window
{
    private readonly SesionJuego _s;
    private readonly Controlador _c;
    private readonly TextBlock _subtitulo = new();
    private readonly TextBlock _estado = new();
    private readonly ListBox _lista;
    private readonly TextBox _nombre;
    private readonly Grid _filaNombre = new();
    private readonly Button _btnEliminar, _btnGuardar;
    private IntPtr _hwnd;
    private Win32.RECT _ultimo;
    private int _ultimoOffset;
    private bool _cargando;
    private DateTime _confirmarEliminar;

    public const double Ancho = 344;
    public IntPtr Hwnd => _hwnd;

    public PanelMapeo(SesionJuego sesion, Controlador c)
    {
        _s = sesion;
        _c = c;
        Title = "Ryses · controles";
        WindowStyle = WindowStyle.None;
        AllowsTransparency = true;
        Background = Brushes.Transparent;
        ShowInTaskbar = false;
        ShowActivated = false;
        Topmost = false;
        ResizeMode = ResizeMode.NoResize;
        Width = Ancho; Height = 600;
        FontFamily = (FontFamily)Application.Current.FindResource("Fuente");
        UseLayoutRounding = true;
        DataContext = c;

        var pila = new StackPanel();

        // ---- Cabecera
        var cab = new Grid { Margin = new Thickness(0, 0, 0, 4) };
        var titulos = new StackPanel { Margin = new Thickness(42, 0, 0, 0) };
        var logoRyses = new Image
        {
            Source = new BitmapImage(new Uri(Rutas.Img("ryses-icono-512.png"))),
            Width = 34, Height = 34, Margin = new Thickness(0, 0, 0, 0),
            VerticalAlignment = VerticalAlignment.Top,
            HorizontalAlignment = HorizontalAlignment.Left,
        };
        cab.Children.Add(logoRyses);
        titulos.Children.Add(new TextBlock { Text = "Controles", FontSize = 22, FontWeight = FontWeights.Bold, Foreground = R<Brush>("Oro") });
        _subtitulo.FontSize = 12; _subtitulo.Foreground = R<Brush>("Gris"); _subtitulo.Margin = new Thickness(0, 2, 0, 0);
        titulos.Children.Add(_subtitulo);
        cab.Children.Add(titulos);
        var cerrar = new Button { Style = R<Style>("Boton.Icono"), Width = 32, Height = 32, HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Top, Focusable = false, ToolTip = "Cerrar el editor" };
        Ui.SetIco(cerrar, R<Geometry>("I.Cerrar"));
        cerrar.Click += (_, _) => _s.CerrarEditorPreguntando();
        cab.Children.Add(cerrar);
        pila.Children.Add(cab);

        // ---- Agregar controles
        pila.Children.Add(Etiqueta("AGREGAR CONTROLES", 12));
        var tiles = new UniformGrid { Columns = 3, Margin = new Thickness(0, 0, -8, 0) };
        foreach (var (tipo, nombre, icono) in new[]
        {
            ("tap", "Toque", "I.Toque"), ("repeat", "Toque repetido", "I.ToqueRep"), ("hold", "Mantener", "I.Mantener"),
            ("dpad", "D-pad", "I.Dpad"), ("apuntar", "Apuntar y disparar", "I.Mira"), ("vista", "Vista libre", "I.Ojo"),
            ("swipe", "Deslizar", "I.Deslizar"),
        })
        {
            var b = new Button { Content = nombre, Style = R<Style>("Boton.TileMini") };
            Ui.SetIco(b, R<Geometry>(icono));
            b.Click += (_, _) => _s.Editor?.Agregar(tipo);
            tiles.Children.Add(b);
        }
        pila.Children.Add(tiles);
        pila.Children.Add(new TextBlock
        {
            Text = "Arrastra los controles sobre el juego · rueda o esquina dorada para el tamaño · selecciona uno y pulsa una tecla para asignarla · doble clic en el juego agrega un toque · Supr lo borra.",
            TextWrapping = TextWrapping.Wrap, FontSize = 11.5, Foreground = R<Brush>("Gris"), Margin = new Thickness(0, 2, 0, 0),
        });

        // ---- Perfiles
        pila.Children.Add(Etiqueta("PERFIL DE CONTROLES", 16));
        _lista = new ListBox
        {
            Style = R<Style>("Lista"), ItemContainerStyle = R<Style>("Fila"), Height = 150,
        };
        _lista.SetBinding(ItemsControl.ItemsSourceProperty, new Binding(nameof(Controlador.PerfilesMapeador)));
        _lista.SelectionChanged += (_, _) =>
        {
            if (_cargando || _lista.SelectedItem is not string n) return;
            _s.ElegirPerfilEditor(n);
            Refrescar();
        };
        pila.Children.Add(_lista);

        _nombre = new TextBox { Style = R<Style>("Caja"), Padding = new Thickness(10, 6, 10, 6), FontSize = 12.5 };
        _nombre.KeyDown += (_, e) => { if (e.Key == Key.Enter) ConfirmarNombre(); if (e.Key == Key.Escape) OcultarNombre(); };
        _filaNombre.ColumnDefinitions.Add(new ColumnDefinition());
        _filaNombre.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        _filaNombre.Children.Add(_nombre);
        var ok = Boton("OK", "Boton.Oro", "I.Check", ConfirmarNombre);
        ok.Margin = new Thickness(8, 0, 0, 0);
        Grid.SetColumn(ok, 1);
        _filaNombre.Children.Add(ok);
        _filaNombre.Margin = new Thickness(0, 8, 0, 0);
        _filaNombre.Visibility = Visibility.Collapsed;
        pila.Children.Add(_filaNombre);

        var acciones = new UniformGrid { Columns = 2, Margin = new Thickness(0, 10, 0, 0) };
        acciones.Children.Add(Boton("Nuevo", "Boton.Sec", "I.Mas", () => MostrarNombre(true)));
        acciones.Children.Add(Boton("Renombrar", "Boton.Sec", "I.Lapiz", () => MostrarNombre(false)));
        acciones.Children.Add(Boton("Importar", "Boton.Sec", "I.Descarga", () => { _s.ImportarEnEditor(); Refrescar(); }));
        acciones.Children.Add(Boton("Exportar", "Boton.Sec", "I.Subir", () => _s.ExportarDesdeEditor()));
        pila.Children.Add(acciones);
        _btnEliminar = Boton("Eliminar perfil", "Boton.Oscuro", "I.Basura", Eliminar);
        _btnEliminar.HorizontalAlignment = HorizontalAlignment.Left;
        _btnEliminar.Margin = new Thickness(0, 2, 0, 0);
        pila.Children.Add(_btnEliminar);
        pila.Children.Add(new TextBlock
        {
            Text = "Importa tu configuración de BlueStacks (.cfg) o un perfil de Ryses (.json). Cada perfil guarda controles para horizontal y para vertical.",
            TextWrapping = TextWrapping.Wrap, FontSize = 11.5, Foreground = R<Brush>("Gris"), Margin = new Thickness(0, 8, 0, 0),
        });

        // ---- Visibilidad
        var vis = new Grid { Margin = new Thickness(0, 16, 0, 0) };
        vis.Children.Add(Etiqueta("VISIBILIDAD DE LAS TECLAS", 0));
        var pct = new TextBlock { FontWeight = FontWeights.Bold, FontSize = 12, Foreground = R<Brush>("Tinta"), HorizontalAlignment = HorizontalAlignment.Right };
        pct.SetBinding(TextBlock.TextProperty, new Binding("Config.OpacidadMarcas") { StringFormat = "{0} %" });
        vis.Children.Add(pct);
        pila.Children.Add(vis);
        var desl = new Slider { Style = R<Style>("Deslizador"), Minimum = 10, Maximum = 100, TickFrequency = 5, IsSnapToTickEnabled = true, Focusable = false };
        desl.SetBinding(RangeBase.ValueProperty, new Binding("Config.OpacidadMarcas") { Mode = BindingMode.TwoWay });
        pila.Children.Add(desl);

        var scroll = new ScrollViewer { VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Content = pila, Padding = new Thickness(0, 0, 6, 0) };

        // ---- Pie: restablecer / guardar
        _estado.FontSize = 11.5; _estado.Foreground = R<Brush>("Gris"); _estado.Margin = new Thickness(0, 0, 0, 8); _estado.TextWrapping = TextWrapping.Wrap;
        var pie = new StackPanel { Margin = new Thickness(0, 12, 0, 0) };
        pie.Children.Add(_estado);
        var botones = new UniformGrid { Columns = 2 };
        botones.Children.Add(Boton("Restablecer", "Boton.Sec", "I.Recargar", () => { _s.RestablecerEditor(); Refrescar(); }));
        _btnGuardar = Boton("Guardar", "Boton.Oro", "I.Guardar", () => { _s.GuardarEditor(); Refrescar(); });
        botones.Children.Add(_btnGuardar);
        pie.Children.Add(botones);

        var cuerpo = new DockPanel();
        DockPanel.SetDock(pie, Dock.Bottom);
        cuerpo.Children.Add(pie);
        cuerpo.Children.Add(scroll);

        Content = new Border
        {
            // Sigue al tema: cristal oscuro (texto claro) o claro (texto oscuro)
            Background = new SolidColorBrush(Tema.FondoOscuro ? Color.FromArgb(0xF5, 0x16, 0x16, 0x1B) : Color.FromArgb(0xF5, 0xF6, 0xF6, 0xF8)),
            BorderBrush = R<Brush>("Oro"),
            BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(18),
            Padding = new Thickness(18, 16, 12, 16),
            Margin = new Thickness(8),
            Child = cuerpo,
            Effect = new DropShadowEffect { BlurRadius = 24, ShadowDepth = 4, Direction = 270, Opacity = 0.3, Color = Colors.Black },
        };

        // Las teclas pulsadas con el panel activo también asignan teclas en el editor
        PreviewKeyDown += (_, e) =>
        {
            if (Keyboard.FocusedElement is TextBox) return;
            if (_s.Editor?.ManejarTecla(e) == true) e.Handled = true;
        };
        SourceInitialized += (_, _) =>
        {
            _hwnd = new WindowInteropHelper(this).Handle;
            Win32.EstiloExtendido(_hwnd, Win32.WS_EX_TOOLWINDOW, 0);
        };
        Loaded += (_, _) =>
        {
            var t = new TranslateTransform();
            ((Border)Content).RenderTransform = t;
            t.BeginAnimation(TranslateTransform.XProperty, new DoubleAnimation(24, 0, TimeSpan.FromMilliseconds(300)) { EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut } });
            BeginAnimation(OpacityProperty, new DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(220)));
            Refrescar();
        };
    }

    private static T R<T>(string clave) => (T)Application.Current.FindResource(clave);

    private static TextBlock Etiqueta(string t, double arriba) => new()
    {
        Text = t, Style = R<Style>("Txt.Etiqueta"), Margin = new Thickness(0, arriba, 0, 8),
    };

    private static Button Boton(string texto, string estilo, string icono, Action clic)
    {
        var b = new Button { Content = texto, Style = R<Style>(estilo), Focusable = false, Padding = new Thickness(12, 8, 12, 8), FontSize = 12.5, Margin = new Thickness(0, 0, 8, 8) };
        Ui.SetIco(b, R<Geometry>(icono));
        b.Click += (_, _) => clic();
        return b;
    }

    /// <summary>Se pega al borde derecho de la ventana del iPhone; si no hay sitio, va por dentro.</summary>
    public void Seguir(IntPtr juego, int offset = 0)
    {
        if (_acoplado) { _acoplado = false; Estilo(acoplado: false); _ultimo = default; }
        if (_hwnd == IntPtr.Zero || !Win32.GetWindowRect(juego, out var v)) return;
        if (v.Left == _ultimo.Left && v.Top == _ultimo.Top && v.Right == _ultimo.Right && v.Bottom == _ultimo.Bottom && offset == _ultimoOffset) return;
        _ultimo = v;
        _ultimoOffset = offset;
        var dpi = VisualTreeHelper.GetDpi(this);
        var mon = Win32.Monitor(juego, trabajo: true);
        var anchoPx = (int)Math.Round(Ancho * dpi.DpiScaleX);
        var altoPx = Math.Min(Math.Max(v.Alto, (int)(640 * dpi.DpiScaleY)), mon.Alto);
        int x = v.Right + 2 + offset;   // después de la barra lateral
        if (x + anchoPx > mon.Right) x = v.Right - anchoPx - 4;   // pantalla completa: por dentro
        var y = Math.Clamp(v.Top, mon.Top, Math.Max(mon.Top, mon.Bottom - altoPx));
        Win32.SetWindowPos(_hwnd, Win32.HWND_TOPMOST, x, y, anchoPx, altoPx, Win32.SWP_NOACTIVATE);
    }

    public int AnchoPx => (int)Math.Round(Ancho * VisualTreeHelper.GetDpi(this).DpiScaleX);

    /// <summary>
    /// Panel acoplado: ocupa el hueco que la imagen le dejó entre ella y la barra lateral,
    /// de arriba abajo, sin tapar la imagen.
    /// </summary>
    public void Acoplar(Win32.RECT video, int anchoPx)
    {
        if (_hwnd == IntPtr.Zero || anchoPx <= 0) return;
        if (!_acoplado) { _acoplado = true; Estilo(acoplado: true); }
        if (video.Left == _ultimo.Left && video.Top == _ultimo.Top && video.Right == _ultimo.Right && video.Bottom == _ultimo.Bottom && anchoPx == _ultimoOffset) return;
        _ultimo = video;
        _ultimoOffset = anchoPx;
        Win32.SetWindowPos(_hwnd, Win32.HWND_TOPMOST, video.Right, video.Top, anchoPx, Math.Max(1, video.Alto), Win32.SWP_NOACTIVATE);
    }

    private bool _acoplado;

    /// <summary>Acoplado: recto y sin margen, unido a la imagen y a la barra. Flotante: tarjeta con sombra.</summary>
    private void Estilo(bool acoplado)
    {
        if (Content is not Border b) return;
        b.Margin = acoplado ? new Thickness(0) : new Thickness(8);
        b.CornerRadius = acoplado ? new CornerRadius(0) : new CornerRadius(18);
        b.BorderThickness = acoplado ? new Thickness(0, 1, 0, 1) : new Thickness(1);
        b.Effect = acoplado ? null : new DropShadowEffect { BlurRadius = 24, ShadowDepth = 4, Direction = 270, Opacity = 0.3, Color = Colors.Black };
    }

    /// <summary>Coloca el video y el panel uno al lado del otro, aunque la ventana del video sea pequeña.</summary>
    public void ColocarAlLado(IntPtr juego, int offset = 0)
    {
        if (_hwnd == IntPtr.Zero || !Win32.GetWindowRect(juego, out var v)) return;
        var mon = Win32.Monitor(juego, trabajo: true);
        var dpi = VisualTreeHelper.GetDpi(this);
        var anchoPx = (int)Math.Round(Ancho * dpi.DpiScaleX);
        int x = v.Right + 2 + offset;
        if (x + anchoPx > mon.Right)
        {
            var nuevoX = mon.Right - anchoPx - 6 - offset - v.Ancho;
            if (nuevoX >= mon.Left)
            {
                Win32.SetWindowPos(juego, IntPtr.Zero, nuevoX, v.Top, v.Ancho, v.Alto,
                    Win32.SWP_NOSIZE | Win32.SWP_NOACTIVATE);
                v.Left = nuevoX; v.Right = nuevoX + v.Ancho; x = v.Right + 2 + offset;
            }
            else x = v.Right - anchoPx - 4;
        }
        var altoPx = Math.Min(Math.Max(v.Alto, (int)(640 * dpi.DpiScaleY)), mon.Alto);
        var y = Math.Clamp(v.Top, mon.Top, Math.Max(mon.Top, mon.Bottom - altoPx));
        Win32.SetWindowPos(_hwnd, Win32.HWND_TOPMOST, x, y, anchoPx, altoPx, Win32.SWP_NOACTIVATE);
        _ultimo = v;
    }

    /// <summary>Actualiza nombre del perfil, orientación y estado de guardado.</summary>
    public void Refrescar()
    {
        _cargando = true;
        _lista.SelectedItem = _c.Config.MapeadorPerfilIphone;
        _cargando = false;
        var nombre = string.IsNullOrEmpty(_c.Config.MapeadorPerfilIphone) ? "Sin perfil" : _c.Config.MapeadorPerfilIphone;
        _subtitulo.Text = $"{nombre} · {(_s.Vertical ? "vertical" : "horizontal")}";
        var mod = _s.Editor?.Modificado == true;
        _estado.Text = mod ? "Hay cambios sin guardar." : "Todo guardado.";
        _btnGuardar.Opacity = mod ? 1 : 0.7;
    }

    private bool _nuevo;
    private void MostrarNombre(bool nuevo)
    {
        _nuevo = nuevo;
        _nombre.Text = nuevo ? "" : _c.Config.MapeadorPerfilIphone;
        _filaNombre.Visibility = Visibility.Visible;
        Activate();
        _nombre.Focus();
        _nombre.SelectAll();
    }

    private void OcultarNombre()
    {
        _filaNombre.Visibility = Visibility.Collapsed;
        if (_s.Editor != null) _s.Editor.Activate();
    }

    private void ConfirmarNombre()
    {
        var n = _nombre.Text.Trim();
        if (n.Length == 0) { OcultarNombre(); return; }
        if (_nuevo) _s.NuevoPerfilEditor(n); else _s.RenombrarPerfilEditor(n);
        OcultarNombre();
        Refrescar();
    }

    private void Eliminar()
    {
        if (DateTime.Now - _confirmarEliminar > TimeSpan.FromSeconds(4))
        {
            _confirmarEliminar = DateTime.Now;
            _btnEliminar.Content = "¿Seguro? Pulsa otra vez";
            var t = new System.Windows.Threading.DispatcherTimer { Interval = TimeSpan.FromSeconds(4) };
            t.Tick += (_, _) => { t.Stop(); _btnEliminar.Content = "Eliminar perfil"; };
            t.Start();
            return;
        }
        _confirmarEliminar = default;
        _btnEliminar.Content = "Eliminar perfil";
        _s.EliminarPerfilEditor();
        Refrescar();
    }
}
