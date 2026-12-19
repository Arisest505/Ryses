using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Shapes;

namespace Ryses.App.Ventanas;

/// <summary>
/// Capa transparente encima de la imagen del iPhone con las marcas del mapeador
/// (botones, joystick y zona de cámara). No recibe clics salvo cuando el mapeador está activo,
/// y entonces solo sirve para ocultar el cursor.
/// </summary>
public sealed class CapaMapeo : Window
{
    private readonly Canvas _lienzo = new();
    private IntPtr _hwnd;
    private Win32.RECT _ultimo;
    private PerfilMapeo? _perfil;
    private bool _activo;
    private bool _transparente = true;
    private readonly Border _aviso;
    private readonly TextBlock _avisoTexto;
    private readonly Border _marca;

    /// <summary>Muestra la marca Ryses en una esquina de la imagen (Ryses gratis).</summary>
    public bool ConMarca
    {
        get => _marca.Visibility == Visibility.Visible;
        set => _marca.Visibility = value ? Visibility.Visible : Visibility.Collapsed;
    }

    private static readonly Brush Oro = new SolidColorBrush(Tema.Acento);
    private static readonly Brush OroClaro = new SolidColorBrush(Tema.AcentoClaro);
    private static readonly Brush Fondo = new SolidColorBrush(Tema.ConAlfa(Tema.Oscuro, 0xB8));

    public CapaMapeo()
    {
        WindowStyle = WindowStyle.None;
        AllowsTransparency = true;
        Background = Brushes.Transparent;
        ShowInTaskbar = false;
        ShowActivated = false;
        Topmost = false;
        ResizeMode = ResizeMode.NoResize;
        Focusable = false;
        Width = 10; Height = 10;
        _aviso = new Border
        {
            Background = Fondo, BorderBrush = Oro, BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(10),
            Padding = new Thickness(14, 7, 14, 7), HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Top,
            Margin = new Thickness(0, 18, 0, 0), Opacity = 0, IsHitTestVisible = false,
            Child = _avisoTexto = new TextBlock { Foreground = OroClaro, FontSize = 13, FontWeight = FontWeights.SemiBold },
        };
        // Ryses gratis: marca pequeña abajo a la izquierda de la imagen (no recibe clics)
        _marca = new Border
        {
            Background = Fondo, BorderBrush = Oro, BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(6),
            Padding = new Thickness(8, 3, 8, 3), HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Bottom,
            Margin = new Thickness(12), Opacity = 0.7, IsHitTestVisible = false, Visibility = Visibility.Collapsed,
            Child = new TextBlock { Text = "RYSES", Foreground = OroClaro, FontSize = 11, FontWeight = FontWeights.Bold },
        };
        var raiz = new Grid();
        raiz.Children.Add(_lienzo);
        raiz.Children.Add(_aviso);
        raiz.Children.Add(_marca);
        Content = raiz;
        _lienzo.IsHitTestVisible = false;
        SourceInitialized += (_, _) =>
        {
            _hwnd = new WindowInteropHelper(this).Handle;
            Win32.EstiloExtendido(_hwnd, Win32.WS_EX_TOOLWINDOW | Win32.WS_EX_NOACTIVATE | Win32.WS_EX_TRANSPARENT | Win32.WS_EX_LAYERED, 0);
        };
    }

    public bool MostrarMarcas { get; set; } = true;
    public bool Vertical { get; set; }
    private double _visibilidad = 0.6;
    /// <summary>0.1 – 1: qué tan visibles son las marcas.</summary>
    public double Visibilidad
    {
        get => _visibilidad;
        set { _visibilidad = Math.Clamp(value, 0, 1); _lienzo.Opacity = _visibilidad; }
    }

    /// <summary>Muestra un aviso corto arriba de la imagen (sensibilidad, mira…) que se desvanece solo.</summary>
    public void Avisar(string texto)
    {
        _avisoTexto.Text = texto;
        // El aviso se ve completo aunque las marcas estén casi transparentes (su opacidad es aparte)
        var a = new System.Windows.Media.Animation.DoubleAnimationUsingKeyFrames();
        a.KeyFrames.Add(new System.Windows.Media.Animation.LinearDoubleKeyFrame(1, TimeSpan.FromMilliseconds(120)));
        a.KeyFrames.Add(new System.Windows.Media.Animation.LinearDoubleKeyFrame(1, TimeSpan.FromMilliseconds(1300)));
        a.KeyFrames.Add(new System.Windows.Media.Animation.LinearDoubleKeyFrame(0, TimeSpan.FromMilliseconds(1700)));
        _aviso.BeginAnimation(OpacityProperty, a);
    }

    /// <summary>Coloca la capa exactamente sobre la imagen (píxeles físicos).</summary>
    public void Seguir(Win32.RECT imagen, bool visible)
    {
        // Con "ver marcas" encendido se ven siempre (en vertical y en horizontal), para saber qué tecla está dónde
        var mostrar = visible && imagen.Ancho > 0 && (_activo || MostrarMarcas || ConMarca);
        if (!mostrar) { if (IsVisible) Hide(); return; }
        if (!IsVisible) Show();
        _lienzo.Visibility = _activo || MostrarMarcas ? Visibility.Visible : Visibility.Hidden;   // solo la marca si las teclas están ocultas
        if (imagen.Left == _ultimo.Left && imagen.Top == _ultimo.Top && imagen.Ancho == _ultimo.Ancho && imagen.Alto == _ultimo.Alto) return;
        _ultimo = imagen;
        Win32.SetWindowPos(_hwnd, Win32.HWND_TOPMOST, imagen.Left, imagen.Top, imagen.Ancho, imagen.Alto, Win32.SWP_NOACTIVATE);
        Dibujar();
    }

    public void Actualizar(PerfilMapeo? perfil, bool activo, bool libre)
    {
        _perfil = perfil;
        _activo = activo;
        _lienzo.Opacity = _visibilidad;
        // Activo y sin mouse libre: la capa toma el mouse solo para ocultar el cursor
        var transparente = !activo || libre;
        if (_hwnd != IntPtr.Zero && transparente != _transparente)
        {
            _transparente = transparente;
            if (transparente) Win32.EstiloExtendido(_hwnd, Win32.WS_EX_TRANSPARENT, 0);
            else Win32.EstiloExtendido(_hwnd, 0, Win32.WS_EX_TRANSPARENT);
        }
        Background = transparente ? Brushes.Transparent : new SolidColorBrush(Color.FromArgb(1, 0, 0, 0));
        Cursor = transparente ? null : Cursors.None;
        Dibujar();
    }

    private void Dibujar()
    {
        _lienzo.Children.Clear();
        if (_ultimo.Ancho <= 0) return;
        var dpi = VisualTreeHelper.GetDpi(this);
        double w = _ultimo.Ancho / dpi.DpiScaleX, h = _ultimo.Alto / dpi.DpiScaleY;
        _lienzo.Width = w; _lienzo.Height = h;
        var escala = Math.Clamp(Math.Max(w, h) / 1200.0, 0.4, 1.6);
        if (_perfil == null || _perfil.Vacio)
        {
            var aviso = new Border
            {
                Background = Fondo, BorderBrush = Oro, BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(10), Padding = new Thickness(12, 7, 12, 7),
                Child = new TextBlock
                {
                    Text = (Vertical ? "Sin controles en vertical" : "Sin controles en horizontal") + " · pulsa el lápiz de la barra para crearlos",
                    Foreground = OroClaro, FontSize = 11.5, TextWrapping = TextWrapping.Wrap, MaxWidth = Math.Max(160, w - 40),
                },
            };
            aviso.Measure(new Size(w, h));
            Canvas.SetLeft(aviso, (w - aviso.DesiredSize.Width) / 2); Canvas.SetTop(aviso, 14);
            _lienzo.Children.Add(aviso);
            return;
        }

        if (_perfil.Joystick is { Activo: true, Oculto: false } j)
        {
            var r = Math.Max(14, j.Radio * w * 2.2);
            Circulo(j.Cx * w, j.Cy * h, r * 2, Brushes.Transparent, Oro, 1.6, discontinuo: false);
            Circulo(j.Cx * w, j.Cy * h, 10 * escala, Oro, null, 0);
            foreach (var (tecla, v) in j.Teclas)
                if (v.Length >= 2) Etiqueta(j.Cx * w + v[0] * (r + 12 * escala), j.Cy * h + v[1] * (r + 12 * escala), tecla, 22 * escala);
        }
        if (_perfil.Camara is { Activo: true, Oculto: false } c)
        {
            var d = Math.Max(22, c.Zona * w);
            Circulo(c.Cx * w, c.Cy * h, d, Brushes.Transparent, OroClaro, 1.2, discontinuo: true);
            Cruz(c.Cx * w, c.Cy * h, 9 * escala);
        }
        foreach (var b in _perfil.Botones.Where(b => !b.Oculto))
            Etiqueta(b.X * w, b.Y * h, b.TextoTecla, Math.Max(14, b.Tamano * 1.1 * escala));
    }

    private void Circulo(double cx, double cy, double d, Brush relleno, Brush? borde, double grosor, bool discontinuo = false)
    {
        var e = new Ellipse { Width = d, Height = d, Fill = relleno, Stroke = borde, StrokeThickness = grosor };
        if (discontinuo) e.StrokeDashArray = new DoubleCollection { 4, 4 };
        Canvas.SetLeft(e, Math.Clamp(cx - d / 2, 0, Math.Max(0, _lienzo.Width - d)));
        Canvas.SetTop(e, Math.Clamp(cy - d / 2, 0, Math.Max(0, _lienzo.Height - d)));
        _lienzo.Children.Add(e);
    }

    private void Cruz(double cx, double cy, double l)
    {
        _lienzo.Children.Add(new Line { X1 = cx - l, Y1 = cy, X2 = cx + l, Y2 = cy, Stroke = OroClaro, StrokeThickness = 1.4 });
        _lienzo.Children.Add(new Line { X1 = cx, Y1 = cy - l, X2 = cx, Y2 = cy + l, Stroke = OroClaro, StrokeThickness = 1.4 });
    }

    private void Etiqueta(double cx, double cy, string texto, double d)
    {
        var g = new Grid { Width = d, Height = d };
        g.Children.Add(new Ellipse { Fill = Fondo, Stroke = Oro, StrokeThickness = 1.4 });
        g.Children.Add(new TextBlock
        {
            Text = texto,
            Foreground = OroClaro,
            FontSize = Math.Max(9, d * (texto.Length > 2 ? 0.3 : 0.42)),
            FontWeight = FontWeights.SemiBold,
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center,
        });
        Canvas.SetLeft(g, Math.Clamp(cx - d / 2, 0, Math.Max(0, _lienzo.Width - d)));
        Canvas.SetTop(g, Math.Clamp(cy - d / 2, 0, Math.Max(0, _lienzo.Height - d)));
        _lienzo.Children.Add(g);
    }
}
