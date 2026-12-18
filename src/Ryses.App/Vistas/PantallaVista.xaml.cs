using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;

namespace Ryses.App.Vistas;

public partial class PantallaVista : UserControl
{
    private readonly Controlador _c = App.Ctl;
    private readonly DispatcherTimer _reloj = new() { Interval = TimeSpan.FromSeconds(1) };
    private int _restante;

    public PantallaVista()
    {
        InitializeComponent();
        _reloj.Tick += async (_, _) =>
        {
            _restante--;
            Cuenta.Text = $"Se restablecerá en {_restante} s";
            if (_restante <= 0) { _reloj.Stop(); Confirmar.Visibility = Visibility.Collapsed; await Restablecer(); }
        };
    }

    private async void Detectar_Click(object sender, RoutedEventArgs e) => await _c.LeerPantallaAndroid();

    private async void AplicarRes_Click(object sender, RoutedEventArgs e)
    {
        var v = Res.Text.Trim().ToLowerInvariant().Replace('×', 'x');
        if (!Regex.IsMatch(v, @"^\d{3,5}x\d{3,5}$")) { _c.Anotar("Formato inválido. Usa: 1280x720", "aviso"); return; }
        _c.Anotar(await _c.Android.AplicarResolucionAsync(_c.Config.Serial, v) is { Length: > 0 } t ? t : "Resolución aplicada: " + v, "ok");
        await _c.LeerPantallaAndroid();
        _restante = 15; Cuenta.Text = "Se restablecerá en 15 s";
        Confirmar.Visibility = Visibility.Visible;
        _reloj.Start();
    }

    private async void ResetRes_Click(object sender, RoutedEventArgs e) { _reloj.Stop(); Confirmar.Visibility = Visibility.Collapsed; await Restablecer(); }

    private async Task Restablecer()
    {
        await _c.Android.RestablecerResolucionAsync(_c.Config.Serial);
        _c.Anotar("Resolución restaurada", "ok");
        await _c.LeerPantallaAndroid();
    }

    private void Conservar_Click(object sender, RoutedEventArgs e) { _reloj.Stop(); Confirmar.Visibility = Visibility.Collapsed; _c.Anotar("Resolución conservada", "ok"); }

    private async void AplicarDpi_Click(object sender, RoutedEventArgs e)
    {
        if (!int.TryParse(Dpi.Text, out var dpi) || dpi < 72 || dpi > 1000) { _c.Anotar("DPI inválido (72-1000)", "aviso"); return; }
        await _c.Android.AplicarDpiAsync(_c.Config.Serial, dpi);
        _c.Anotar($"DPI aplicado: {dpi}. Si algo sale mal, pulsa Resetear.", "ok");
        await _c.LeerPantallaAndroid();
    }

    private async void ResetDpi_Click(object sender, RoutedEventArgs e)
    {
        await _c.Android.RestablecerDpiAsync(_c.Config.Serial);
        _c.Anotar("DPI restablecido", "ok");
        await _c.LeerPantallaAndroid();
    }
}
