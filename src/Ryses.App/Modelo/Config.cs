namespace Ryses.App;

/// <summary>Ajustes globales de la app.</summary>
public class Config : Observable
{
    private string _plataforma = "iphone";
    private string _videoIphone = "nuevo";
    private int _iosMayor;
    private string _ultimaVersion = "";
    private bool _registrosDetallados = false;
    private bool _modoDebug;
    private string _perfilActivo = "Predeterminado";
    private string _wifiIp = "";
    private int _wifiPuerto = 5555;
    private string _serial = "";
    private bool _otg;
    private string _mapeadorPerfilIphone = "";
    private string _mapeadorPerfilAndroid = "";
    private string _nombreUsuario = "Arise";
    private bool _conectarAlAbrir = true;
    private bool _abrirImagenAlConectar = true;
    private bool _verMarcas = true;
    private int _opacidadMarcas = 60;
    private double _sensibilidadMapeo = 1.0;
    private string _fondo = "acrilico";
    private int _opacidadFondo = 30;
    private bool _barraExpandida;
    private string _ventanaVideoH = "";
    private string _apariencia = "oscuro";
    private string _colorAcento = Tema.AcentoPredeterminado;
    private string _colorOscuro = Tema.OscuroPredeterminado;
    private bool _notificaciones = true;
    private string _ventanaVideoV = "";
    private string _licencia = "";
    private string _degradado = "#E0313B,#3B0A2A,#0D0D0F";
    private string _imagenFondo = "";
    private int _imagenFondoOpacidad = 100;
    private int _imagenFondoTamano = 70;
    private string _imagenFondoPosicion = "abajo-derecha";

    public string Plataforma { get => _plataforma; set { if (Set(ref _plataforma, value == "android" ? "android" : "iphone")) Avisar(nameof(MapeadorPerfil)); } }
    public string VideoIphone { get => _videoIphone; set => Set(ref _videoIphone, value); }
    /// <summary>Versión mayor de iOS del último iPhone conectado (0 = aún no se sabe). Decide si Legacy es gratis.</summary>
    public int IosMayor { get => _iosMayor; set => Set(ref _iosMayor, Math.Max(0, value)); }
    /// <summary>Versión de Ryses con la que se abrió la última vez (para avisar después de actualizar).</summary>
    public string UltimaVersion { get => _ultimaVersion; set => Set(ref _ultimaVersion, value ?? ""); }
    public bool RegistrosDetallados { get => _registrosDetallados; set => Set(ref _registrosDetallados, value); }
    public bool ModoDebug { get => _modoDebug; set => Set(ref _modoDebug, value); }
    public string PerfilActivo { get => _perfilActivo; set => Set(ref _perfilActivo, value); }
    public string WifiIp { get => _wifiIp; set => Set(ref _wifiIp, value ?? ""); }
    public int WifiPuerto { get => _wifiPuerto; set => Set(ref _wifiPuerto, value <= 0 ? 5555 : value); }
    public string Serial { get => _serial; set => Set(ref _serial, value ?? ""); }
    public bool Otg { get => _otg; set => Set(ref _otg, value); }
    public string MapeadorPerfilIphone { get => _mapeadorPerfilIphone; set { if (Set(ref _mapeadorPerfilIphone, value ?? "")) Avisar(nameof(MapeadorPerfil)); } }
    public string MapeadorPerfilAndroid { get => _mapeadorPerfilAndroid; set { if (Set(ref _mapeadorPerfilAndroid, value ?? "")) Avisar(nameof(MapeadorPerfil)); } }
    [System.Text.Json.Serialization.JsonIgnore]
    public string MapeadorPerfil { get => Plataforma == "android" ? MapeadorPerfilAndroid : MapeadorPerfilIphone; set { if (Plataforma == "android") MapeadorPerfilAndroid = value; else MapeadorPerfilIphone = value; } }
    public string NombreUsuario { get => _nombreUsuario; set => Set(ref _nombreUsuario, value ?? ""); }
    /// <summary>Prepara el puente al abrir Ryses para que la imagen salga al instante.</summary>
    public bool ConectarAlAbrir { get => _conectarAlAbrir; set => Set(ref _conectarAlAbrir, value); }
    /// <summary>Abre la ventana con la imagen apenas el iPhone queda listo.</summary>
    public bool AbrirImagenAlConectar { get => _abrirImagenAlConectar; set => Set(ref _abrirImagenAlConectar, value); }
    /// <summary>Las marcas de las teclas se ven siempre sobre la imagen (no solo con el mapeador activo).</summary>
    public bool VerMarcas { get => _verMarcas; set => Set(ref _verMarcas, value); }
    /// <summary>Qué tan visibles son las marcas: 10 = casi invisibles, 100 = totalmente opacas.</summary>
    public int OpacidadMarcas { get => _opacidadMarcas; set => Set(ref _opacidadMarcas, Math.Clamp(value, 0, 100)); }
    /// <summary>Fondo detrás de la app: acrilico (blur) o claro (transparente sin blur).</summary>
    public string Fondo { get => _fondo; set => Set(ref _fondo, value is "claro" or "degradado" ? value : "acrilico"); }
    /// <summary>Plus: colores del fondo degradado (2 o 3, separados por coma), encima del blur.</summary>
    public string Degradado { get => _degradado; set => Set(ref _degradado, value ?? ""); }
    /// <summary>Opacidad del velo claro sobre el blur: 0 = totalmente transparente (solo blur), 100 = blanco sólido.</summary>
    public int OpacidadFondo { get => _opacidadFondo; set => Set(ref _opacidadFondo, Math.Clamp(value, 0, 100)); }
    /// <summary>Barra lateral de la transmisión: expandida (iconos + nombres) o compacta (solo iconos).</summary>
    public bool BarraExpandida { get => _barraExpandida; set => Set(ref _barraExpandida, value); }
    /// <summary>Fondo de la app: "oscuro" (cristal oscuro tipo iPhone) o "claro" (cristal blanco).</summary>
    public string Apariencia { get => _apariencia; set => Set(ref _apariencia, value == "claro" ? "claro" : "oscuro"); }
    /// <summary>Color de los bordes, la selección y los iconos (antes dorado; ahora rojo por defecto).</summary>
    public string ColorAcento { get => _colorAcento; set => Set(ref _colorAcento, Tema.EsHex(value) ? value.Trim() : Tema.AcentoPredeterminado); }
    /// <summary>Color de los componentes oscuros: cuadritos de iconos, tarjeta del iPhone, barra del video.</summary>
    public string ColorOscuro { get => _colorOscuro; set => Set(ref _colorOscuro, Tema.EsHex(value) ? value.Trim() : Tema.OscuroPredeterminado); }
    /// <summary>Avisos flotantes (toast) en la ventana principal.</summary>
    public bool Notificaciones { get => _notificaciones; set => Set(ref _notificaciones, value); }
    /// <summary>Dónde quedó la imagen del iPhone (horizontal / vertical): "x,y,ancho,alto,llena" en píxeles.</summary>
    public string VentanaVideoH { get => _ventanaVideoH; set => Set(ref _ventanaVideoH, value ?? ""); }
    public string VentanaVideoV { get => _ventanaVideoV; set => Set(ref _ventanaVideoV, value ?? ""); }
    /// <summary>Clave de Ryses Plus (RYS1.…). Se comprueba sin internet al abrir.</summary>
    public string Licencia { get => _licencia; set => Set(ref _licencia, value ?? ""); }
    /// <summary>Plus: imagen delante del blur (PNG sin fondo). Ruta a la copia en Documents\Ryses\fondos.</summary>
    public string ImagenFondo { get => _imagenFondo; set => Set(ref _imagenFondo, value ?? ""); }
    public int ImagenFondoOpacidad { get => _imagenFondoOpacidad; set => Set(ref _imagenFondoOpacidad, Math.Clamp(value, 10, 100)); }
    /// <summary>Alto de la imagen en % de la ventana (100 = llenar).</summary>
    public int ImagenFondoTamano { get => _imagenFondoTamano; set => Set(ref _imagenFondoTamano, Math.Clamp(value, 20, 100)); }
    /// <summary>abajo-derecha | abajo-izquierda | centro | llenar</summary>
    public string ImagenFondoPosicion
    {
        get => _imagenFondoPosicion;
        set => Set(ref _imagenFondoPosicion, value is "abajo-izquierda" or "centro" or "llenar" ? value : "abajo-derecha");
    }
    public double SensibilidadMapeo { get => _sensibilidadMapeo; set => Set(ref _sensibilidadMapeo, Math.Clamp(value, 0.1, 5)); }
}
