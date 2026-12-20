using System.Windows;
using System.Windows.Controls;

namespace Ryses.App.Vistas;

public partial class EnlaceVista : UserControl
{
    private readonly Controlador _c = App.Ctl;
    public EnlaceVista() => InitializeComponent();

    private void Modo_Checked(object sender, RoutedEventArgs e)
    {
        if (!IsLoaded || sender is not RadioButton { Tag: string m } rb || m == _c.Config.VideoIphone || _c.CambiarModoIphone(m)) return;
        // Sin Plus: vuelve a marcar el modo que sigue activo
        if (rb.Parent is Panel panel)
            foreach (var hijo in panel.Children)
                if (hijo is RadioButton { Tag: string otro } r && otro == _c.Config.VideoIphone) r.IsChecked = true;
    }

    private void PrepararLegacy_Click(object sender, RoutedEventArgs e) => _ = _c.PrepararLegacyAsync();
    private void QuitarLegacy_Click(object sender, RoutedEventArgs e) => _ = _c.PrepararLegacyAsync(quitar: true);
    private void RestaurarApple_Click(object sender, RoutedEventArgs e) => _ = _c.RestaurarAppleAsync();

    private void Pausa_Click(object sender, RoutedEventArgs e) => _ = _c.AlternarPausa();
    private void Reiniciar_Click(object sender, RoutedEventArgs e) => _ = _c.ReiniciarMotor();
}
