using System.Windows;
using System.Windows.Controls;

namespace Ryses.App.Vistas;

public partial class VideoVista : UserControl
{
    private readonly Controlador _c = App.Ctl;
    public VideoVista() => InitializeComponent();

    private void Buffer_Checked(object sender, RoutedEventArgs e)
    {
        if (IsLoaded && sender is RadioButton { Tag: string t } && int.TryParse(t, out var ms) && ms != _c.Perfil.VideoBuffer)
            _c.Perfil.VideoBuffer = ms;
    }

    private void Olvidar_Click(object sender, RoutedEventArgs e)
    {
        _c.Config.VentanaVideoH = "";
        _c.Config.VentanaVideoV = "";
        _c.Guardar();
        _c.Anotar("La imagen volverá a abrirse en su posición automática", "ok");
    }

}
