using System.Windows;
using System.Windows.Controls;
using Microsoft.Win32;

namespace Ryses.App.Vistas;

public partial class PerfilesVista : UserControl
{
    private readonly Controlador _c = App.Ctl;
    public PerfilesVista() => InitializeComponent();

    private void Nuevo_Click(object sender, RoutedEventArgs e) => _c.NuevoPerfil(Nombre.Text, false);
    private void Cero_Click(object sender, RoutedEventArgs e) => _c.NuevoPerfil(Nombre.Text, true);
    private void Duplicar_Click(object sender, RoutedEventArgs e) => _c.NuevoPerfil(_c.Perfil.Nombre + " copia", false);
    private void Restaurar_Click(object sender, RoutedEventArgs e) => _c.RestaurarOficiales();

    private void Eliminar_Click(object sender, RoutedEventArgs e)
    {
        if (_c.Perfiles.Count <= 1) { _c.Anotar("Debe quedar al menos un perfil", "aviso"); return; }
        if (Ventanas.Dialogo.Preguntar("Eliminar perfil", $"¿Eliminar el perfil «{_c.Perfil.Nombre}»? No se puede deshacer.", "Eliminar", "Cancelar", icono: "I.Deslizadores"))
            _c.EliminarPerfil(_c.Perfil);
    }

    private void Importar_Click(object sender, RoutedEventArgs e)
    {
        var d = new OpenFileDialog { Filter = "Perfiles (*.json;*.ini)|*.json;*.ini", Title = "Importar perfil" };
        if (d.ShowDialog() == true) _c.Importar(d.FileName);
    }

    private void Exportar_Click(object sender, RoutedEventArgs e)
    {
        var d = new SaveFileDialog { Filter = "Perfil de Ryses (*.json)|*.json", FileName = _c.Perfil.Nombre + ".json" };
        if (d.ShowDialog() != true) return;
        Almacen.ExportarPerfil(_c.Perfil, d.FileName);
        _c.Anotar("Perfil exportado: " + d.FileName, "ok");
    }
}
