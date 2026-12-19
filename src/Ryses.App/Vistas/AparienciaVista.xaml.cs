using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace Ryses.App.Vistas;

/// <summary>
/// Apariencia: fondo (oscuro tipo iPhone o claro), color de bordes y acentos, color de los negros y el blur.
/// El blur y la opacidad se aplican al instante; los colores piden reiniciar Ryses (los estilos los toman al abrir).
/// </summary>
public partial class AparienciaVista : UserControl
{
    private readonly Controlador _c = App.Ctl;
    // Lo que está aplicado ahora (lo que se leyó al abrir Ryses)
    private readonly string _apOriginal, _acentoOriginal, _oscuroOriginal;
    private bool _cargando = true;

    public AparienciaVista()
    {
        InitializeComponent();
        var cfg = _c.Config;
        _apOriginal = Tema.FondoOscuro ? "oscuro" : "claro";
        _acentoOriginal = Tema.AHex(Tema.Acento);
        _oscuroOriginal = Tema.AHex(Tema.Oscuro);

        foreach (var (nombre, hex) in Tema.Acentos) Acentos.Children.Add(Muestra(nombre, hex, "acento"));
        foreach (var (nombre, hex) in Tema.Oscuros) Oscuros.Children.Add(Muestra(nombre, hex, "oscuro"));

        (cfg.Apariencia == "claro" ? FondoClaro : FondoOscuro).IsChecked = true;
        HexAcento.Text = cfg.ColorAcento;
        HexOscuro.Text = cfg.ColorOscuro;
        CargarDegradado();
        _cargando = false;
        Refrescar();
        MostrarImagen();
    }

    // ------------------------------------------------------------------ Fondo degradado (Ryses Plus)

    private static readonly (string nombre, string colores)[] Degradados =
    {
        ("Ryses", "#E0313B,#3B0A2A,#0D0D0F"), ("Atardecer", "#FF8A3D,#E0313B,#3A0F3F"), ("Océano", "#3D8BFF,#0D1424,#2EBD7A"),
        ("Neón", "#9B5CFF,#FF4F9A,#3D8BFF"), ("Bosque", "#2EBD7A,#0F2A1E,#0D0D0F"), ("Oro", "#C8A24B,#3A2A0F,#0D0D0F"),
    };

    private void CargarDegradado()
    {
        foreach (var (nombre, colores) in Degradados)
        {
            var b = new Button { Style = (Style)FindResource("Boton.Texto"), ToolTip = nombre, Margin = new Thickness(0, 0, 8, 8), Padding = new Thickness(3) };
            b.Content = new Border { Width = 46, Height = 24, CornerRadius = new CornerRadius(6), Background = Pincel(colores) };
            b.Click += (_, _) => PonerDegradado(colores);
            DegradadosListos.Children.Add(b);
        }
        PonerDegradado(_c.Config.Degradado, guardar: false);
        PanelDegradado.Visibility = _c.Config.Fondo == "degradado" && _c.Plus.Activa ? Visibility.Visible : Visibility.Collapsed;
        _c.Config.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName == nameof(Config.Fondo))
                PanelDegradado.Visibility = _c.Config.Fondo == "degradado" && _c.Plus.Activa ? Visibility.Visible : Visibility.Collapsed;
        };
    }

    private static Brush Pincel(string colores)
    {
        var c = colores.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).Where(Tema.EsHex).Select(h => Tema.Hex(h)).ToList();
        if (c.Count == 0) return Brushes.Transparent;
        if (c.Count == 1) return new SolidColorBrush(c[0]);
        var g = new LinearGradientBrush { StartPoint = new Point(0, 0), EndPoint = new Point(1, 1) };
        for (var i = 0; i < c.Count; i++) g.GradientStops.Add(new GradientStop(c[i], i / (double)(c.Count - 1)));
        return g;
    }

    private bool _poniendoDegradado;
    private void PonerDegradado(string colores, bool guardar = true)
    {
        var c = colores.Split(',', StringSplitOptions.TrimEntries);
        _poniendoDegradado = true;
        Grad1.Text = c.Length > 0 ? c[0] : "";
        Grad2.Text = c.Length > 1 ? c[1] : "";
        Grad3.Text = c.Length > 2 ? c[2] : "";
        _poniendoDegradado = false;
        GuardarDegradado(guardar);
    }

    private void Grad_Changed(object sender, TextChangedEventArgs e) { if (!_poniendoDegradado && !_cargando) GuardarDegradado(true); }

    private void GuardarDegradado(bool guardar)
    {
        var lista = new[] { Grad1.Text, Grad2.Text, Grad3.Text }.Select(t => t.Trim()).Where(Tema.EsHex).ToList();
        if (lista.Count < 2) return;   // hacen falta al menos 2 colores válidos
        var texto = string.Join(",", lista.Select(h => h.ToUpperInvariant()));
        GradMuestra.Background = Pincel(texto);
        if (guardar && _c.Plus.Activa) _c.Config.Degradado = texto;
    }

    // ------------------------------------------------------------------ Fondo con imagen (Ryses Plus)

    private void VerPlus_Click(object sender, RoutedEventArgs e) => (Window.GetWindow(this) as MainWindow)?.Ir("plus");

    private void ElegirImagen_Click(object sender, RoutedEventArgs e)
    {
        if (!_c.Plus.Activa) return;
        var dlg = new Microsoft.Win32.OpenFileDialog
        {
            Title = "Elige una imagen para el fondo de Ryses",
            Filter = "Imágenes (PNG, WebP, JPG)|*.png;*.webp;*.jpg;*.jpeg|Todos los archivos|*.*",
        };
        if (dlg.ShowDialog() != true) return;
        try
        {
            // Se guarda una copia: si el original se mueve o se borra, el fondo sigue
            var carpeta = System.IO.Path.Combine(Almacen.Carpeta, "fondos");
            System.IO.Directory.CreateDirectory(carpeta);
            var destino = System.IO.Path.Combine(carpeta, "fondo-" + DateTime.Now.ToString("yyyyMMdd-HHmmss") + System.IO.Path.GetExtension(dlg.FileName).ToLowerInvariant());
            System.IO.File.Copy(dlg.FileName, destino, true);
            var anterior = _c.Config.ImagenFondo;
            _c.Config.ImagenFondo = destino;
            _c.Guardar();
            if (!string.IsNullOrEmpty(anterior) && anterior.StartsWith(carpeta, StringComparison.OrdinalIgnoreCase))
                try { System.IO.File.Delete(anterior); } catch { }
            MostrarImagen();
            _c.Anotar("Fondo con imagen aplicado", "ok");
        }
        catch (Exception ex) { _c.Anotar("No se pudo usar la imagen: " + ex.Message, "aviso"); }
    }

    private void QuitarImagen_Click(object sender, RoutedEventArgs e)
    {
        _c.Config.ImagenFondo = "";
        _c.Guardar();
        MostrarImagen();
    }

    private void MostrarImagen()
    {
        var ruta = _c.Config.ImagenFondo;
        var img = MainWindow.CargarImagen(ruta, 200);
        Miniatura.Source = img;
        SinImagen.Visibility = img == null ? Visibility.Visible : Visibility.Collapsed;
        NombreImagen.Text = img == null ? "Sin imagen" : "Imagen elegida";
    }

    private RadioButton Muestra(string nombre, string hex, string grupo)
    {
        var rb = new RadioButton
        {
            Style = (Style)FindResource("Muestra"),
            GroupName = grupo,
            Content = nombre,
            Tag = hex,
            Background = new SolidColorBrush(Tema.Hex(hex)),
            Foreground = new SolidColorBrush(Tema.Contraste(Tema.Hex(hex), Color.FromRgb(0x0D, 0x0D, 0x0F))),
            ToolTip = hex,
        };
        rb.Checked += (_, _) =>
        {
            if (_cargando) return;
            if (grupo == "acento") HexAcento.Text = hex; else HexOscuro.Text = hex;
        };
        return rb;
    }

    private void Fondo_Checked(object sender, RoutedEventArgs e)
    {
        if (_cargando) return;
        _c.Config.Apariencia = FondoClaro.IsChecked == true ? "claro" : "oscuro";
        Refrescar();
    }

    private void HexAcento_Changed(object sender, TextChangedEventArgs e)
    {
        if (_cargando || !Tema.EsHex(HexAcento.Text)) return;
        if (!_c.Plus.Activa && !Tema.EsDeLista(HexAcento.Text, true)) return;   // colores propios: Ryses Plus
        _c.Config.ColorAcento = HexAcento.Text.Trim().ToUpperInvariant();
        Refrescar();
    }

    private void HexOscuro_Changed(object sender, TextChangedEventArgs e)
    {
        if (_cargando || !Tema.EsHex(HexOscuro.Text)) return;
        if (!_c.Plus.Activa && !Tema.EsDeLista(HexOscuro.Text, false)) return;
        _c.Config.ColorOscuro = HexOscuro.Text.Trim().ToUpperInvariant();
        Refrescar();
    }

    private void Predeterminado_Click(object sender, RoutedEventArgs e)
    {
        FondoOscuro.IsChecked = true;
        HexAcento.Text = Tema.AcentoPredeterminado;
        HexOscuro.Text = Tema.OscuroPredeterminado;
    }

    private void Deshacer_Click(object sender, RoutedEventArgs e)
    {
        (_apOriginal == "claro" ? FondoClaro : FondoOscuro).IsChecked = true;
        HexAcento.Text = _acentoOriginal;
        HexOscuro.Text = _oscuroOriginal;
    }

    private void Aplicar_Click(object sender, RoutedEventArgs e)
    {
        _c.Guardar();
        App.Reiniciar();
    }

    /// <summary>Marca las muestras elegidas, pinta la vista previa y muestra el aviso si hay que reiniciar.</summary>
    private void Refrescar()
    {
        var cfg = _c.Config;
        var acento = Tema.Hex(cfg.ColorAcento, Tema.AcentoPredeterminado);
        var oscuro = Tema.Hex(cfg.ColorOscuro, Tema.OscuroPredeterminado);
        var modoOscuro = cfg.Apariencia != "claro";

        _cargando = true;
        foreach (RadioButton rb in Acentos.Children) rb.IsChecked = string.Equals((string)rb.Tag, cfg.ColorAcento, StringComparison.OrdinalIgnoreCase);
        foreach (RadioButton rb in Oscuros.Children) rb.IsChecked = string.Equals((string)rb.Tag, cfg.ColorOscuro, StringComparison.OrdinalIgnoreCase);
        _cargando = false;

        Brush B(Color c) => new SolidColorBrush(c);
        var texto = modoOscuro ? Color.FromRgb(0xF4, 0xF4, 0xF6) : (Tema.Luz(oscuro) < 0.2 ? oscuro : Color.FromRgb(0x1A, 0x1A, 0x1F));
        PrevFondo.Background = B(modoOscuro ? Color.FromArgb(0xE6, 0x1C, 0x1C, 0x21) : Color.FromArgb(0xE6, 0xF6, 0xF6, 0xF8));
        PrevFondo.BorderBrush = B(Tema.ConAlfa(acento, 0x59));
        PrevCirculo.Background = B(oscuro);
        PrevCirculo.BorderBrush = B(Tema.ConAlfa(acento, 0x8C));
        PrevIcono.Stroke = B(acento);
        PrevTitulo.Foreground = B(texto);
        PrevSub.Foreground = B(Tema.ConAlfa(texto, 0xA6));
        PrevSel.BorderBrush = B(acento);
        PrevSel.Background = B(Tema.ConAlfa(acento, 0x1A));
        PrevSelTexto.Foreground = B(texto);
        PrevBoton.Background = B(oscuro);
        PrevBoton.BorderBrush = B(acento);
        PrevBoton.BorderThickness = new Thickness(1);
        PrevBotonTexto.Foreground = B(Tema.Contraste(oscuro, Color.FromRgb(0x0D, 0x0D, 0x0F)) == Colors.White ? Tema.Aclarar(acento, 0.35) : acento);

        var cambio = cfg.Apariencia != _apOriginal
                     || !string.Equals(Tema.AHex(acento), _acentoOriginal, StringComparison.OrdinalIgnoreCase)
                     || !string.Equals(Tema.AHex(oscuro), _oscuroOriginal, StringComparison.OrdinalIgnoreCase);
        Pendiente.Visibility = cambio ? Visibility.Visible : Visibility.Collapsed;
    }
}
