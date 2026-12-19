using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;

namespace Ryses.App;

/// <summary>
/// Contador de FPS y ms que flota arriba a la izquierda en pantalla completa (cuando la barra lateral se aparta).
/// No recibe clics ni foco: el juego sigue igual debajo.
/// </summary>
public sealed class ContadorFlotante
{
    private Window? _v;
    private TextBlock? _fps, _ms;
    private IntPtr _hwnd;
    private Win32.RECT _monitor;

    private void Crear()
    {
        var oro = (Brush)Application.Current.FindResource("OroClaro");
        var claro = (Brush)Application.Current.FindResource("Sobre.Oscuro");
        var suave = (Brush)Application.Current.FindResource("Sobre.Oscuro.99");
        TextBlock Num(Brush b) => new() { Text = "—", FontSize = 15, FontWeight = FontWeights.Bold, Foreground = b, VerticalAlignment = VerticalAlignment.Center };
        TextBlock Uni(string t) => new() { Text = t, FontSize = 10, FontWeight = FontWeights.Bold, Foreground = suave, Margin = new Thickness(4, 2, 12, 0), VerticalAlignment = VerticalAlignment.Center };
        _fps = Num(oro); _ms = Num(claro);
        var fila = new StackPanel { Orientation = Orientation.Horizontal };
        fila.Children.Add(_fps); fila.Children.Add(Uni("FPS"));
        fila.Children.Add(_ms); fila.Children.Add(Uni("MS"));
        ((TextBlock)fila.Children[3]).Margin = new Thickness(4, 2, 0, 0);
        _v = new Window
        {
            WindowStyle = WindowStyle.None, AllowsTransparency = true, Background = Brushes.Transparent,
            Topmost = true, ShowInTaskbar = false, ShowActivated = false, Focusable = false, IsHitTestVisible = false,
            SizeToContent = SizeToContent.WidthAndHeight, ResizeMode = ResizeMode.NoResize, Left = -10000, Top = -10000,
            FontFamily = (FontFamily)Application.Current.FindResource("Fuente"),
            Content = new Border
            {
                Background = (Brush)Application.Current.FindResource("Sup.Oscura"),
                BorderBrush = (Brush)Application.Current.FindResource("Acento.59"),
                BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(8), Padding = new Thickness(10, 5, 10, 5),
                Opacity = 0.9, Child = fila,
            },
        };
        _v.SourceInitialized += (_, _) =>
        {
            _hwnd = new WindowInteropHelper(_v).Handle;
            Win32.EstiloExtendido(_hwnd, Win32.WS_EX_TRANSPARENT | Win32.WS_EX_TOOLWINDOW | Win32.WS_EX_NOACTIVATE | Win32.WS_EX_LAYERED, 0);
        };
    }

    public void Poner(string fps, string ms, bool fpsBajos, bool msAltos)
    {
        if (_fps == null || _ms == null) return;
        _fps.Text = fps; _ms.Text = ms;
        _fps.Foreground = (Brush)Application.Current.FindResource(fpsBajos ? "Error" : "OroClaro");
        _ms.Foreground = (Brush)Application.Current.FindResource(msAltos ? "Error" : "Sobre.Oscuro");
    }

    /// <summary>Lo muestra arriba a la izquierda del monitor donde está la imagen (en píxeles).</summary>
    public void Mostrar(Win32.RECT monitor)
    {
        if (_v == null) Crear();
        if (!_v!.IsVisible) _v.Show();
        if (_hwnd == IntPtr.Zero) return;
        if (_monitor.Left == monitor.Left && _monitor.Top == monitor.Top && _monitor.Right == monitor.Right) { Encima(); return; }
        _monitor = monitor;
        Win32.SetWindowPos(_hwnd, Win32.HWND_TOPMOST, monitor.Left + 14, monitor.Top + 14, 0, 0, Win32.SWP_NOSIZE | Win32.SWP_NOACTIVATE);
    }

    private void Encima() => Win32.SetWindowPos(_hwnd, Win32.HWND_TOPMOST, 0, 0, 0, 0, Win32.SWP_NOSIZE | Win32.SWP_NOMOVE | Win32.SWP_NOACTIVATE);

    public void Ocultar()
    {
        if (_v is { IsVisible: true }) _v.Hide();
        _monitor = default;
    }

    public void Cerrar() { _v?.Close(); _v = null; _hwnd = IntPtr.Zero; }
}
