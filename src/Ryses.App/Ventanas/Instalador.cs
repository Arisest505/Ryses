using System.Diagnostics;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;

namespace Ryses.App.Ventanas;

/// <summary>
/// Instalador de actualizaciones con el diseño de Ryses. Lo abre la versión NUEVA desde su carpeta
/// temporal (Ryses.exe --instalar origen destino versión pid): espera a que se cierre todo Ryses de la
/// carpeta de destino, copia los archivos guardando un respaldo, comprueba la versión y abre Ryses.
/// Si algo falla, devuelve los archivos anteriores y lo explica.
/// </summary>
public sealed class Instalador : Window
{
    private readonly string _origen, _destino, _version;
    private readonly int _pid;
    private string _respaldo;

    /// <summary>Carpeta con el respaldo de la versión anterior (se guarda hasta la próxima actualización).</summary>
    public static readonly string CarpetaRespaldos = Path.Combine(Rutas.DatosRyses, "respaldo");
    private readonly TextBlock _titulo, _texto, _estado;
    private readonly Border _pista, _relleno;
    private readonly StackPanel _botones;
    private readonly Button _principal, _secundario;
    private Action? _alPrincipal, _alSecundario;
    private bool _trabajando = true;
    private Mutex? _cerrojo;

    public static readonly string Registro = Path.Combine(Rutas.DatosRyses, "logs", "actualizacion.log");

    public Instalador(string origen, string destino, string version, int pid)
    {
        _origen = Path.GetFullPath(origen);
        _destino = Path.GetFullPath(destino);
        _version = version;
        _pid = pid;
        _respaldo = "";   // se decide al copiar, con la versión que había antes

        Title = "Ryses · Actualización";
        WindowStyle = WindowStyle.None;
        AllowsTransparency = true;
        Background = Brushes.Transparent;
        ResizeMode = ResizeMode.NoResize;
        SizeToContent = SizeToContent.Height;
        Width = 460;
        WindowStartupLocation = WindowStartupLocation.CenterScreen;
        Topmost = true;
        var ico = Path.Combine(_origen, "assets", "img", "ryses-app.ico");
        if (File.Exists(ico)) try { Icon = new System.Windows.Media.Imaging.BitmapImage(new Uri(ico)); } catch { }

        Brush R(string clave) => (Brush)Application.Current.FindResource(clave);
        var pila = new StackPanel();

        var cab = new DockPanel();
        var cuadro = new Border
        {
            Width = 44, Height = 44, CornerRadius = new CornerRadius(13), Background = R("Negro"),
            BorderBrush = R("Borde.Oro"), BorderThickness = new Thickness(1), Margin = new Thickness(0, 0, 14, 0),
            Child = new Icono { Datos = Application.Current.TryFindResource("I.Descarga") as Geometry, Trazo = R("Oro"), Tamano = 20,
                                HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center },
        };
        DockPanel.SetDock(cuadro, Dock.Left);
        cab.Children.Add(cuadro);
        var titulos = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
        titulos.Children.Add(new TextBlock { Text = "RYSES", FontSize = 10.5, FontWeight = FontWeights.Bold, Foreground = R("Oro") });
        _titulo = new TextBlock { Text = $"Actualizando a V {version}", FontSize = 18, FontWeight = FontWeights.Bold, Foreground = R("Sobre.Oscuro") };
        titulos.Children.Add(_titulo);
        cab.Children.Add(titulos);
        pila.Children.Add(cab);

        _texto = new TextBlock { FontSize = 12.5, Foreground = R("Sobre.Oscuro.B3"), TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 14, 0, 0),
                                 Text = "No apagues la PC. Tus perfiles, mapeos y ajustes se conservan." };
        pila.Children.Add(_texto);

        _relleno = new Border { Background = R("Oro"), CornerRadius = new CornerRadius(3), HorizontalAlignment = HorizontalAlignment.Left, Width = 0 };
        _pista = new Border { Height = 6, CornerRadius = new CornerRadius(3), Margin = new Thickness(0, 18, 0, 0), Child = _relleno,
                              Background = new SolidColorBrush(Color.FromArgb(0x26, 0xFF, 0xFF, 0xFF)) };
        pila.Children.Add(_pista);
        _estado = new TextBlock { FontSize = 11.5, Foreground = R("Sobre.Oscuro.B3"), Margin = new Thickness(0, 8, 0, 0), TextWrapping = TextWrapping.Wrap };
        pila.Children.Add(_estado);

        _botones = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(0, 18, 0, 0), Visibility = Visibility.Collapsed };
        _secundario = new Button { Style = (Style)FindResource("Boton.Sec"), Margin = new Thickness(0, 0, 10, 0) };
        _secundario.Click += (_, _) => _alSecundario?.Invoke();
        _principal = new Button { Style = (Style)FindResource("Boton.Oro") };
        _principal.Click += (_, _) => _alPrincipal?.Invoke();
        _botones.Children.Add(_secundario);
        _botones.Children.Add(_principal);
        pila.Children.Add(_botones);

        var tarjeta = new Border
        {
            Background = R("Negro"), BorderBrush = R("Borde.Oro"), BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(22), Padding = new Thickness(24, 22, 24, 22), Margin = new Thickness(18), Child = pila,
            Effect = new System.Windows.Media.Effects.DropShadowEffect { BlurRadius = 28, ShadowDepth = 6, Opacity = 0.45, Color = Colors.Black },
        };
        tarjeta.MouseLeftButtonDown += (_, e) => { if (e.ButtonState == MouseButtonState.Pressed) try { DragMove(); } catch { } };
        Content = tarjeta;

        Closing += (_, e) => { if (_trabajando) e.Cancel = true; };
        Closed += (_, _) => { try { _cerrojo?.ReleaseMutex(); } catch { } _cerrojo?.Dispose(); };
        Loaded += async (_, _) => await InstalarAsync();
    }

    // ------------------------------------------------------------------ Pasos

    private async Task InstalarAsync()
    {
        _trabajando = true;
        _botones.Visibility = Visibility.Collapsed;
        Anotar($"--- instalar V {_version}: {_origen} -> {_destino}");
        try
        {
            if (_cerrojo == null)
            {
                _cerrojo = new Mutex(false, @"Local\Ryses.Instalando");
                bool libre;
                try { libre = _cerrojo.WaitOne(0); } catch (AbandonedMutexException) { libre = true; }
                if (!libre) { _cerrojo.Dispose(); _cerrojo = null; throw new FalloInstalacion("Ya hay otra actualización de Ryses en marcha. Espera a que termine."); }
            }
            if (!File.Exists(Path.Combine(_origen, "publicar", "Ryses.dll")) || !Directory.Exists(_destino))
                throw new FalloInstalacion("Faltan los archivos de la actualización. Vuelve a buscarla en Información.");

            await EsperarCierreAsync();
            var archivos = Directory.GetFiles(_origen, "*", SearchOption.AllDirectories);
            var copiados = await Task.Run(() => Copiar(archivos));
            Comprobar();
            Anotar($"instalada V {_version} ({copiados} archivos)");
            Paso(1, "Listo. Abriendo Ryses…");
            _titulo.Text = $"Ryses V {_version} instalado";
            Abrir();
            await Task.Delay(1200);
            _trabajando = false;
            Close();
        }
        catch (Exception ex)
        {
            var mensaje = ex is FalloInstalacion ? ex.Message : "No se pudo copiar la versión nueva: " + ex.Message;
            Anotar("ERROR " + ex);
            Fallo(mensaje);
        }
    }

    /// <summary>Espera a que se cierren todas las ventanas de Ryses que corren desde la carpeta de destino.</summary>
    private async Task EsperarCierreAsync()
    {
        var inicio = DateTime.Now;
        var ofrecido = false;
        while (true)
        {
            var abiertos = RysesAbiertos();
            if (abiertos.Count == 0) return;
            var segundos = (DateTime.Now - inicio).TotalSeconds;
            Paso(null, abiertos.Count == 1 ? "Esperando a que Ryses se cierre…" : $"Esperando a que se cierren {abiertos.Count} ventanas de Ryses…");
            if (segundos > 8 && !ofrecido)
            {
                ofrecido = true;
                Botones("Cerrar Ryses", () => { foreach (var p in RysesAbiertos()) CerrarProceso(p); }, null, null);
                _texto.Text = "Ryses sigue abierto. Ciérralo (o pulsa «Cerrar Ryses») para continuar.";
            }
            if (segundos > 120) throw new FalloInstalacion("Ryses sigue abierto, así que no se instaló nada. Ciérralo y vuelve a intentarlo.");
            await Task.Delay(400);
        }
    }

    private List<Process> RysesAbiertos()
    {
        var lista = new List<Process>();
        var yo = Environment.ProcessId;
        foreach (var p in Process.GetProcessesByName("Ryses"))
        {
            if (p.Id == yo) continue;
            string? ruta = null;
            try { ruta = p.MainModule?.FileName; } catch { }
            if (ruta == null || ruta.StartsWith(_destino + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase)) lista.Add(p);
        }
        if (_pid > 0 && lista.All(p => p.Id != _pid))
            try { var p = Process.GetProcessById(_pid); if (!p.HasExited && p.ProcessName.Equals("Ryses", StringComparison.OrdinalIgnoreCase)) lista.Add(p); } catch { }
        return lista;
    }

    private static void CerrarProceso(Process p)
    {
        try
        {
            if (p.CloseMainWindow() && p.WaitForExit(5000)) return;
            if (!p.HasExited) p.Kill();
        }
        catch { }
    }

    /// <summary>Copia cada archivo guardando antes el que había. Si algo falla, devuelve todo como estaba.</summary>
    private int Copiar(string[] archivos)
    {
        // El respaldo de la versión que se reemplaza se guarda hasta la próxima actualización
        var anterior = "";
        try { anterior = FileVersionInfo.GetVersionInfo(Path.Combine(_destino, "publicar", "Ryses.dll")).FileVersion ?? ""; } catch { }
        anterior = Version.TryParse(anterior, out var va) ? va.ToString(3) : "anterior";
        _respaldo = Path.Combine(CarpetaRespaldos, anterior);
        Directory.CreateDirectory(CarpetaRespaldos);
        foreach (var d in Directory.GetDirectories(CarpetaRespaldos))
        {
            var completo = Path.GetFullPath(d);
            // No se borra la carpeta desde la que corre este instalador (al volver a una versión anterior)
            if (_origen.StartsWith(completo, StringComparison.OrdinalIgnoreCase)) continue;
            try { Directory.Delete(completo, true); } catch (Exception ex) { Anotar("no se pudo borrar el respaldo viejo " + completo + ": " + ex.Message); }
        }
        if (Directory.Exists(_respaldo) && !_origen.StartsWith(_respaldo, StringComparison.OrdinalIgnoreCase)) Directory.Delete(_respaldo, true);
        var hechos = new List<(string destino, string? respaldo)>();
        try
        {
            for (var i = 0; i < archivos.Length; i++)
            {
                var rel = Path.GetRelativePath(_origen, archivos[i]);
                var destino = Path.GetFullPath(Path.Combine(_destino, rel));
                if (!destino.StartsWith(_destino + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase)) continue;
                Dispatcher.Invoke(() => Paso((double)i / archivos.Length, "Copiando " + rel));
                string? respaldo = null;
                if (File.Exists(destino))
                {
                    respaldo = Path.Combine(_respaldo, rel);
                    Directory.CreateDirectory(Path.GetDirectoryName(respaldo)!);
                    Reintentar(() => File.Copy(destino, respaldo, true));
                }
                Directory.CreateDirectory(Path.GetDirectoryName(destino)!);
                Reintentar(() => File.Copy(archivos[i], destino, true));
                hechos.Add((destino, respaldo));
            }
            return hechos.Count;
        }
        catch (Exception ex)
        {
            Anotar("fallo al copiar, devolviendo la versión anterior: " + ex.Message);
            Dispatcher.Invoke(() => Paso(null, "Algo falló. Devolviendo la versión anterior…"));
            foreach (var (destino, respaldo) in Enumerable.Reverse(hechos))
                try
                {
                    if (respaldo != null) Reintentar(() => File.Copy(respaldo, destino, true));
                    else File.Delete(destino);
                }
                catch (Exception e2) { Anotar("no se pudo devolver " + destino + ": " + e2.Message); }
            throw new FalloInstalacion("Un archivo de Ryses estaba en uso y no se pudo reemplazar. No se cambió nada: sigues con tu versión anterior. Cierra Ryses del todo y vuelve a intentarlo.");
        }
    }

    private static void Reintentar(Action accion)
    {
        for (var intento = 1; ; intento++)
        {
            try { accion(); return; }
            catch (IOException) when (intento < 24) { Thread.Sleep(250); }
            catch (UnauthorizedAccessException) when (intento < 24) { Thread.Sleep(250); }
        }
    }

    private void Comprobar()
    {
        var dll = Path.Combine(_destino, "publicar", "Ryses.dll");
        var texto = FileVersionInfo.GetVersionInfo(dll).FileVersion ?? "";
        if (!Version.TryParse(texto, out var v) || !Version.TryParse(_version, out var esperada) || v.ToString(3) != esperada.ToString(3))
            throw new FalloInstalacion($"La copia terminó, pero Ryses quedó en la versión {texto}. Vuelve a intentarlo desde Información.");
    }

    private void Abrir()
    {
        var exe = Path.Combine(_destino, "publicar", "Ryses.exe");
        try { Process.Start(new ProcessStartInfo(exe) { UseShellExecute = true, WorkingDirectory = Path.GetDirectoryName(exe)! }); }
        catch (Exception ex) { Anotar("no se pudo abrir Ryses: " + ex.Message); }
    }

    private void Fallo(string mensaje)
    {
        _titulo.Text = "No se pudo actualizar";
        _texto.Text = mensaje;
        Paso(0, "Detalles en la carpeta de datos de Ryses (logs\\actualizacion.log).");
        Botones("Reintentar", () => _ = InstalarAsync(), "Abrir Ryses", () => { Abrir(); _trabajando = false; Close(); });
        _trabajando = false;
    }

    // ------------------------------------------------------------------ Interfaz

    private void Paso(double? valor, string texto)
    {
        _estado.Text = texto;
        _pista.UpdateLayout();
        var ancho = Math.Max(0, _pista.ActualWidth);
        if (valor is { } v) { _relleno.BeginAnimation(WidthProperty, null); _relleno.Width = ancho * Math.Clamp(v, 0, 1); }
        else if (_relleno.HasAnimatedProperties == false)
            _relleno.BeginAnimation(WidthProperty, new DoubleAnimation(ancho * 0.12, ancho * 0.6, TimeSpan.FromMilliseconds(900)) { AutoReverse = true, RepeatBehavior = RepeatBehavior.Forever });
    }

    private void Botones(string principal, Action alPrincipal, string? secundario, Action? alSecundario)
    {
        _principal.Content = principal; _alPrincipal = alPrincipal;
        _secundario.Visibility = secundario == null ? Visibility.Collapsed : Visibility.Visible;
        _secundario.Content = secundario; _alSecundario = alSecundario;
        _botones.Visibility = Visibility.Visible;
    }

    private static readonly object Candado = new();

    public static void Anotar(string linea)
    {
        lock (Candado)
            for (var i = 0; i < 5; i++)
                try
                {
                    Directory.CreateDirectory(Path.GetDirectoryName(Registro)!);
                    File.AppendAllText(Registro, $"{DateTime.Now:yyyy-MM-dd HH:mm:ss} {linea}{Environment.NewLine}");
                    return;
                }
                catch (IOException) { Thread.Sleep(100); }
                catch { return; }
    }

    private sealed class FalloInstalacion(string mensaje) : Exception(mensaje);
}
