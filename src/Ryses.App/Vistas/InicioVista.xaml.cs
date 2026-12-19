using System.Collections.Specialized;
using System.ComponentModel;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Imaging;

namespace Ryses.App.Vistas;

public partial class InicioVista : UserControl
{
    private readonly Controlador _c = App.Ctl;
    private bool _angosta;
    private bool _comprobado;
    private Actualizacion? _info;
    private bool _instalando;

    /// <summary>Progreso del anillo (0–1), animado; al cambiar redibuja el trazo dorado.</summary>
    public static readonly DependencyProperty LlenoProperty = DependencyProperty.Register(nameof(Lleno), typeof(double), typeof(InicioVista),
        new PropertyMetadata(0.0, (d, _) => ((InicioVista)d).DibujarAnillo()));
    public double Lleno { get => (double)GetValue(LlenoProperty); set => SetValue(LlenoProperty, value); }

    // Qué hacer en cada paso, en palabras simples
    private static readonly Dictionary<string, string> Consejos = new()
    {
        ["IOS-AMDS"] = "Abre la app Dispositivos Apple (o iTunes) una vez para que Windows reconozca el iPhone.",
        ["IOS-USB"] = "Conecta el iPhone a la PC con un cable de datos.",
        ["IOS-LOCK"] = "Desbloquea el iPhone y déjalo en la pantalla de inicio.",
        ["IOS-TRUST"] = "En el iPhone toca «Confiar» y escribe tu código.",
        ["IOS-VERSION"] = "Ryses necesita iOS 17.4 o más nuevo: actualiza el iPhone.",
        ["IOS-DEVMODE"] = "Activa Ajustes › Privacidad y seguridad › Modo de desarrollador y reinicia el iPhone.",
        ["IOS-DDI"] = "Preparando la imagen de desarrollador. Tarda unos segundos la primera vez.",
        ["IOS-BRIDGE"] = "Abriendo el túnel del control con el iPhone…",
        ["IOS-TOUCH"] = "Activando el control táctil…",
    };

    public InicioVista()
    {
        InitializeComponent();
        var ruta = Rutas.Img("perfil-ryes.png");
        if (File.Exists(ruta)) Personaje.ImageSource = new BitmapImage(new Uri(ruta));
        Loaded += (_, _) =>
        {
            _c.PropertyChanged += AlCambiar;
            foreach (var p in _c.Pasos) p.PropertyChanged += AlCambiarPaso;
            Progreso(); Giro(); IconoPausa(); Resumen();
            Acomodar(ActualWidth);
            if (!_comprobado) { _comprobado = true; _ = ComprobarVersionAsync(); }
        };
        Unloaded += (_, _) =>
        {
            _c.PropertyChanged -= AlCambiar;
            foreach (var p in _c.Pasos) p.PropertyChanged -= AlCambiarPaso;
        };
        SizeChanged += (_, e) => Acomodar(e.NewSize.Width);
    }

    private void AlCambiar(object? s, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(Controlador.Progreso)) Progreso();
        if (e.PropertyName == nameof(Controlador.Fase)) { Giro(); Resumen(); }
        if (e.PropertyName is nameof(Controlador.Estado)) Resumen();
        if (e.PropertyName == nameof(Controlador.Pausado)) { IconoPausa(); Resumen(); }
    }

    private void AlCambiarPaso(object? s, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(PasoVM.Estado)) Resumen();
    }

    // ------------------------------------------------------------------ Diseño adaptable

    /// <summary>
    /// Ancho: dos columnas (Conexión | Imagen) y accesos en una fila de 6.
    /// Angosto (pantallas 1440/1600 o ventana reducida): una columna, accesos de 3 en 3 y acciones bajo el iPhone.
    /// </summary>
    private void Acomodar(double ancho)
    {
        if (ancho <= 0) return;
        var angosta = ancho < 880;
        Atajos.Columns = ancho < 620 ? 2 : ancho < 1000 ? 3 : 6;
        if (angosta == _angosta && IsLoaded && Grid.GetRow(Imagen) == (angosta ? 2 : 1)) return;
        _angosta = angosta;

        ColB.Width = angosta ? new GridLength(0) : new GridLength(1, GridUnitType.Star);
        Grid.SetColumnSpan(Conexion, angosta ? 2 : 1);
        Grid.SetRow(Imagen, angosta ? 2 : 1);
        Grid.SetColumn(Imagen, angosta ? 0 : 1);
        Grid.SetColumnSpan(Imagen, angosta ? 2 : 1);
        Grid.SetRow(Accesos, angosta ? 3 : 2);
        Grid.SetRow(Actividad, angosta ? 4 : 3);

        // Héroe: los botones pasan debajo de los datos cuando no caben al lado
        var bajo = ancho < 760;
        Grid.SetRow(Acciones, bajo ? 1 : 0);
        Grid.SetColumn(Acciones, bajo ? 0 : 2);
        Grid.SetColumnSpan(Acciones, bajo ? 3 : 1);
        Acciones.Width = bajo ? double.NaN : 260;
        Acciones.Margin = bajo ? new Thickness(0, 18, 0, 0) : new Thickness(0);
        Avatar.Width = Avatar.Height = ancho < 700 ? 84 : 112;
    }

    // ------------------------------------------------------------------ Estado de la conexión

    private void Progreso()
    {
        var a = new DoubleAnimation(_c.Progreso / 100.0, TimeSpan.FromMilliseconds(600)) { EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut } };
        BeginAnimation(LlenoProperty, a);
    }

    private void DibujarAnillo()
    {
        // StrokeDashArray va en unidades del grosor del trazo: circunferencia / grosor
        var grosor = Anillo.StrokeThickness;
        var d = Math.Max(1, (Anillo.ActualWidth > 0 ? Anillo.ActualWidth : 104) - grosor);
        var total = Math.PI * d / grosor;
        var lleno = Math.Clamp(Lleno, 0, 1) * total;
        Anillo.StrokeDashArray = new DoubleCollection { Math.Max(0.001, lleno), total + 10 };
        Anillo.Opacity = Lleno <= 0.001 ? 0 : 1;
    }

    /// <summary>Titular, consejo y fase en palabras simples: qué pasa y qué tiene que hacer el usuario.</summary>
    private void Resumen()
    {
        var listos = _c.Pasos.Count(p => p.Estado == "ok");
        AnilloPaso.Text = $"{listos} de {_c.Pasos.Count} listos";
        var falla = _c.Pasos.FirstOrDefault(p => p.Estado == "falta");
        var curso = _c.Pasos.FirstOrDefault(p => p.Estado == "esperando");

        string fase, titular, consejo;
        Brush led;
        switch (_c.Pausado ? "pausado" : _c.Fase)
        {
            case "transmitiendo":
                fase = "Transmitiendo"; led = (Brush)FindResource("Ok");
                titular = "Viendo tu iPhone";
                consejo = "Pulsa F1 en la imagen para usar el teclado y el mouse.";
                break;
            case "conectado":
                fase = "Conectado"; led = (Brush)FindResource("Ok");
                titular = "Todo listo";
                consejo = "Pulsa «Ver mi iPhone» para abrir la imagen.";
                break;
            case "pausado":
                fase = "En pausa"; led = (Brush)FindResource("GrisClaro");
                titular = "Conexión en pausa";
                consejo = "Pulsa Reanudar cuando quieras volver a conectar.";
                break;
            case "error":
                fase = "Revisar"; led = (Brush)FindResource("Error");
                titular = "No se pudo abrir la imagen";
                consejo = "Pulsa Reconectar. Si se repite, revisa la actividad de abajo.";
                break;
            case "conectando":
                fase = "Conectando"; led = (Brush)FindResource("Oro");
                var paso = falla ?? curso;
                titular = falla != null ? "Falta: " + falla.Nombre : paso != null ? paso.Nombre + "…" : "Buscando tu iPhone…";
                consejo = paso != null && Consejos.TryGetValue(paso.Codigo, out var c) ? c : "Conecta el iPhone por cable y desbloquéalo.";
                break;
            default:
                fase = "Detenido"; led = (Brush)FindResource("GrisClaro");
                titular = "Listo para conectar";
                consejo = "Conecta el iPhone por cable, desbloquéalo y pulsa «Ver mi iPhone».";
                break;
        }
        FaseTexto.Text = fase;
        FaseLed.Fill = led;
        Titular.Text = titular;
        Titular.Foreground = (Brush)FindResource(falla != null && _c.Fase == "conectando" ? "Error" : "Tinta");
        Consejo.Text = consejo;
    }

    /// <summary>El aro dorado gira mientras conecta y se detiene al conectar.</summary>
    private void Giro()
    {
        var rot = (RotateTransform)Aro.RenderTransform;
        if (_c.Fase == "conectando")
            rot.BeginAnimation(RotateTransform.AngleProperty, new DoubleAnimation(0, 360, TimeSpan.FromSeconds(2.4)) { RepeatBehavior = RepeatBehavior.Forever });
        else
            rot.BeginAnimation(RotateTransform.AngleProperty, new DoubleAnimation(0, TimeSpan.FromMilliseconds(500)) { EasingFunction = new CubicEase() });
    }

    // ------------------------------------------------------------------ Acciones

    private void Iniciar_Click(object sender, RoutedEventArgs e) => _c.Alternar();
    private void Pausa_Click(object sender, RoutedEventArgs e) => _ = _c.AlternarPausa();
    private void IconoPausa() => BtnPausa.SetValue(Ui.IcoProperty, FindResource(_c.Pausado ? "I.Play" : "I.Pausa"));
    private void Reintentar_Click(object sender, RoutedEventArgs e) => _ = _c.ReiniciarMotor();
    private void BotonTel_Click(object sender, RoutedEventArgs e) => _c.BotonTelefono((string)((Button)sender).Tag);
    private void Captura_Click(object sender, RoutedEventArgs e) => _c.Captura();
    private void Ir_Click(object sender, RoutedEventArgs e) => (Window.GetWindow(this) as MainWindow)?.Ir((string)((FrameworkElement)sender).Tag);

    private void Capturas_Click(object sender, RoutedEventArgs e)
    {
        Directory.CreateDirectory(Almacen.CarpetaCapturas);
        Controlador.Abrir(Almacen.CarpetaCapturas);
    }

    private void Modo_Checked(object sender, RoutedEventArgs e)
    {
        if (IsLoaded && sender is RadioButton { Tag: string m } && m != _c.Config.VideoIphone) _c.CambiarModoIphone(m);
    }

    private void Buffer_Checked(object sender, RoutedEventArgs e)
    {
        if (IsLoaded && sender is RadioButton { Tag: string t } && int.TryParse(t, out var ms) && ms != _c.Perfil.VideoBuffer)
        {
            _c.Perfil.VideoBuffer = ms;
            _c.Anotar(ms == 0 ? "Fluidez: mínima latencia (se aplica al reabrir la imagen)" : $"Fluidez: espera de {ms} ms (se aplica al reabrir la imagen)", "info");
        }
    }

    private void AbrirRegistros_Click(object sender, RoutedEventArgs e) => _c.AbrirRegistros();
    private void Limpiar_Click(object sender, RoutedEventArgs e) => _c.LimpiarRegistros();
    private void Zip_Click(object sender, RoutedEventArgs e)
    {
        try { Controlador.Abrir(Path.GetDirectoryName(_c.PrepararRegistrosParaEnviar())!); }
        catch (Exception ex) { _c.Anotar("No se pudo preparar el .zip: " + ex.Message, "aviso"); }
    }

    // ---------------------------------------------------------------- Versión y actualizaciones

    private void Version_Click(object sender, RoutedEventArgs e) => (Window.GetWindow(this) as MainWindow)?.Ir("info");

    private async Task ComprobarVersionAsync()
    {
        BotonBuscar.IsEnabled = false;
        EstadoActualizacion.Text = "Comprobando en GitHub…";
        _info = await Actualizador.BuscarAsync(_c.VersionCorta);
        BotonBuscar.IsEnabled = true;
        EstadoActualizacion.Text = _info.Mensaje;
        BotonInstalar.Visibility = _info.Hay && !string.IsNullOrWhiteSpace(_info.Descarga)
            ? Visibility.Visible : Visibility.Collapsed;
        BotonInstalar.IsEnabled = _info.Hay && !string.IsNullOrWhiteSpace(_info.Descarga);
        _c.Anotar(_info.Mensaje, _info.Hay ? "aviso" : "info");
    }

    private async void Buscar_Click(object sender, RoutedEventArgs e) => await ComprobarVersionAsync();

    private async void Instalar_Click(object sender, RoutedEventArgs e)
    {
        if (_info == null || _instalando) return;
        var acepta = MessageBox.Show(
            $"Se descargará {_info.Remota} desde GitHub.\n\n{_info.Titulo}\n\n¿Deseas descargar e instalar el actualizador?",
            "Ryses · Actualización", MessageBoxButton.YesNo, MessageBoxImage.Question);
        if (acepta != MessageBoxResult.Yes) return;

        _instalando = true;
        BotonInstalar.IsEnabled = false;
        BotonBuscar.IsEnabled = false;
        ProgresoDescarga.Visibility = Visibility.Visible;
        var progreso = new Progress<double>(v => ProgresoDescarga.Value = v);
        try
        {
            var archivo = await Actualizador.DescargarAsync(_info, progreso);
            EstadoActualizacion.Text = "Descarga terminada. Se abrirá el instalador.";
            _c.Anotar("Actualización descargada: " + Path.GetFileName(archivo), "ok");
            Controlador.Abrir(archivo);
        }
        catch (Exception ex)
        {
            EstadoActualizacion.Text = "No se pudo descargar: " + ex.Message;
            _c.Anotar("Error al actualizar: " + ex.Message, "aviso");
        }
        finally
        {
            _instalando = false;
            ProgresoDescarga.Visibility = Visibility.Collapsed;
            BotonBuscar.IsEnabled = true;
            BotonInstalar.IsEnabled = true;
        }
    }
}
