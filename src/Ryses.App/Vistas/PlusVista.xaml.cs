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
        Clave.Text = _c.Config.Licencia;
        Geometry I(string k) => (Geometry)FindResource(k);
        Beneficios.ItemsSource = new[]
        {
            new Ventaja(I("I.Imagen"), "Fondo con imagen", "", "Pon tu personaje o arte favorito (PNG sin fondo) delante del blur, en Apariencia."),
            new Ventaja(I("I.Velocimetro"), "Perfiles de FPS altos", "  · pronto", "Modos Competitivo y Fluido 120/144 para monitores rápidos."),
            new Ventaja(I("I.Pincel"), "Temas y acentos exclusivos", "  · pronto", "Paletas y estilos extra para la app y la ventana del juego."),
            new Ventaja(I("I.Corona"), "Apoyas a Ryses", "", "Tu suscripción paga el desarrollo de Android y nuevas funciones."),
        };
    }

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

    private void Pegar_Click(object sender, RoutedEventArgs e)
    {
        try { if (Clipboard.ContainsText()) Clave.Text = Clipboard.GetText().Trim(); } catch { }
    }

    private void Quitar_Click(object sender, RoutedEventArgs e)
    {
        _c.Config.Licencia = "";
        _c.Plus.Quitar();
        Clave.Text = "";
        _c.Guardar();
        _c.Anotar("Clave de Plus quitada de esta PC", "info");
    }
}
