using System.IO;
using System.Windows;

namespace Ryses.App;

public partial class App : Application
{
    private static Controlador? _ctl;
    public static Controlador Ctl => _ctl ??= new Controlador();

    /// <summary>Errores no controlados: se escriben en registros\ryses-error.log del proyecto para poder diagnosticarlos.</summary>
    public App()
    {
        Win32.RestaurarCursoresSistema();
        Exit += (_, _) => Win32.MostrarCursor();
        AppDomain.CurrentDomain.ProcessExit += (_, _) => Win32.MostrarCursor();
        DispatcherUnhandledException += (_, e) => { Registrar(e.Exception); e.Handled = true; };
        AppDomain.CurrentDomain.UnhandledException += (_, e) => { Win32.MostrarCursor(); Registrar(e.ExceptionObject as Exception); };
        TaskScheduler.UnobservedTaskException += (_, e) => { Registrar(e.Exception); e.SetObserved(); };
    }

    protected override void OnStartup(StartupEventArgs e)
    {
        // Colores del tema elegido en Apariencia, antes de que se cree cualquier ventana
        // Orden importante: los estilos (Controles.xaml) toman los colores al cargarse, así que
        // primero se cargan los colores, se cambian por los del tema y recién después los estilos.
        var md = Resources.MergedDictionaries;
        md.Add(Cargar("Tema/Tokens.xaml"));
        try { Tema.Aplicar(Ctl.Config, Ctl.Plus.Activa); } catch (Exception ex) { Registrar(ex); }
        md.Add(Cargar("Tema/Iconos.xaml"));
        md.Add(Cargar("Tema/Controles.xaml"));
        base.OnStartup(e);
    }

    private static ResourceDictionary Cargar(string ruta) =>
        new() { Source = new Uri("pack://application:,,,/Ryses;component/" + ruta, UriKind.Absolute) };

    /// <summary>Reinicia Ryses para aplicar un tema nuevo (los estilos toman los colores al abrir).</summary>
    public static void Reiniciar()
    {
        var exe = Environment.ProcessPath;
        if (exe == null) return;
        // Se abre la nueva copia cuando esta ya cerró todo (motor del iPhone, video, configuración guardada)
        Current.Exit += (_, _) =>
        {
            try { System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(exe) { UseShellExecute = true, WorkingDirectory = Path.GetDirectoryName(exe)! }); }
            catch (Exception ex) { Registrar(ex); }
        };
        Current.Shutdown();
    }

    public static void Registrar(Exception? ex)
    {
        if (ex == null) return;
        try
        {
            var carpeta = Path.Combine(Rutas.Raiz, "registros");
            Directory.CreateDirectory(carpeta);
            File.AppendAllText(Path.Combine(carpeta, "ryses-error.log"), $"[{DateTime.Now:yyyy-MM-dd HH:mm:ss}] {ex}\n\n");
        }
        catch { }
    }
}
