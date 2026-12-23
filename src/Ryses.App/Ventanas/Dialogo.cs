using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Shapes;

namespace Ryses.App.Ventanas;

/// <summary>
/// Ventana de aviso o pregunta con el diseño de Ryses (tarjeta oscura con borde del acento).
/// Reemplaza a los cuadros de Windows. Puede mostrar una lista de puntos y una barra de progreso.
/// </summary>
public sealed class Dialogo : Window
{
    private readonly TextBlock _texto;
    private readonly StackPanel _botones;
    private readonly Border _pista, _relleno;
    private readonly TextBlock _estado;
    private readonly Button _si;
    private readonly Button? _no;
    private readonly Func<Dialogo, Task>? _accion;
    private bool _ocupado;

    private Dialogo(string titulo, string texto, IEnumerable<string>? puntos, string si, string? no, Geometry? icono, Func<Dialogo, Task>? accion)
    {
        _accion = accion;
        WindowStyle = WindowStyle.None;
        AllowsTransparency = true;
        Background = Brushes.Transparent;
        ResizeMode = ResizeMode.NoResize;
        ShowInTaskbar = false;
        SizeToContent = SizeToContent.Height;
        Width = 440;
        Title = "Ryses";
        FontFamily = Application.Current.MainWindow?.FontFamily ?? FontFamily;
        var principal = Application.Current.MainWindow;
        if (principal is { IsVisible: true } && principal != this) { Owner = principal; WindowStartupLocation = WindowStartupLocation.CenterOwner; }
        else WindowStartupLocation = WindowStartupLocation.CenterScreen;

        Brush R(string clave) => (Brush)Application.Current.FindResource(clave);

        var pila = new StackPanel();

        // Cabecera: icono en cuadro negro con el acento + título
        var cab = new DockPanel { LastChildFill = true };
        if (icono != null)
        {
            var cuadro = new Border
            {
                Width = 40, Height = 40, CornerRadius = new CornerRadius(12), Background = R("Negro"),
                BorderBrush = R("Borde.Oro"), BorderThickness = new Thickness(1), Margin = new Thickness(0, 0, 14, 0),
                Child = new Icono { Datos = icono, Trazo = R("Oro"), Tamano = 18, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center },
            };
            DockPanel.SetDock(cuadro, Dock.Left);
            cab.Children.Add(cuadro);
        }
        cab.Children.Add(new TextBlock
        {
            Text = titulo, FontSize = 17, FontWeight = FontWeights.Bold, Foreground = R("Sobre.Oscuro"),
            VerticalAlignment = VerticalAlignment.Center, TextWrapping = TextWrapping.Wrap,
        });
        pila.Children.Add(cab);

        _texto = new TextBlock { Text = texto, FontSize = 12.5, Foreground = R("Sobre.Oscuro.B3"), TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 14, 0, 0), LineHeight = 18 };
        pila.Children.Add(_texto);

        var lista = puntos?.Where(p => !string.IsNullOrWhiteSpace(p)).ToList();
        if (lista is { Count: > 0 })
        {
            var cajaPuntos = new StackPanel { Margin = new Thickness(0, 12, 0, 0) };
            foreach (var p in lista.Take(8))
            {
                var fila = new DockPanel { Margin = new Thickness(0, 3, 0, 3) };
                var punto = new Rectangle { Width = 6, Height = 6, Fill = R("Oro"), Margin = new Thickness(2, 6, 10, 0), VerticalAlignment = VerticalAlignment.Top };
                DockPanel.SetDock(punto, Dock.Left);
                fila.Children.Add(punto);
                fila.Children.Add(new TextBlock { Text = p, FontSize = 12, Foreground = R("Sobre.Oscuro"), TextWrapping = TextWrapping.Wrap });
                cajaPuntos.Children.Add(fila);
            }
            pila.Children.Add(new Border
            {
                Background = R("Acento.14"), BorderBrush = R("Acento.33"), BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(14), Padding = new Thickness(14, 8, 14, 8), Margin = new Thickness(0, 4, 0, 0), Child = cajaPuntos,
            });
        }

        // Progreso (oculto hasta que haga falta)
        _relleno = new Border { Background = R("Oro"), CornerRadius = new CornerRadius(3), HorizontalAlignment = HorizontalAlignment.Left, Width = 0 };
        _pista = new Border
        {
            Height = 6, CornerRadius = new CornerRadius(3), Background = R("Sobre.Oscuro.80"), Opacity = 0.9,
            Margin = new Thickness(0, 16, 0, 0), Visibility = Visibility.Collapsed, Child = _relleno,
        };
        _pista.Background = new SolidColorBrush(Color.FromArgb(0x26, 0xFF, 0xFF, 0xFF));
        pila.Children.Add(_pista);
        _estado = new TextBlock { FontSize = 11.5, Foreground = R("Sobre.Oscuro.B3"), Margin = new Thickness(0, 8, 0, 0), Visibility = Visibility.Collapsed, TextWrapping = TextWrapping.Wrap };
        pila.Children.Add(_estado);

        _botones = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(0, 20, 0, 0) };
        if (no != null)
        {
            _no = new Button { Content = no, Style = (Style)FindResource("Boton.Sec"), Margin = new Thickness(0, 0, 10, 0), IsCancel = true };
            _no.Click += (_, _) => { if (!_ocupado) { DialogResult = false; } };
            _botones.Children.Add(_no);
        }
        _si = new Button { Content = si, Style = (Style)FindResource("Boton.Oro"), IsDefault = true };
        _si.Click += async (_, _) => await AceptarAsync();
        _botones.Children.Add(_si);
        pila.Children.Add(_botones);

        var tarjeta = new Border
        {
            Background = R("Negro"), BorderBrush = R("Borde.Oro"), BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(22), Padding = new Thickness(24, 22, 24, 22), Margin = new Thickness(18),
            Child = pila,
            Effect = new System.Windows.Media.Effects.DropShadowEffect { BlurRadius = 28, ShadowDepth = 6, Opacity = 0.45, Color = Colors.Black },
        };
        tarjeta.MouseLeftButtonDown += (_, e) => { if (e.ButtonState == MouseButtonState.Pressed) try { DragMove(); } catch { } };
        Content = tarjeta;

        // Entrada suave
        Opacity = 0;
        Loaded += (_, _) =>
        {
            BeginAnimation(OpacityProperty, new DoubleAnimation(1, TimeSpan.FromMilliseconds(160)));
            var t = new TranslateTransform(0, 10);
            tarjeta.RenderTransform = t;
            t.BeginAnimation(TranslateTransform.YProperty, new DoubleAnimation(0, TimeSpan.FromMilliseconds(220)) { EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut } });
        };
        Closing += (_, e) => { if (_ocupado) e.Cancel = true; };
    }

    private async Task AceptarAsync()
    {
        if (_ocupado) return;
        if (_accion == null) { DialogResult = true; return; }
        _ocupado = true;
        _si.IsEnabled = false;
        if (_no != null) _no.IsEnabled = false;
        try
        {
            await _accion(this);
        }
        catch (Exception ex)
        {
            Estado("No se pudo completar: " + ex.Message);
            _si.Content = "Reintentar";
            _si.IsEnabled = true;
            if (_no != null) { _no.Content = "Cerrar"; _no.IsEnabled = true; }
            _ocupado = false;
            return;
        }
        _ocupado = false;
        if (IsVisible) DialogResult = true;
    }

    /// <summary>Muestra la barra de progreso (0–1) o una barra que avanza sola si valor es null.</summary>
    public void Progreso(double? valor, string texto)
    {
        _pista.Visibility = Visibility.Visible;
        Estado(texto);
        _pista.UpdateLayout();
        var ancho = Math.Max(0, _pista.ActualWidth);
        if (valor is { } v) { _relleno.BeginAnimation(WidthProperty, null); _relleno.Width = ancho * Math.Clamp(v, 0, 1); }
        else
            _relleno.BeginAnimation(WidthProperty, new DoubleAnimation(ancho * 0.15, ancho, TimeSpan.FromMilliseconds(900)) { AutoReverse = true, RepeatBehavior = RepeatBehavior.Forever });
    }

    /// <summary>Deja cerrar el cuadro aunque la acción siga (p. ej. cuando Ryses se cierra para instalar).</summary>
    public void Liberar() => _ocupado = false;

    public void Estado(string texto)
    {
        _estado.Text = texto;
        _estado.Visibility = string.IsNullOrEmpty(texto) ? Visibility.Collapsed : Visibility.Visible;
    }

    private static Geometry? Icono(string clave) => Application.Current.TryFindResource(clave) as Geometry;

    /// <summary>Pregunta Sí/No con el diseño de Ryses.</summary>
    public static bool Preguntar(string titulo, string texto, string si = "Sí", string no = "Cancelar", IEnumerable<string>? puntos = null, string icono = "I.Info") =>
        new Dialogo(titulo, texto, puntos, si, no, Icono(icono), null).ShowDialog() == true;

    /// <summary>Aviso con un solo botón.</summary>
    public static void Informar(string titulo, string texto, IEnumerable<string>? puntos = null, string boton = "Entendido", string icono = "I.Info") =>
        new Dialogo(titulo, texto, puntos, boton, null, Icono(icono), null).ShowDialog();

    /// <summary>Pregunta y, si acepta, ejecuta la acción dentro del mismo cuadro (con progreso).</summary>
    public static bool Ejecutar(string titulo, string texto, string si, string no, Func<Dialogo, Task> accion, IEnumerable<string>? puntos = null, string icono = "I.Info") =>
        new Dialogo(titulo, texto, puntos, si, no, Icono(icono), accion).ShowDialog() == true;
}
