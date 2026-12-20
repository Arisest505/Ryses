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

    private void Calidad_Checked(object sender, RoutedEventArgs e)
    {
        if (!IsLoaded || sender is not RadioButton { Tag: string t } || !int.TryParse(t, out var mbps) || mbps == _c.Config.CalidadVideo) return;
        if (_c.CambiarCalidadVideo(mbps)) return;
        // Sin Plus: vuelve a marcar la calidad que sigue activa
        foreach (var hijo in Calidades.Children)
            if (hijo is RadioButton { Tag: string otro } r && otro == _c.Config.CalidadVideo.ToString())
                r.IsChecked = true;
    }

    private void Olvidar_Click(object sender, RoutedEventArgs e)
    {
        _c.Config.VentanaVideoH = "";
        _c.Config.VentanaVideoV = "";
        _c.Guardar();
        _c.Anotar("La imagen volverá a abrirse en su posición automática", "ok");
    }

}
