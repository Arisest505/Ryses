using System.Windows;
using System.Windows.Controls;

namespace Ryses.App.Vistas;

public partial class ConexionVista : UserControl
{
    private readonly Controlador _c = App.Ctl;
    public ConexionVista() => InitializeComponent();

    private async void ReiniciarIphone_Click(object sender, RoutedEventArgs e)
    {
        if (!_c.EsIphone) { _c.Anotar("Cambia a iPhone arriba a la derecha", "aviso"); return; }
        if (_c.Iphone.EnMarcha) await _c.Iphone.ReiniciarAsync(); else _c.Iniciar();
    }

    private void Detener_Click(object sender, RoutedEventArgs e) => _ = _c.Detener();
    private async void Detectar_Click(object sender, RoutedEventArgs e) => await _c.DetectarDispositivos();
    private async void DetectarIp_Click(object sender, RoutedEventArgs e) => await _c.DetectarIp();

    private async void Wifi_Click(object sender, RoutedEventArgs e)
    {
        if (_c.Config.Otg) { _c.Anotar("Desactiva OTG para usar Wi-Fi", "aviso"); return; }
        var b = (Button)sender; b.IsEnabled = false;
        try { await _c.ConectarWifi(); } finally { b.IsEnabled = true; }
    }

    private async void Desconectar_Click(object sender, RoutedEventArgs e)
    {
        await _c.Android.DesconectarWifiAsync();
        if (_c.Config.Serial.Contains(':')) _c.Config.Serial = "";
        _c.Guardar();
        await _c.DetectarDispositivos();
    }

    private async void ReiniciarAdb_Click(object sender, RoutedEventArgs e)
    {
        _c.Anotar("Reiniciando el enlace Android…", "info");
        await _c.Android.ReiniciarAdbAsync();
        await _c.DetectarDispositivos();
    }

    private void Lista_Selected(object sender, SelectionChangedEventArgs e)
    {
        if (Lista.SelectedItem is DispositivoAndroid d) { _c.Config.Serial = d.Serial; _c.Dispositivo = d.Titulo; _c.Guardar(); }
    }

    private void Copiar_Click(object sender, RoutedEventArgs e)
    {
        if (string.IsNullOrEmpty(_c.Config.Serial)) return;
        Clipboard.SetText(_c.Config.Serial);
        _c.Anotar("Número de serie copiado", "ok");
    }

    private void Guardar_Click(object sender, RoutedEventArgs e) => _c.Guardar();
}
