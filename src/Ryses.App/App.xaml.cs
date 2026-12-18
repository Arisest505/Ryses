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
