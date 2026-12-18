using System.Globalization;
using System.IO;
using System.Text;
using System.Text.Json;

namespace Ryses.App;

/// <summary>Guarda y carga config.json y perfiles.json en %LOCALAPPDATA%\Ryses. Importa LyXel la primera vez.</summary>
public static class Almacen
{
    private static readonly JsonSerializerOptions Opciones = new() { WriteIndented = true };

    public static string Carpeta { get; } = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Ryses");

    private static string RutaConfig => Path.Combine(Carpeta, "config.json");
    private static string RutaPerfiles => Path.Combine(Carpeta, "perfiles.json");
    public static string CarpetaCapturas => Path.Combine(Carpeta, "capturas");

    public static Config CargarConfig()
    {
        try
        {
            if (File.Exists(RutaConfig))
                return JsonSerializer.Deserialize<Config>(File.ReadAllText(RutaConfig)) ?? new Config();
        }
        catch { /* archivo dañado: se usan valores por defecto */ }
        return new Config();
    }

    public static List<Perfil> CargarPerfiles()
    {
        try
        {
            if (File.Exists(RutaPerfiles))
            {
                var lista = JsonSerializer.Deserialize<List<Perfil>>(File.ReadAllText(RutaPerfiles));
                if (lista is { Count: > 0 }) return lista;
            }
        }
        catch { }
        return PerfilesOficiales();
    }

    public static void Guardar(Config config, IEnumerable<Perfil> perfiles)
    {
        Directory.CreateDirectory(Carpeta);
        EscribirSeguro(RutaConfig, JsonSerializer.Serialize(config, Opciones));
        EscribirSeguro(RutaPerfiles, JsonSerializer.Serialize(perfiles.ToList(), Opciones));
    }

    private static void EscribirSeguro(string ruta, string texto)
    {
        var tmp = ruta + ".tmp";
        File.WriteAllText(tmp, texto, Encoding.UTF8);
        File.Move(tmp, ruta, true);
    }

    public static void ExportarPerfil(Perfil p, string ruta) =>
        File.WriteAllText(ruta, JsonSerializer.Serialize(p, Opciones), Encoding.UTF8);

    public static Perfil? ImportarPerfil(string ruta)
    {
        if (ruta.EndsWith(".ini", StringComparison.OrdinalIgnoreCase))
            return LeerIni(ruta).Select(s => DesdeIni(s.Key, s.Value)).FirstOrDefault();
        return JsonSerializer.Deserialize<Perfil>(File.ReadAllText(ruta));
    }

    /// <summary>Perfiles oficiales de Ryses (se pueden restaurar en cualquier momento).</summary>
    public static List<Perfil> PerfilesOficiales() => new()
    {
        new Perfil { Nombre = "Predeterminado", Oficial = true },
        new Perfil { Nombre = "Gama Baja", Oficial = true, Fps = 60, Bitrate = 3, MaxSize = 720, VideoCodec = "h264", AudioCodec = "opus", AudioBitrate = 96, AudioBuffer = 50, PantallaCompleta = false, MantenerActivo = true },
        new Perfil { Nombre = "Gama Media", Oficial = true, Fps = 60, Bitrate = 6, MaxSize = 1080, VideoCodec = "h264", AudioCodec = "opus", AudioBitrate = 128, AudioBuffer = 50, MantenerActivo = true },
        new Perfil { Nombre = "Gama Alta", Oficial = true, Fps = 120, Bitrate = 12, MaxSize = 1440, VideoCodec = "h265", AudioCodec = "opus", AudioBitrate = 128, AudioBuffer = 40, MantenerActivo = true },
        new Perfil { Nombre = "Modo Ligero", Oficial = true, Fps = 30, Bitrate = 2, MaxSize = 720, VideoCodec = "h264", Audio = false, MantenerActivo = true },
        new Perfil { Nombre = "Máxima Calidad", Oficial = true, Fps = 120, Bitrate = 24, VideoCodec = "h265", AudioCodec = "flac", AudioBuffer = 60, MantenerActivo = true },
    };

    // ---------------------------------------------------------------- Importación desde LyXel

    public static string CarpetaDatosLyxel => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "LyXel");

    /// <summary>Lee perfiles.ini y config.ini de LyXel (si existen) y los convierte al formato de Ryses.</summary>
    public static (List<Perfil> perfiles, Action<Config> aplicar)? ImportarDeLyxel()
    {
        var ini = Path.Combine(CarpetaDatosLyxel, "perfiles.ini");
        if (!File.Exists(ini)) return null;
        var perfiles = LeerIni(ini).Select(s => DesdeIni(s.Key, s.Value)).ToList();
        var oficiales = new HashSet<string> { "Predeterminado", "Gama Baja", "Gama Media", "Gama Alta", "Modo Ligero", "Máxima Calidad" };
        foreach (var p in perfiles) p.Oficial = oficiales.Contains(p.Nombre);

        var cfgIni = Path.Combine(CarpetaDatosLyxel, "config.ini");
        var secciones = File.Exists(cfgIni) ? LeerIni(cfgIni) : new();
        string Valor(string sec, string k) => secciones.TryGetValue(sec, out var d) && d.TryGetValue(k, out var v) ? v : "";

        if (Valor("Mapeador", "vd_activo").Equals("true", StringComparison.OrdinalIgnoreCase))
            foreach (var p in perfiles) p.PantallaVirtual = true;
        var vdRes = Valor("Mapeador", "vd_resolucion");
        var vdDpi = Valor("Mapeador", "vd_dpi");
        foreach (var p in perfiles)
        {
            if (!string.IsNullOrEmpty(vdRes)) p.VdResolucion = vdRes;
            if (int.TryParse(vdDpi, out var dpi)) p.VdDpi = dpi;
        }

        void Aplicar(Config c)
        {
            var plataforma = Valor("Sesion", "plataforma");
            if (plataforma is "iphone" or "android") c.Plataforma = plataforma;
            var video = Valor("Sesion", "video_iphone");
            if (video is "nuevo" or "legacy") c.VideoIphone = video;
            c.WifiIp = Valor("Sesion", "wifi_ip");
            if (int.TryParse(Valor("Sesion", "wifi_puerto"), out var puerto)) c.WifiPuerto = puerto;
            c.MapeadorPerfilIphone = Valor("Sesion", "mapeador_perfil_iphone");
            c.RegistrosDetallados = Valor("Sesion", "registros_detallados").Equals("true", StringComparison.OrdinalIgnoreCase);
            var ultimo = Valor("Tema", "ultimo_perfil");
            if (!string.IsNullOrEmpty(ultimo)) c.PerfilActivo = ultimo;
            c.ImportadoLyxel = true;
        }

        return (perfiles, Aplicar);
    }

    private static Dictionary<string, Dictionary<string, string>> LeerIni(string ruta)
    {
        var res = new Dictionary<string, Dictionary<string, string>>();
        Dictionary<string, string>? actual = null;
        foreach (var bruta in File.ReadAllLines(ruta, Encoding.UTF8))
        {
            var linea = bruta.Trim().TrimStart('\uFEFF');
            if (linea.Length == 0 || linea.StartsWith(';') || linea.StartsWith('#')) continue;
            if (linea.StartsWith('[') && linea.EndsWith(']'))
            {
                actual = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
                res[linea[1..^1]] = actual;
                continue;
            }
            var i = linea.IndexOf('=');
            if (i > 0 && actual != null) actual[linea[..i].Trim()] = linea[(i + 1)..].Trim();
        }
        return res;
    }

    private static Perfil DesdeIni(string nombre, Dictionary<string, string> d)
    {
        bool B(string k, bool def) => d.TryGetValue(k, out var v) ? v.Equals("true", StringComparison.OrdinalIgnoreCase) : def;
        int N(string k) => d.TryGetValue(k, out var v) && int.TryParse(v, NumberStyles.Integer, CultureInfo.InvariantCulture, out var n) ? n : 0;
        string S(string k) => d.TryGetValue(k, out var v) ? v : "";

        var p = new Perfil
        {
            Nombre = nombre,
            Video = B("video", true),
            Audio = B("audio", true),
            AudioDoble = B("audio_doble", false),
            Fps = N("fps"),
            Bitrate = N("bitrate"),
            MaxSize = N("max_size"),
            VentanaAncho = N("window_width"),
            VentanaAlto = N("window_height"),
            VideoCodec = S("video_codec"),
            VideoBuffer = N("video_buffer"),
            AudioBuffer = N("audio_buffer"),
            AudioCodec = S("audio_codec"),
            AudioBitrate = N("audio_bitrate"),
            MostrarFps = B("print_fps", true),
            PasarClics = B("forward_all_clicks", false),
            EvitarSuspensionPc = B("disable_screensaver", true),
            MantenerActivo = B("keep_active", false),
            ApagarPantalla = B("turn_screen_off", false),
            PantallaCompleta = B("fullscreen", true),
            RenderDriver = S("render_driver"),
            Modificado = DateTime.Now.ToString("yyyy-MM-dd HH:mm"),
        };
        if (B("use_advanced_encoder", false)) p.VideoEncoder = S("video_encoder");
        var mod = S("shortcut_mod");
        if (!string.IsNullOrEmpty(mod)) p.TeclaMod = mod;
        var entrada = S("input_mode");
        if (string.IsNullOrEmpty(entrada)) entrada = S("teclado_modo");
        if (entrada is "uhid" or "sdk" or "aoa" or "disabled") { p.Teclado = entrada; p.Mouse = entrada; }
        var mouse = S("mouse_modo");
        if (mouse is "uhid" or "sdk" or "aoa" or "disabled") p.Mouse = mouse;
        var gp = S("gamepad_modo");
        if (gp is "uhid" or "aoa" or "disabled") p.Gamepad = gp;
        else if (B("gamepad", false)) p.Gamepad = "uhid";
        return p;
    }
}
