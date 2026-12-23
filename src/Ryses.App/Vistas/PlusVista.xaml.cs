using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace Ryses.App.Vistas;

public partial class PlusVista : UserControl
{
    private readonly Controlador _c = App.Ctl;

    public sealed record Ventaja(Geometry Icono, string Titulo, string Estado, string Texto);

    public PlusVista()
    {
        InitializeComponent();
        ActualizarPlanes();
        _c.Plus.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName == nameof(Suscripcion.Activa)) ActualizarPlanes();
        };
        Clave.Text = _c.Config.Licencia;
        TxEquipo.Text = Suscripcion.CodigoEquipo;
        Geometry I(string k) => (Geometry)FindResource(k);
        Beneficios.ItemsSource = new[]
        {
            new Ventaja(I("I.Enlace"), "Imagen en alta calidad (Legacy)", "", "Unas 4 veces más datos por segundo que el modo Main: menos ruido cuando hay mucho movimiento. En iOS 17 a 26 es gratis."),
            new Ventaja(I("I.Monitor"), "Juega sin límite", "", "Gratis las sesiones duran 60 minutos y llevan la marca Ryses en una esquina; con Plus no."),
            new Ventaja(I("I.TecladoMouse"), "Perfiles de mapeo ilimitados", "", "Gratis usas 1 perfil de controles; con Plus creas, importas y cambias entre todos."),
            new Ventaja(I("I.Mira"), "Suavizado avanzado de cámara", "", "Ajusta el suavizado a tu gusto; gratis usa el suavizado básico fijo."),
            new Ventaja(I("I.Rayo"), "Versiones nuevas primero", "", "Cada versión nueva llega antes a Plus; la anterior pasa a todos cuando sale la siguiente."),
            new Ventaja(I("I.Velocimetro"), "Perfiles Gama Alta, Ligero y Máxima Calidad", "", "Modo juego: el motor de video va con prioridad alta para sostener los FPS."),
            new Ventaja(I("I.Imagen"), "Fondo con imagen", "", "Tu personaje o arte (PNG sin fondo) delante del blur, nítido."),
            new Ventaja(I("I.Pincel"), "Degradado y colores propios", "", "Fondo con hasta 3 colores y cualquier color de borde, no solo los de la lista."),
            new Ventaja(I("I.Corona"), "Apoyas a Ryses", "", "Tu suscripción paga el desarrollo de Android y nuevas funciones."),
        };
    }

    private void ActualizarPlanes() => Planes.Visibility = _c.Plus.Activa ? Visibility.Collapsed : Visibility.Visible;

    private void Activar_Click(object sender, RoutedEventArgs e)
    {
        var clave = Clave.Text.Trim();
        if (_c.Plus.Comprobar(clave))
        {
            _c.Config.Licencia = clave;
            _c.Guardar();
            _c.Anotar("Ryses Plus activado. ¡Gracias por apoyar Ryses!", "ok");
        }
        else _c.Anotar(_c.Plus.Mensaje, "aviso");
    }

    private void CopiarEquipo_Click(object sender, RoutedEventArgs e)
    {
        try { Clipboard.SetText(Suscripcion.CodigoEquipo); _c.Anotar("Código de esta PC copiado: " + Suscripcion.CodigoEquipo, "ok"); } catch { }
    }

    private void Pegar_Click(object sender, RoutedEventArgs e)
    {
        try { if (Clipboard.ContainsText()) Clave.Text = Clipboard.GetText().Trim(); } catch { }
    }

    private void Quitar_Click(object sender, RoutedEventArgs e)
    {
        _c.Config.Licencia = "";
        _c.Plus.Quitar();
        if (_c.Perfil.EsPlus && _c.Perfiles.FirstOrDefault(p => !p.EsPlus) is { } libre) _c.Perfil = libre;
        Clave.Text = "";
        _c.Guardar();
        _c.Anotar("Clave de Plus quitada de esta PC", "info");
    }
}
