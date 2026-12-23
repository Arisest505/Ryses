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
        Loaded += (_, _) =>
        {
            if (!_comprobado) { _comprobado = true; _ = ComprobarVersionAsync(); }
            var r = Actualizador.Respaldo(_c.VersionCorta);
            BotonVolver.Visibility = r != null ? Visibility.Visible : Visibility.Collapsed;
            if (r != null) BotonVolver.Content = $"Volver a la V {r.Value.version}";
        };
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
            Ventanas.Dialogo.Ejecutar($"Actualizar a {version}", "Se descargará el instalador de la versión nueva y se abrirá al terminar.",
                "Descargar", "Más tarde", async d =>
                {
                    var progreso = new Progress<double>(v => d.Progreso(v, $"Descargando {version}… {v:P0}"));
                    var archivo = await Actualizador.DescargarAsync(info, progreso);
                    _c.Anotar("Actualización descargada: " + Path.GetFileName(archivo), "ok");
                    Controlador.Abrir(archivo);
                }, notas, "I.Descarga");
        }
        finally
        {
            _instalando = false;
            BotonBuscar.IsEnabled = true;
            BotonInstalar.IsEnabled = true;
        }
    }

    private void Volver_Click(object sender, RoutedEventArgs e)
    {
        if (Actualizador.Respaldo(_c.VersionCorta) is not { } r) return;
        Ventanas.Dialogo.Ejecutar($"Volver a la V {r.version}",
            $"Tienes {_c.VersionCorta}. Ryses se cerrará unos segundos, pondrá otra vez la V {r.version} y volverá a abrirse. Tus perfiles, mapeos y ajustes se conservan.",
            "Volver", "Cancelar", async d =>
            {
                d.Progreso(null, "Abriendo el instalador… Ryses se cerrará ahora.");
                _c.Anotar($"Volviendo a la V {r.version}", "info");
                Actualizador.IniciarInstalador(r.carpeta, r.version);
                await Task.Delay(600);
                d.Liberar();
                Application.Current.Shutdown();
            }, null, "I.Recargar");
    }
}
