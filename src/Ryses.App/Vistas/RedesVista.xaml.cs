using System.Diagnostics;
using System.Windows;
using System.Windows.Controls;

namespace Ryses.App.Vistas;

public partial class RedesVista : UserControl
{
    private readonly Controlador _c = App.Ctl;
    private const string UrlTikTok = "https://www.tiktok.com/@ryses_of";
    private const string UrlDiscord = "https://discord.gg/QghRUmB5Gq";

    public RedesVista()
    {
        InitializeComponent();
    }

    private void Abrir(string valor, string nombre)
    {
        if (!Uri.TryCreate(valor, UriKind.Absolute, out var uri) || uri.Scheme != Uri.UriSchemeHttps)
        {
            _c.Anotar($"El enlace de {nombre} no es válido.", "aviso");
            return;
        }
        try { Process.Start(new ProcessStartInfo(uri.AbsoluteUri) { UseShellExecute = true }); }
        catch { _c.Anotar($"No se pudo abrir {nombre}.", "aviso"); }
    }

    private void TikTok_Click(object sender, RoutedEventArgs e) => Abrir(UrlTikTok, "TikTok");
    private void Discord_Click(object sender, RoutedEventArgs e) => Abrir(UrlDiscord, "Discord");
}
