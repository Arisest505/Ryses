using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Net.Http;
using System.Windows;
using System.Windows.Media.Imaging;
using Microsoft.Web.WebView2.Core;

namespace Ryses.App;

public partial class MainWindow : Window
{
    private const int Puerto = 8765;
    private static readonly string Url = $"http://127.0.0.1:{Puerto}";

    private Process? _puente;
    private string _raiz = "";
    private string _python = "";
    private readonly HttpClient _http = new() { Timeout = TimeSpan.FromSeconds(2) };

    public MainWindow()
    {
        InitializeComponent();
        Closed += MainWindow_Closed;
        _ = IniciarAsync();
    }

    private void BuscarRaiz()
    {
        var candidatos = new List<string>
        {
            AppContext.BaseDirectory,
            @"C:\Users\logan\Documents\Ryses",
        };
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir != null)
        {
            candidatos.Add(dir.FullName);
            dir = dir.Parent;
        }
        foreach (var c in candidatos.Distinct())
        {
            var puente = Path.Combine(c, "engine", "ryes_bridge.py");
            if (File.Exists(puente)) { _raiz = c; return; }
        }
        _raiz = @"C:\Users\logan\Documents\Ryses";
    }

    private void BuscarPython()
    {
        _python = Environment.GetEnvironmentVariable("RYSES_PYTHON") ?? "";
        if (!string.IsNullOrEmpty(_python) && File.Exists(_python)) return;

        var candidatos = new[]
        {
            Path.Combine(_raiz, "engine", "runtime", "python.exe"),
            @"C:\Users\logan\AppData\Local\Programs\LyXel\bin\iphone\python\python.exe",
        };
        foreach (var c in candidatos)
        {
            if (File.Exists(c)) { _python = c; return; }
        }
        _python = "python";
    }

    private async Task IniciarAsync()
    {
        BuscarRaiz();
        BuscarPython();

        var logo = Path.Combine(_raiz, "assets", "img", "zorro-ryes.png");
        if (File.Exists(logo))
            Logo.Source = new BitmapImage(new Uri(logo));
        var icono = Path.Combine(_raiz, "assets", "img", "ryes.ico");
        if (File.Exists(icono))
            Icon = new BitmapImage(new Uri(icono));

        TxtEstado.Text = "Iniciando motor…";
        TxtPie.Text = $"Python: {Path.GetFileName(_python)} · circuit breaker activo";

        try
        {
            var puente = Path.Combine(_raiz, "engine", "ryes_bridge.py");
            var psi = new ProcessStartInfo
            {
                FileName = _python,
                Arguments = $"-X utf8 \"{puente}\" --puerto {Puerto}",
                WorkingDirectory = Path.Combine(_raiz, "engine"),
                UseShellExecute = false,
                CreateNoWindow = true,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
            };
            psi.Environment["RYSES_PYTHON"] = _python;
            _puente = new Process { StartInfo = psi };
            _puente.Start();

            var listo = await EsperarServidorAsync();
            TxtEstado.Text = listo ? "Motor en línea" : "Motor iniciado (esperando servicio)";

            await Vista.EnsureCoreWebView2Async();
            Vista.CoreWebView2.Navigate(Url);
        }
        catch (Exception ex)
        {
            TxtEstado.Text = "Error: " + ex.Message;
            TxtPie.Text = ex.ToString();
        }
    }

    private async Task<bool> EsperarServidorAsync()
    {
        for (var i = 0; i < 40; i++)
        {
            try
            {
                var r = await _http.GetAsync(Url + "/estado");
                if (r.IsSuccessStatusCode) return true;
            }
            catch { }
            await Task.Delay(250);
        }
        return false;
    }

    private async void BtnReiniciar_Click(object sender, RoutedEventArgs e)
    {
        try { await _http.PostAsync(Url + "/comando", new StringContent("r")); }
        catch { }
        TxtEstado.Text = "Reconexión enviada";
    }

    private void BtnSalir_Click(object sender, RoutedEventArgs e) => Close();

    private async void MainWindow_Closed(object? sender, EventArgs e)
    {
        try { await _http.PostAsync(Url + "/detener", new StringContent("")); }
        catch { }
        if (_puente != null && !_puente.HasExited)
        {
            try { _puente.Kill(entireProcessTree: true); } catch { }
        }
    }
}
