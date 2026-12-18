using System.ComponentModel;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Imaging;

namespace Ryses.App.Vistas;

public partial class InicioVista : UserControl
{
    private readonly Controlador _c = App.Ctl;

    public InicioVista()
    {
        InitializeComponent();
        var ruta = Rutas.Img("perfil-ryes.png");
        if (File.Exists(ruta)) Personaje.ImageSource = new BitmapImage(new Uri(ruta));
        Loaded += (_, _) => { _c.PropertyChanged += AlCambiar; Progreso(); Giro(); IconoPausa(); };
        Unloaded += (_, _) => _c.PropertyChanged -= AlCambiar;
    }

    private void AlCambiar(object? s, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(Controlador.Progreso)) Progreso();
        if (e.PropertyName == nameof(Controlador.Fase)) Giro();
        if (e.PropertyName == nameof(Controlador.Pausado)) IconoPausa();
    }

    private void Progreso()
    {
        var a = new DoubleAnimation(_c.Progreso / 100.0, TimeSpan.FromMilliseconds(500)) { EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut } };
        ((ScaleTransform)Barra.RenderTransform).BeginAnimation(ScaleTransform.ScaleXProperty, a);
    }

    /// <summary>El aro dorado gira mientras conecta y se detiene al conectar.</summary>
    private void Giro()
    {
        var rot = (RotateTransform)Aro.RenderTransform;
        if (_c.Fase == "conectando")
            rot.BeginAnimation(RotateTransform.AngleProperty, new DoubleAnimation(0, 360, TimeSpan.FromSeconds(2.4)) { RepeatBehavior = RepeatBehavior.Forever });
        else
            rot.BeginAnimation(RotateTransform.AngleProperty, new DoubleAnimation(0, TimeSpan.FromMilliseconds(500)) { EasingFunction = new CubicEase() });
    }

    private void Iniciar_Click(object sender, RoutedEventArgs e) => _c.Alternar();
    private void Pausa_Click(object sender, RoutedEventArgs e) => _ = _c.AlternarPausa();
    private void IconoPausa() => BtnPausa.SetValue(Ui.IcoProperty, FindResource(_c.Pausado ? "I.Play" : "I.Pausa"));
    private void Reintentar_Click(object sender, RoutedEventArgs e) => _ = _c.ReiniciarMotor();
    private void BotonTel_Click(object sender, RoutedEventArgs e) => _c.BotonTelefono((string)((Button)sender).Tag);
    private void Captura_Click(object sender, RoutedEventArgs e) => _c.Captura();
    private void Ir_Click(object sender, RoutedEventArgs e) => (Window.GetWindow(this) as MainWindow)?.Ir((string)((Button)sender).Tag);

    private void Capturas_Click(object sender, RoutedEventArgs e)
    {
        Directory.CreateDirectory(Almacen.CarpetaCapturas);
        Controlador.Abrir(Almacen.CarpetaCapturas);
    }

    private void Modo_Checked(object sender, RoutedEventArgs e)
    {
        if (IsLoaded && sender is RadioButton { Tag: string m } && m != _c.Config.VideoIphone) _c.CambiarModoIphone(m);
    }

    private void AbrirRegistros_Click(object sender, RoutedEventArgs e) => _c.AbrirRegistros();
    private void Limpiar_Click(object sender, RoutedEventArgs e) => _c.LimpiarRegistros();
    private void Zip_Click(object sender, RoutedEventArgs e)
    {
        try { Controlador.Abrir(Path.GetDirectoryName(_c.PrepararRegistrosParaEnviar())!); }
        catch (Exception ex) { _c.Anotar("No se pudo preparar el .zip: " + ex.Message, "aviso"); }
    }
}
