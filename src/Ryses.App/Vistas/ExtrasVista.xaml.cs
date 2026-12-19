using System.Windows;
using System.Windows.Controls;

namespace Ryses.App.Vistas;

public partial class ExtrasVista : UserControl
{
    private readonly Controlador _c = App.Ctl;
    public ExtrasVista() => InitializeComponent();

    private void Guardar_Click(object sender, RoutedEventArgs e) => _c.Guardar();
    private void Registros_Click(object sender, RoutedEventArgs e) => _c.AbrirRegistros();
}
