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
        BotonVolver.Visibility = Respaldo.Disponible ? Visibility.Visible : Visibility.Collapsed;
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
        var puede = _info.Hay && Actualizador.Verificable(_info);
        if (_info.Hay && !puede) EstadoActualizacion.Text = "Esta versión aún no tiene un ZIP oficial con SHA-256.";
        BotonInstalar.Visibility = puede ? Visibility.Visible : Visibility.Collapsed;
        BotonInstalar.IsEnabled = puede;
        _c.Anotar(_info.Mensaje, _info.Hay ? "aviso" : "info");
    }

    private async void Buscar_Click(object sender, RoutedEventArgs e) => await ComprobarVersionAsync();

    private void Volver_Click(object sender, RoutedEventArgs e)
    {
        if (_instalando || !Ventanas.Dialogo.Preguntar("Volver a la versión anterior",
            "Ryses se cerrará y recuperará los archivos anteriores. Tus ajustes se conservarán.", "Volver")) return;
        try { Respaldo.Volver(); Application.Current.Shutdown(); }
        catch { EstadoActualizacion.Text = "No se pudo verificar o abrir el respaldo. Se mantiene la versión actual."; }
    }

    private void Instalar_Click(object sender, RoutedEventArgs e)
    {
        if (_info is not { } info || _instalando) return;
        _instalando = true;
        BotonInstalar.IsEnabled = false;
        BotonBuscar.IsEnabled = false;
        try
        {
            var version = "V " + info.Remota.TrimStart('v', 'V');
            var notas = info.Notas.Count > 0 ? info.Notas : new List<string> { info.Titulo };
            if (info.Paquete.Length > 0)
            {
                Ventanas.Dialogo.Ejecutar($"Actualizar a {version}",
                    $"Tienes {_c.VersionCorta}. Ryses se cerrará unos segundos, instalará la versión nueva y volverá a abrirse. Tus perfiles, mapeos y ajustes se conservan.",
                    "Actualizar ahora", "Más tarde", async d =>
                    {
                        var progreso = new Progress<double>(v => d.Progreso(v, $"Descargando {version}… {v:P0}"));
                        var carpeta = await Actualizador.PrepararPaqueteAsync(info, progreso);
                        d.Progreso(null, "Abriendo el instalador… Ryses se cerrará ahora.");
                        _c.Anotar($"Actualización {version} descargada y comprobada: Ryses se cierra para instalarla", "ok");
                        Actualizador.IniciarInstalador(carpeta, info.Remota);
                        await Task.Delay(600);
                        d.Liberar();
                        Application.Current.Shutdown();
                    }, notas, "I.Descarga");
                return;
            }
        }
        finally
        {
            _instalando = false;
            BotonBuscar.IsEnabled = true;
            BotonInstalar.IsEnabled = true;
        }
    }
}
