using System.IO;
using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Shapes;

namespace Ryses.App.Vistas;

public partial class MapeadorVista : UserControl
{
    private readonly Controlador _c = App.Ctl;
    public MapeadorVista() => InitializeComponent();

    private void Recargar_Click(object sender, RoutedEventArgs e) => _c.CargarMapeador();
    private void Carpeta_Click(object sender, RoutedEventArgs e)
    {
        var c = Directory.Exists(Rutas.CarpetaMapeadorIphone) ? Rutas.CarpetaMapeadorIphone : Almacen.CarpetaDatosLyxel;
        if (Directory.Exists(c)) Controlador.Abrir(c); else _c.Anotar("Aún no hay carpeta de mapeos", "aviso");
    }

    private void Importar_Click(object sender, RoutedEventArgs e)
    {
        var dlg = new Microsoft.Win32.OpenFileDialog
        {
            Title = "Importar controles",
            Filter = "Configuraciones de controles (*.cfg;*.json)|*.cfg;*.json|BlueStacks (*.cfg)|*.cfg|LyXel / Ryses (*.json)|*.json",
        };
        if (dlg.ShowDialog(Window.GetWindow(this)) != true) return;
        var nombre = _c.ImportarMapeo(dlg.FileName);
        if (nombre != null) { Lista.SelectedItem = nombre; var archivo = Rutas.ArchivoMapeo(nombre); if (archivo != null) Dibujar(archivo); }
    }

    private void Editar_Click(object sender, RoutedEventArgs e)
    {
        if (!_c.Juego.Abierta) { _c.Anotar("Abre primero la imagen del iPhone para editar los controles encima del juego", "aviso"); return; }
        _c.Juego.EditarMapeo();
    }

    private void Lista_Selected(object sender, SelectionChangedEventArgs e)
    {
        if (Lista.SelectedItem is not string nombre) return;
        _c.Config.MapeadorPerfilIphone = nombre;
        _c.Guardar();
        if (_c.Juego.Abierta) _c.Juego.RecargarPerfil();
        var archivo = Rutas.ArchivoMapeo(nombre);
        if (archivo != null) Dibujar(archivo);
    }

    /// <summary>Dibuja los puntos del perfil (joystick, cámara y botones) sobre un lienzo 21:9.</summary>
    private void Dibujar(string archivo)
    {
        Previa.Children.Clear();
        try
        {
            using var doc = JsonDocument.Parse(File.ReadAllText(archivo));
            var raiz = doc.RootElement;
            int n = 0;
            void Punto(double cx, double cy, double r, string texto, bool oro)
            {
                var x = cx * Previa.Width; var y = cy * Previa.Height;
                var el = new Ellipse { Width = r * 2, Height = r * 2, Stroke = (Brush)FindResource(oro ? "OroClaro" : "Blanco"), StrokeThickness = 1.5, Fill = new SolidColorBrush(Color.FromArgb(0x33, 0xC8, 0xA2, 0x4B)), Opacity = 0 };
                Canvas.SetLeft(el, x - r); Canvas.SetTop(el, y - r);
                Previa.Children.Add(el);
                el.BeginAnimation(OpacityProperty, new DoubleAnimation(1, TimeSpan.FromMilliseconds(250)) { BeginTime = TimeSpan.FromMilliseconds(30 * n++) });
                if (string.IsNullOrEmpty(texto)) return;
                var t = new TextBlock { Text = texto, Foreground = Brushes.White, FontSize = 8 };
                Canvas.SetLeft(t, x - 4 * texto.Length / 2.0); Canvas.SetTop(t, y - 5);
                Previa.Children.Add(t);
            }
            if (raiz.TryGetProperty("joystick", out var j) && j.TryGetProperty("cx", out var jx))
                Punto(jx.GetDouble(), j.GetProperty("cy").GetDouble(), 22, "WASD", true);
            if (raiz.TryGetProperty("camera", out var cam) && cam.TryGetProperty("cx", out var cx))
                Punto(cx.GetDouble(), cam.GetProperty("cy").GetDouble(), 18, "🖱", true);
            foreach (var prop in raiz.EnumerateObject())
                if (prop.Value.ValueKind == JsonValueKind.Array)
                    foreach (var b in prop.Value.EnumerateArray())
                        if (b.ValueKind == JsonValueKind.Object && b.TryGetProperty("x", out var bx) && b.TryGetProperty("y", out var by) && bx.ValueKind == JsonValueKind.Number)
                            Punto(bx.GetDouble(), by.GetDouble(), 10, b.TryGetProperty("key", out var k) ? k.ToString() : "", false);
            Info.Text = $"{(raiz.TryGetProperty("name", out var nm) ? nm.GetString() : System.IO.Path.GetFileNameWithoutExtension(archivo))} · {n} controles";
        }
        catch (Exception ex) { Info.Text = "No se pudo leer el perfil: " + ex.Message; }
    }
}
