using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media.Imaging;

namespace Ryses.App.Vistas;

public partial class InfoVista : UserControl
{
    public InfoVista()
    {
        InitializeComponent();
        var r = Rutas.Img("ryses-icono-512.png");
        if (File.Exists(r)) Zorro.Source = new BitmapImage(new Uri(r));
    }

    private void Link_Click(object sender, RoutedEventArgs e) => Controlador.Abrir((string)((Button)sender).Tag);
    private void Datos_Click(object sender, RoutedEventArgs e) { Directory.CreateDirectory(Almacen.Carpeta); Controlador.Abrir(Almacen.Carpeta); }
    private void Notice_Click(object sender, RoutedEventArgs e) => Controlador.Abrir(Path.Combine(Rutas.Raiz, "NOTICE.md"));
}
