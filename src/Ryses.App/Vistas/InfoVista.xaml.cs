using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media.Imaging;

namespace Ryses.App.Vistas;

public partial class InfoVista : UserControl
{
    private readonly Controlador _c = App.Ctl;
    private Actualizacion? _info;
    private bool _instalando;
    private bool _comprobado;

    public InfoVista()
    {
        InitializeComponent();
        var r = Rutas.Img("ryses-icono-512.png");
        if (File.Exists(r)) Zorro.Source = new BitmapImage(new Uri(r));
        Loaded += (_, _) => { if (!_comprobado) { _comprobado = true; _ = ComprobarVersionAsync(); } };
    }

    private void Datos_Click(object sender, RoutedEventArgs e) { Directory.CreateDirectory(Almacen.Carpeta); Controlador.Abrir(Almacen.Carpeta); }
    private void Notice_Click(object sender, RoutedEventArgs e) => Controlador.Abrir(Path.Combine(Rutas.Raiz, "NOTICE.md"));

    // ---------------------------------------------------------------- Actualizaciones

    private async Task ComprobarVersionAsync()
    {
        BotonBuscar.IsEnabled = false;
        EstadoActualizacion.Text = "Comprobando actualizaciones…";
        _info = await Actualizador.BuscarAsync(_c.VersionCorta, _c.Plus.Activa);
        BotonBuscar.IsEnabled = true;
        EstadoActualizacion.Text = _info.Mensaje;
        var puede = _info.Hay && (_info.Paquete.Length > 0 || !string.IsNullOrWhiteSpace(_info.Descarga));
        BotonInstalar.Visibility = puede ? Visibility.Visible : Visibility.Collapsed;
        BotonInstalar.IsEnabled = puede;
        _c.Anotar(_info.Mensaje, _info.Hay ? "aviso" : "info");
    }

    private async void Buscar_Click(object sender, RoutedEventArgs e) => await ComprobarVersionAsync();

    private async void Instalar_Click(object sender, RoutedEventArgs e)
    {
        if (_info == null || _instalando) return;
        var acepta = MessageBox.Show(
            _info.Paquete.Length > 0
                ? $"Se descargará {_info.Remota}.\n\n{_info.Titulo}\n\nRyses se cerrará unos segundos, instalará la versión nueva y volverá a abrirse. Tus perfiles y ajustes se conservan.\n\n¿Actualizar ahora?"
                : $"Se descargará {_info.Remota}.\n\n{_info.Titulo}\n\n¿Deseas descargar e instalar el actualizador?",
            "Ryses · Actualización", MessageBoxButton.YesNo, MessageBoxImage.Question);
        if (acepta != MessageBoxResult.Yes) return;

        _instalando = true;
        BotonInstalar.IsEnabled = false;
        BotonBuscar.IsEnabled = false;
        ProgresoDescarga.Visibility = Visibility.Visible;
        var progreso = new Progress<double>(v => ProgresoDescarga.Value = v);
        try
        {
            if (_info.Paquete.Length > 0)
            {
                var carpeta = await Actualizador.PrepararPaqueteAsync(_info, progreso);
                EstadoActualizacion.Text = "Instalando… Ryses se volverá a abrir en unos segundos.";
                _c.Anotar("Actualización " + _info.Remota + " lista: Ryses se reinicia para instalarla", "ok");
                Actualizador.InstalarAlCerrar(carpeta);
                Application.Current.Shutdown();
                return;
            }
            var archivo = await Actualizador.DescargarAsync(_info, progreso);
            EstadoActualizacion.Text = "Descarga terminada. Se abrirá el instalador.";
            _c.Anotar("Actualización descargada: " + Path.GetFileName(archivo), "ok");
            Controlador.Abrir(archivo);
        }
        catch (Exception ex)
        {
            EstadoActualizacion.Text = "No se pudo descargar: " + ex.Message;
            _c.Anotar("Error al actualizar: " + ex.Message, "aviso");
        }
        finally
        {
            _instalando = false;
            ProgresoDescarga.Visibility = Visibility.Collapsed;
            BotonBuscar.IsEnabled = true;
            BotonInstalar.IsEnabled = true;
        }
    }
}
