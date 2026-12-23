using System.IO;
using System.Windows;
using System.Windows.Controls;

namespace Ryses.App.Vistas;

public partial class MapeadorVista : UserControl
{
    private readonly Controlador _c = App.Ctl;
    public MapeadorVista() => InitializeComponent();

    private void Recargar_Click(object sender, RoutedEventArgs e) => _c.CargarMapeador();
    private void Carpeta_Click(object sender, RoutedEventArgs e)
    {
        var c = Rutas.CarpetaMapeos(_c.EsIphone);
        if (_c.EsIphone && !Directory.Exists(c)) c = Rutas.CarpetaMapeadorIphone;
        if (Directory.Exists(c)) Controlador.Abrir(c); else _c.Anotar("Aún no hay carpeta de mapeos", "aviso");
    }

    private void Importar_Click(object sender, RoutedEventArgs e)
    {
        var dlg = new Microsoft.Win32.OpenFileDialog
        {
            Title = "Importar controles",
            Filter = "Configuraciones de controles (*.cfg;*.json)|*.cfg;*.json|BlueStacks (*.cfg)|*.cfg|Ryses (*.json)|*.json",
        };
        if (dlg.ShowDialog(Window.GetWindow(this)) != true) return;
        var nombre = _c.ImportarMapeo(dlg.FileName);
        if (nombre != null) Lista.SelectedItem = nombre;
    }

    private void Editar_Click(object sender, RoutedEventArgs e)
    {
        if (!_c.Juego.Abierta) { _c.Anotar("Abre primero la imagen del teléfono para editar los controles encima del juego", "aviso"); return; }
        _c.Juego.EditarMapeo();
    }

    private void Lista_Selected(object sender, SelectionChangedEventArgs e)
    {
        if (Lista.SelectedItem is not string nombre) return;
        if (!_c.PuedeCambiarMapeo(nombre)) { Lista.SelectedItem = _c.MapeoActual; return; }
        _c.Config.MapeadorPerfil = nombre;
        _c.Guardar();
        if (_c.Juego.Abierta) _c.Juego.RecargarPerfil();
    }
}
