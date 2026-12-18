using System.Windows;
using System.Windows.Controls;

namespace Ryses.App.Vistas;

public partial class ExtrasVista : UserControl
{
    private readonly Controlador _c = App.Ctl;
    public ExtrasVista() => InitializeComponent();

    private void Guardar_Click(object sender, RoutedEventArgs e) => _c.Guardar();

    private void Copiar_Click(object sender, RoutedEventArgs e)
    {
        try { Clipboard.SetText(_c.ComandoIphone); _c.Anotar("Comando copiado al portapapeles", "ok"); }
        catch { _c.Anotar("No se pudo copiar el comando", "aviso"); }
    }
}
