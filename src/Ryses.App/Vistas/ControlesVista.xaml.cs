using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;

namespace Ryses.App.Vistas;

public partial class ControlesVista : UserControl
{
    private readonly Controlador _c = App.Ctl;
    private bool _abajo;
    private long _ultimo;

    public ControlesVista() => InitializeComponent();

    private (double x, double y) Normalizar(MouseEventArgs e)
    {
        var p = e.GetPosition(Panel);
        Canvas.SetLeft(Dedo, p.X - Dedo.Width / 2);
        Canvas.SetTop(Dedo, p.Y - Dedo.Height / 2);
        return (Math.Clamp(p.X / Panel.ActualWidth, 0, 1), Math.Clamp(p.Y / Panel.ActualHeight, 0, 1));
    }

    private void Panel_Down(object sender, MouseButtonEventArgs e)
    {
        _abajo = true;
        Panel.CaptureMouse();
        var (x, y) = Normalizar(e);
        _c.Toque(0, true, x, y);
        Dedo.BeginAnimation(OpacityProperty, new DoubleAnimation(1, TimeSpan.FromMilliseconds(90)));
        var st = (ScaleTransform)Dedo.RenderTransform;
        var a = new DoubleAnimation(0.6, 1, TimeSpan.FromMilliseconds(160)) { EasingFunction = new BackEase { EasingMode = EasingMode.EaseOut } };
        st.BeginAnimation(ScaleTransform.ScaleXProperty, a); st.BeginAnimation(ScaleTransform.ScaleYProperty, a);
    }

    private void Panel_Move(object sender, MouseEventArgs e)
    {
        if (!_abajo) return;
        // Máx. ~250 Hz: suficiente para el HID y sin saturar el puente
        var ahora = Environment.TickCount64;
        if (ahora - _ultimo < 4) return;
        _ultimo = ahora;
        var (x, y) = Normalizar(e);
        _c.Toque(0, true, x, y);
    }

    private void Panel_Up(object sender, MouseEventArgs e)
    {
        if (!_abajo) return;
        _abajo = false;
        Panel.ReleaseMouseCapture();
        var (x, y) = Normalizar(e);
        _c.Toque(0, false, x, y);
        Dedo.BeginAnimation(OpacityProperty, new DoubleAnimation(0, TimeSpan.FromMilliseconds(220)));
    }

    private void Boton_Click(object sender, RoutedEventArgs e) => _c.BotonTelefono((string)((Button)sender).Tag);
    private void Soltar_Click(object sender, RoutedEventArgs e) => _c.Iphone.Enviar("s");
}
