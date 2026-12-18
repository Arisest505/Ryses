using System.Windows;
using System.Windows.Controls;

namespace Ryses.App.Vistas;

public partial class VideoVista : UserControl
{
    private readonly Controlador _c = App.Ctl;
    public VideoVista() => InitializeComponent();

    private void Modo_Checked(object sender, RoutedEventArgs e)
    {
        if (IsLoaded && sender is RadioButton { Tag: string m } && m != _c.Config.VideoIphone) _c.CambiarModoIphone(m);
    }
}
