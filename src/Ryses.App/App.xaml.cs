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
        EventManager.RegisterClassHandler(typeof(FrameworkElement), System.Windows.Controls.ToolTipService.ToolTipOpeningEvent, new System.Windows.Controls.ToolTipEventHandler((_, e) => e.Handled = true));
        EventManager.RegisterClassHandler(typeof(FrameworkContentElement), System.Windows.Controls.ToolTipService.ToolTipOpeningEvent, new System.Windows.Controls.ToolTipEventHandler((_, e) => e.Handled = true));
        Win32.RestaurarCursoresSistema();
        Exit += (_, _) => Win32.MostrarCursor();
        AppDomain.CurrentDomain.ProcessExit += (_, _) => Win32.MostrarCursor();
        DispatcherUnhandledException += (_, e) => { Registrar(e.Exception); e.Handled = true; };
        AppDomain.CurrentDomain.UnhandledException += (_, e) => { Win32.MostrarCursor(); Registrar(e.ExceptionObject as Exception); };
        TaskScheduler.UnobservedTaskException += (_, e) => { Registrar(e.Exception); e.SetObserved(); };
    }

    private static Mutex? _unica;
    private static EventWaitHandle? _mostrar;

    /// <summary>Suelta el candado de «una sola ventana» (para reiniciar Ryses sin que la copia nueva se cierre).</summary>
    public static void SoltarInstancia()
    {
        try { _unica?.ReleaseMutex(); } catch { }
        _unica?.Dispose(); _unica = null;
    }

    protected override void OnStartup(StartupEventArgs e)
    {
        // Modo instalador: la versión nueva, desde su carpeta temporal, instala encima de la actual
        if (e.Args.Length >= 3 && e.Args[0] == "--instalar")
        {
            ShutdownMode = ShutdownMode.OnLastWindowClose;
            try
            {
                var dic = Resources.MergedDictionaries;
                dic.Add(Cargar("Tema/Tokens.xaml"));
                try { Tema.Aplicar(Almacen.CargarConfig(), true); } catch (Exception ex) { Registrar(ex); }
                dic.Add(Cargar("Tema/Iconos.xaml"));
                dic.Add(Cargar("Tema/Controles.xaml"));
                base.OnStartup(e);
                var pid = e.Args.Length >= 5 && int.TryParse(e.Args[4], out var n) ? n : 0;
                var ventana = new Ventanas.Instalador(e.Args[1], e.Args[2], e.Args.Length >= 4 ? e.Args[3] : "", pid);
                MainWindow = ventana;
                ventana.Show();
            }
            catch (Exception ex)
            {
                // El instalador no pudo arrancar: no se copió nada; se anota y se vuelve a abrir la versión actual
                Registrar(ex);
                Ventanas.Instalador.Anotar("ERROR el instalador no pudo arrancar: " + ex);
                try
                {
                    var exe = Path.Combine(e.Args[2], "publicar", "Ryses.exe");
                    if (File.Exists(exe)) System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(exe) { UseShellExecute = true, WorkingDirectory = Path.GetDirectoryName(exe)! });
                }
                catch { }
                Environment.Exit(1);
            }
            return;
        }

        // Una sola ventana de Ryses: si ya hay una abierta, se trae al frente y esta se cierra
        _unica = new Mutex(false, @"Local\Ryses.App.Unica");
        bool primera;
        try { primera = _unica.WaitOne(0); } catch (AbandonedMutexException) { primera = true; }
        _mostrar = new EventWaitHandle(false, EventResetMode.AutoReset, @"Local\Ryses.App.Mostrar");
        if (!primera)
        {
            _mostrar.Set();
            _unica.Dispose(); _unica = null;
            // Shutdown() dentro del arranque dejaba el proceso vivo y oculto: se sale del todo
            Environment.Exit(0);
            return;
        }
        var hilo = new Thread(() =>
        {
            while (_mostrar.WaitOne())
                Dispatcher.BeginInvoke(() =>
                {
                    if (MainWindow is not { } v) return;
                    if (!v.IsVisible) v.Show();
                    if (v.WindowState == WindowState.Minimized) v.WindowState = WindowState.Normal;
                    v.Activate(); v.Topmost = true; v.Topmost = false; v.Focus();
                });
        }) { IsBackground = true, Name = "Ryses.Mostrar" };
        hilo.Start();
        Exit += (_, _) => SoltarInstancia();

        // Colores del tema elegido en Apariencia, antes de que se cree cualquier ventana
        // Orden importante: los estilos (Controles.xaml) toman los colores al cargarse, así que
        // primero se cargan los colores, se cambian por los del tema y recién después los estilos.
        var md = Resources.MergedDictionaries;
        md.Add(Cargar("Tema/Tokens.xaml"));
        try { Tema.Aplicar(Ctl.Config, Ctl.Plus.Activa); } catch (Exception ex) { Registrar(ex); }
        md.Add(Cargar("Tema/Iconos.xaml"));
        md.Add(Cargar("Tema/Controles.xaml"));
        base.OnStartup(e);
        // La ventana principal se crea aquí (no con StartupUri) para que el modo instalador y la
        // segunda copia no abran nada
        var principal = new MainWindow();
        MainWindow = principal;
        principal.Show();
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
            SoltarInstancia();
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
