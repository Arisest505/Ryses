using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Animation;

namespace Ryses.App.Ventanas;

/// <summary>Barra flotante de controles pegada a la ventana con la imagen del iPhone.</summary>
public partial class BarraJuego : Window
{
    private readonly SesionJuego _s;
    private IntPtr _hwnd;
    private Win32.RECT _ultimo;
    private bool _ajustando;

    public BarraJuego(SesionJuego sesion)
    {
        _s = sesion;
        InitializeComponent();
        SourceInitialized += (_, _) =>
        {
            _hwnd = new WindowInteropHelper(this).Handle;
            Win32.EstiloExtendido(_hwnd, Win32.WS_EX_TOOLWINDOW | Win32.WS_EX_NOACTIVATE, 0);
        };
        Loaded += (_, _) =>
        {
            var t = (TranslateTransform)Marco.RenderTransform;
            t.BeginAnimation(TranslateTransform.XProperty, new DoubleAnimation(-14, 0, TimeSpan.FromMilliseconds(320)) { EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut } });
            BeginAnimation(OpacityProperty, new DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(260)));
        };
    }

    public IntPtr Hwnd => _hwnd;

    public void Estado(string latencia, string fps, bool mapeo, bool marcas, bool encima, bool conectado, bool editando = false, int opacidad = 60)
    {
        TxLatencia.Text = latencia;
        TxFps.Text = fps;
        BtnMapeo.IsChecked = mapeo;
        BtnMarcas.IsChecked = marcas;
        BtnEncima.IsChecked = encima;
        BtnEditar.IsChecked = editando;
        Deslizador.Visibility = marcas ? System.Windows.Visibility.Visible : System.Windows.Visibility.Collapsed;
        _ajustando = true;
        Deslizador.Value = opacidad;
        _ajustando = false;
        Led.Fill = (Brush)FindResource(conectado ? "Ok" : "Error");
    }

    /// <summary>Se pega al borde derecho de la ventana del iPhone (o por dentro si no cabe).</summary>
    public void Seguir(IntPtr juego, bool visible, bool izquierda = false)
    {
        if (!visible) { if (IsVisible) Hide(); return; }
        if (!IsVisible) Show();
        if (_hwnd == IntPtr.Zero || !Win32.GetWindowRect(juego, out var v)) return;
        if (v.Left == _ultimo.Left && v.Top == _ultimo.Top && v.Right == _ultimo.Right && v.Bottom == _ultimo.Bottom) return;
        _ultimo = v;
        Win32.GetWindowRect(_hwnd, out var yo);
        var mon = Win32.Monitor(juego, trabajo: false);
        int x = izquierda ? v.Left - yo.Ancho - 2 : v.Right + 2;
        int y = v.Top + Math.Max(0, (v.Alto - yo.Alto) / 2);
        if (izquierda)
        {
            if (x < mon.Left) x = v.Left + 2;                        // no cabe a la izquierda: por dentro
        }
        else if (x + yo.Ancho > mon.Right) x = v.Right - yo.Ancho - 6; // pantalla completa: por dentro
        y = Math.Clamp(y, mon.Top, Math.Max(mon.Top, mon.Bottom - yo.Alto));
        Win32.SetWindowPos(_hwnd, Win32.HWND_TOPMOST, x, y, 0, 0, Win32.SWP_NOSIZE | Win32.SWP_NOACTIVATE);
    }

    private void Mapeo_Click(object sender, RoutedEventArgs e) => _s.AlternarMapeo();
    private void Editar_Click(object sender, RoutedEventArgs e) => _s.AlternarEditor();
    private void Marcas_Click(object sender, RoutedEventArgs e)
    {
        _s.AlternarMarcas();
        Deslizador.Visibility = BtnMarcas.IsChecked == true ? System.Windows.Visibility.Visible : System.Windows.Visibility.Collapsed;
    }
    private void Marcas_Rueda(object sender, System.Windows.Input.MouseWheelEventArgs e) { _s.CambiarVisibilidad(e.Delta > 0 ? 1 : -1); e.Handled = true; }
    private void Deslizador_Valor(object sender, RoutedPropertyChangedEventArgs<double> e)
    {
        if (_ajustando) return;
        _s.CambiarVisibilidadAbs((int)e.NewValue);
    }
    private void Inicio_Click(object sender, RoutedEventArgs e) => _s.Boton("inicio");
    private void VolMas_Click(object sender, RoutedEventArgs e) => _s.Boton("vol_mas");
    private void VolMenos_Click(object sender, RoutedEventArgs e) => _s.Boton("vol_menos");
    private void Captura_Click(object sender, RoutedEventArgs e) => _s.Captura();
    private void Encima_Click(object sender, RoutedEventArgs e) => _s.AlternarEncima();
    private void Completa_Click(object sender, RoutedEventArgs e) => _s.PantallaCompleta();
    private void Reabrir_Click(object sender, RoutedEventArgs e) => _s.Reabrir();
    private void Cerrar_Click(object sender, RoutedEventArgs e) => _s.Cerrar();
}
