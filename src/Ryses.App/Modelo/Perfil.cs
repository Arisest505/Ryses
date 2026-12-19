namespace Ryses.App;

/// <summary>
/// Perfil de sesión.
/// Todo lo que afecta a la sesión de Android (scrcpy) vive aquí.
/// </summary>
public class Perfil : Observable
{
    private string _nombre = "Predeterminado";
    private bool _oficial;
    private string _modificado = "";
    // Video
    private bool _video = true;
    private int _fps;
    private int _bitrate;
    private int _maxSize;
    private string _videoCodec = "";
    private string _videoEncoder = "";
    private int _videoBuffer;
    private bool _pantallaVirtual;
    private string _vdResolucion = "1920x1080";
    private int _vdDpi = 240;
    private string _iniciarApp = "";
    // Audio
    private bool _audio = true;
    private bool _audioDoble;
    private string _audioCodec = "";
    private int _audioBitrate;
    private int _audioBuffer;
    // Pantalla / ventana
    private bool _pantallaCompleta = true;
    private int _ventanaAncho;
    private int _ventanaAlto;
    private bool _sinBordes;
    private bool _siempreEncima;
    private string _renderDriver = "";
    // Comportamiento
    private bool _evitarSuspensionPc = true;
    private bool _mantenerActivo;
    private bool _apagarPantalla;
    private bool _mostrarFps = true;
    private string _teclaMod = "lalt";
    // Entrada
    private string _teclado = "uhid";
    private string _mouse = "uhid";
    private string _gamepad = "disabled";
    private bool _pasarClics;

    public string Nombre { get => _nombre; set => Set(ref _nombre, value); }
    public bool Oficial { get => _oficial; set => Set(ref _oficial, value); }
    public string Modificado { get => _modificado; set => Set(ref _modificado, value); }

    public bool Video { get => _video; set => Set(ref _video, value); }
    public int Fps { get => _fps; set => Set(ref _fps, Math.Max(0, value)); }
    public int Bitrate { get => _bitrate; set => Set(ref _bitrate, Math.Max(0, value)); }
    public int MaxSize { get => _maxSize; set => Set(ref _maxSize, Math.Max(0, value)); }
    public string VideoCodec { get => _videoCodec; set => Set(ref _videoCodec, value ?? ""); }
    public string VideoEncoder { get => _videoEncoder; set => Set(ref _videoEncoder, value ?? ""); }
    public int VideoBuffer { get => _videoBuffer; set => Set(ref _videoBuffer, Math.Max(0, value)); }
    public bool PantallaVirtual { get => _pantallaVirtual; set => Set(ref _pantallaVirtual, value); }
    public string VdResolucion { get => _vdResolucion; set => Set(ref _vdResolucion, value ?? ""); }
    public int VdDpi { get => _vdDpi; set => Set(ref _vdDpi, Math.Max(0, value)); }
    public string IniciarApp { get => _iniciarApp; set => Set(ref _iniciarApp, value ?? ""); }

    public bool Audio { get => _audio; set => Set(ref _audio, value); }
    public bool AudioDoble { get => _audioDoble; set => Set(ref _audioDoble, value); }
    public string AudioCodec { get => _audioCodec; set => Set(ref _audioCodec, value ?? ""); }
    public int AudioBitrate { get => _audioBitrate; set => Set(ref _audioBitrate, Math.Max(0, value)); }
    public int AudioBuffer { get => _audioBuffer; set => Set(ref _audioBuffer, Math.Max(0, value)); }

    public bool PantallaCompleta { get => _pantallaCompleta; set => Set(ref _pantallaCompleta, value); }
    public int VentanaAncho { get => _ventanaAncho; set => Set(ref _ventanaAncho, Math.Max(0, value)); }
    public int VentanaAlto { get => _ventanaAlto; set => Set(ref _ventanaAlto, Math.Max(0, value)); }
    public bool SinBordes { get => _sinBordes; set => Set(ref _sinBordes, value); }
    public bool SiempreEncima { get => _siempreEncima; set => Set(ref _siempreEncima, value); }
    public string RenderDriver { get => _renderDriver; set => Set(ref _renderDriver, value ?? ""); }

    public bool EvitarSuspensionPc { get => _evitarSuspensionPc; set => Set(ref _evitarSuspensionPc, value); }
    public bool MantenerActivo { get => _mantenerActivo; set => Set(ref _mantenerActivo, value); }
    public bool ApagarPantalla { get => _apagarPantalla; set => Set(ref _apagarPantalla, value); }
    public bool MostrarFps { get => _mostrarFps; set => Set(ref _mostrarFps, value); }
    public string TeclaMod { get => _teclaMod; set => Set(ref _teclaMod, value ?? ""); }

    public string Teclado { get => _teclado; set => Set(ref _teclado, value ?? "uhid"); }
    public string Mouse { get => _mouse; set => Set(ref _mouse, value ?? "uhid"); }
    public string Gamepad { get => _gamepad; set => Set(ref _gamepad, value ?? "disabled"); }
    public bool PasarClics { get => _pasarClics; set => Set(ref _pasarClics, value); }

    public Perfil Clonar(string nombre)
    {
        var copia = System.Text.Json.JsonSerializer.Deserialize<Perfil>(System.Text.Json.JsonSerializer.Serialize(this))!;
        copia.Nombre = nombre;
        copia.Oficial = false;
        copia.Modificado = DateTime.Now.ToString("yyyy-MM-dd HH:mm");
        return copia;
    }

    [System.Text.Json.Serialization.JsonIgnore]
    public string Resumen =>
        $"{(Video ? (Fps > 0 ? Fps + " fps" : "fps auto") : "sin video")} · " +
        $"{(Bitrate > 0 ? Bitrate + " Mb" : "bitrate auto")} · {(string.IsNullOrEmpty(VideoCodec) ? "h264" : VideoCodec)}";

    /// <summary>Perfiles oficiales solo para Ryses Plus.</summary>
    [System.Text.Json.Serialization.JsonIgnore]
    public bool EsPlus => Oficial && Nombre is "Gama Alta" or "Modo Ligero" or "Máxima Calidad";

    /// <summary>Modo juego (Plus): el motor de video corre con prioridad alta en Windows para sostener los FPS.</summary>
    [System.Text.Json.Serialization.JsonIgnore]
    public bool ModoJuego => Oficial && Nombre is "Gama Alta" or "Máxima Calidad";

    /// <summary>Explica en palabras simples cuándo conviene usar este perfil.</summary>
    [System.Text.Json.Serialization.JsonIgnore]
    public string Uso => Nombre switch
    {
        "Predeterminado" => "El punto de partida. Úsalo si no sabes cuál elegir: Ryses decide los valores según tu iPhone y tu PC.",
        "Gama Baja" => "Para PC o iPhone antiguos, o si la imagen se traba. Baja la calidad a 720p y 60 fps para que todo vaya fluido.",
        "Gama Media" => "Equilibrio entre calidad y fluidez. Bueno para la mayoría de PC y para jugar por cable o buen Wi-Fi.",
        "Gama Alta" => "Ryses Plus · Para jugar competitivo: imagen sin espera y el motor de video con prioridad alta en Windows, para sostener los 60 FPS del iPhone aunque la PC esté ocupada.",
        "Modo Ligero" => "Ryses Plus · Gasta lo mínimo de tu PC: sin sonido y sin espera. Para PC modestas o para dejar el iPhone en pantalla mientras haces otra cosa.",
        "Máxima Calidad" => "Ryses Plus · Imagen más estable (30 ms de margen), sonido en alta calidad y prioridad alta. Para grabar, transmitir o ver videos.",
        _ when Oficial => "Perfil oficial de Ryses.",
        _ => "Perfil creado por ti. Guarda tus propios ajustes de imagen, sonido y controles para volver a ellos cuando quieras.",
    };
}
