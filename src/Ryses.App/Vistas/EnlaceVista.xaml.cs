using System.Windows;
using System.Windows.Controls;

namespace Ryses.App.Vistas;

public partial class EnlaceVista : UserControl
{
    private readonly Controlador _c = App.Ctl;
    public EnlaceVista() => InitializeComponent();

    private void Modo_Checked(object sender, RoutedEventArgs e)
    {
        if (IsLoaded && sender is RadioButton { Tag: string m } && m != _c.Config.VideoIphone) _c.CambiarModoIphone(m);
    }

    private void Pausa_Click(object sender, RoutedEventArgs e) => _ = _c.AlternarPausa();
    private void Reiniciar_Click(object sender, RoutedEventArgs e) => _ = _c.ReiniciarMotor();
}
