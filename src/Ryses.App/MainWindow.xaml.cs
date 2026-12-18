using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace Ryses.App;

public partial class MainWindow : Window
{
    private Process? _motor;
    private StreamWriter? _stdin;
    private string _raiz = "";
    private string _python = "";
    private bool _legacy;
    private readonly List<long> _caidas = new();

    public MainWindow()
    {
        InitializeComponent();
        Closed += (_, _) => DetenerProceso();
        BuscarRaiz();
        BuscarPython();
        CargarAssets();
        Iniciar();
    }

    private void BuscarRaiz()
    {
        var candidatos = new List<string> { AppContext.BaseDirectory, @"C:\Users\logan\Documents\Ryses" };
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir != null) { candidatos.Add(dir.FullName); dir = dir.Parent; }
        foreach (var c in candidatos.Distinct())
            if (File.Exists(Path.Combine(c, "engine", "puente_iphone.py"))) { _raiz = c; return; }
        _raiz = @"C:\Users\logan\Documents\Ryses";
    }

    private void BuscarPython()
    {
        var ent = Environment.GetEnvironmentVariable("RYSES_PYTHON");
        if (!string.IsNullOrEmpty(ent) && File.Exists(ent)) { _python = ent; return; }
        foreach (var c in new[]
                 {
                     Path.Combine(_raiz, "engine", "runtime", "python.exe"),
                     @"C:\Users\logan\AppData\Local\Programs\LyXel\bin\iphone\python\python.exe",
                 })
            if (File.Exists(c)) { _python = c; return; }
        _python = "python";
    }

    private void CargarAssets()
    {
        var logo = Path.Combine(_raiz, "assets", "img", "zorro-ryes.png");
        var personaje = Path.Combine(_raiz, "assets", "img", "perfil-ryes.png");
        var ico = Path.Combine(_raiz, "assets", "img", "ryes.ico");
        if (File.Exists(logo)) Logo.Source = new BitmapImage(new Uri(logo));
        if (File.Exists(personaje)) Personaje.Source = new BitmapImage(new Uri(personaje));
        if (File.Exists(ico)) Icon = new BitmapImage(new Uri(ico));
        TxtPie.Text = $"Python: {Path.GetFileName(_python)} · circuit breaker activo · backoff 1→2→4→8→16→30 s";
    }

    private void Iniciar()
    {
        DetenerProceso();
        var motor = Path.Combine(_raiz, "engine", "puente_iphone.py");
        var psi = new ProcessStartInfo
        {
            FileName = _python,
            Arguments = $"-X utf8 -u \"{motor}\"",
            WorkingDirectory = Path.Combine(_raiz, "engine"),
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardInput = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
        };
        psi.Environment["LYXEL_IPHONE_VIDEO"] = _legacy ? "legacy" : "nuevo";
        psi.Environment["PYTHONUNBUFFERED"] = "1";
        psi.Environment["PYTHONIOENCODING"] = "utf-8";

        _motor = new Process { StartInfo = psi };
        try { _motor.Start(); }
        catch (Exception ex)
        {
            Led.Fill = Rojo(); TxtEstado.Text = "No se pudo iniciar Python";
            TxtPie.Text = ex.Message; return;
        }
        _stdin = _motor.StandardInput;
        _stdin.AutoFlush = true;
        Led.Fill = Dorado(); TxtEstado.Text = "Iniciando motor…";
        _ = LeerAsync();
    }

    private async Task LeerAsync()
    {
        var proc = _motor;
        if (proc == null) return;
        try
        {
            while (!proc.HasExited)
            {
                var linea = await proc.StandardOutput.ReadLineAsync();
                if (linea == null) break;
                if (!string.IsNullOrWhiteSpace(linea)) Procesar(linea);
            }
        }
        catch (Exception ex)
        {
            Dispatcher.Invoke(() => { TxtEstado.Text = "Error de lectura"; TxtPie.Text = ex.Message; });
        }
    }

    private void Procesar(string linea)
    {
        string tipo; string? codigo = null, detalle = null, modelo = null, ios = null;
        int ancho = 0, alto = 0;
        try
        {
            using var doc = JsonDocument.Parse(linea);
            var r = doc.RootElement;
            tipo = r.TryGetProperty("e", out var e) ? e.GetString() ?? "?" : "?";
            if (r.TryGetProperty("codigo", out var c)) codigo = c.GetString();
            if (r.TryGetProperty("detalle", out var d)) detalle = d.GetString();
            if (r.TryGetProperty("modelo", out var m)) modelo = m.GetString();
            if (r.TryGetProperty("ios", out var i)) ios = i.GetString();
            if (r.TryGetProperty("ancho", out var a)) ancho = a.GetInt32();
            if (r.TryGetProperty("alto", out var al)) alto = al.GetInt32();
        }
        catch { return; }

        Dispatcher.Invoke(() =>
        {
            TxtPie.Text = $"{tipo}" + (codigo != null ? " · " + codigo : "") + (detalle != null ? " · " + detalle : "");
            if (modelo != null) SetDevice(modelo, ios);
            if (ancho > 0) DeviceLine.Text = $"{DeviceLine.Text.Split('·')[0].Trim()} · {ancho}×{alto}";

            switch (tipo)
            {
                case "paso":
                    TxtEstado.Text = "Esperando: " + codigo;
                    Led.Fill = Dorado();
                    switch (codigo)
                    {
                        case "IOS-USB": Marcar(1); break;
                        case "IOS-TRUST": Marcar(2); break;
                        case "IOS-DEVMODE": Marcar(3); break;
                        case "IOS-VERSION": Marcar(4); break;
                        case "IOS-DDI": Marcar(5); break;
                    }
                    break;
                case "listo":
                    TxtEstado.Text = "Conectado"; Led.Fill = Verde();
                    Marcar(1); Marcar(2); Marcar(3); Marcar(4); Marcar(5);
                    _caidas.Clear();
                    break;
                case "video":
                    TxtEstado.Text = "Transmitiendo"; Led.Fill = Verde();
                    break;
                case "error":
                case "desconectado":
                    TxtEstado.Text = "Reconectando…"; Led.Fill = Rojo();
                    RegistrarCaida();
                    break;
            }
        });
    }

    private void SetDevice(string modelo, string? ios)
    {
        var texto = $"{modelo} · {ios ?? ""}".TrimEnd(' ', '·');
        DeviceInfo.Text = texto;
        DeviceLine.Text = texto;
        DeviceSub.Text = texto;
    }

    private void Marcar(int n)
    {
        TextBlock? ch = n switch { 1 => Chk1, 2 => Chk2, 3 => Chk3, 4 => Chk4, 5 => Chk5, _ => null };
        if (ch == null) return;
        ch.Text = "✓";
        ch.Foreground = Verde();
    }

    private void RegistrarCaida()
    {
        var ahora = DateTimeOffset.UtcNow.ToUnixTimeSeconds();
        _caidas.RemoveAll(t => ahora - t > 90);
        _caidas.Add(ahora);
        if (_caidas.Count >= 2 && _legacy)
        {
            TxtPie.Text = "circuit-breaker · Legacy falló 2 veces → modo New";
            _legacy = false;
            Iniciar();
        }
    }

    private static SolidColorBrush Dorado() => new(Color.FromRgb(200, 162, 75));
    private static SolidColorBrush Verde() => new(Color.FromRgb(46, 158, 107));
    private static SolidColorBrush Rojo() => new(Color.FromRgb(192, 57, 43));

    private void Enviar(string comando)
    {
        if (_stdin == null || _motor == null || _motor.HasExited) return;
        try { _stdin.WriteLine(comando); } catch { }
    }

    private void DetenerProceso()
    {
        if (_motor == null) return;
        if (!_motor.HasExited)
        {
            try { _stdin?.WriteLine("q"); _stdin?.Flush(); } catch { }
            try { _motor.WaitForExit(3000); } catch { }
            if (!_motor.HasExited) { try { _motor.Kill(entireProcessTree: true); } catch { } }
        }
        _motor = null; _stdin = null;
    }

    // ---------------- Botones ----------------
    private void BtnIniciar_Click(object sender, RoutedEventArgs e) => Iniciar();
    private void BtnReintentar_Click(object sender, RoutedEventArgs e) => Enviar("r");

    private void BtnRegistros_Click(object sender, RoutedEventArgs e)
    {
        var carpeta = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "LyXel", "logs");
        if (Directory.Exists(carpeta)) Process.Start(new ProcessStartInfo(carpeta) { UseShellExecute = true });
        else TxtPie.Text = "Carpeta de registros no encontrada";
    }

    private void Barra_Down(object sender, MouseButtonEventArgs e)
    {
        if (e.ChangedButton == MouseButton.Left) DragMove();
    }

    private void BtnMin_Click(object sender, RoutedEventArgs e) => WindowState = WindowState.Minimized;

    private void BtnMax_Click(object sender, RoutedEventArgs e)
    {
        WindowState = WindowState == WindowState.Maximized ? WindowState.Normal : WindowState.Maximized;
        BtnMax.Content = WindowState == WindowState.Maximized ? "❐" : "□";
    }

    private void BtnClose_Click(object sender, RoutedEventArgs e) => Close();

    private void Tab_Click(object sender, RoutedEventArgs e)
    {
        var boton = (Button)sender;
        foreach (var b in ((StackPanel)boton.Parent).Children.OfType<Button>())
            b.Style = (Style)FindResource(b == boton ? "PestanaActiva" : "Pestana");
        var tag = boton.Tag?.ToString();
        PanelInicio.Visibility = tag == "inicio" ? Visibility.Visible : Visibility.Collapsed;
        PanelOtro.Visibility = tag == "inicio" ? Visibility.Collapsed : Visibility.Visible;
        if (tag != "inicio") PanelOtro.Text = $"Vista «{boton.Content}» en preparación. El motor sigue conectado en Inicio.";
    }
}
