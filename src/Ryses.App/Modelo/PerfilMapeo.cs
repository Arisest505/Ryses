using System.IO;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace Ryses.App;

/// <summary>Perfil del mapeador (formato JSON v2, ver docs/ANDROID.md).</summary>
public sealed class PerfilMapeo
{
    [JsonPropertyName("name")] public string Nombre { get; set; } = "Mapeo";
    [JsonPropertyName("toggle_key")] public string TeclaActivar { get; set; } = "F1";
    [JsonPropertyName("exit_key")] public string TeclaSalir { get; set; } = "Escape";
    [JsonPropertyName("overlay_opacity")] public double Opacidad { get; set; } = 0.85;
    [JsonPropertyName("aspecto_origen")] public double AspectoOrigen { get; set; }
    [JsonPropertyName("joystick")] public JoystickMapeo? Joystick { get; set; }
    [JsonPropertyName("camera")] public CamaraMapeo? Camara { get; set; }
    [JsonPropertyName("buttons")] public List<BotonMapeo> Botones { get; set; } = new();
    /// <summary>Controles para cuando el iPhone está en vertical (los de arriba son para horizontal).</summary>
    [JsonPropertyName("ryses_vertical")]
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public PerfilMapeo? Vertical { get; set; }

    /// <summary>Disposición de controles para la orientación pedida (crea la vertical vacía si no existe).</summary>
    public PerfilMapeo Disposicion(bool vertical)
    {
        if (!vertical) return this;
        return Vertical ??= new PerfilMapeo { Nombre = Nombre, TeclaActivar = TeclaActivar, TeclaSalir = TeclaSalir, Opacidad = Opacidad };
    }

    [JsonIgnore] public bool Vacio => Joystick is not { Activo: true } && Camara is not { Activo: true } && Botones.Count == 0;

    /// <summary>Campos que esta versión de Ryses no usa: se conservan tal cual al guardar.</summary>
    [JsonExtensionData] public Dictionary<string, JsonElement>? Extra { get; set; }

    private static readonly JsonSerializerOptions Opciones = new()
    {
        PropertyNameCaseInsensitive = true, ReadCommentHandling = JsonCommentHandling.Skip, AllowTrailingCommas = true,
        NumberHandling = JsonNumberHandling.AllowReadingFromString, WriteIndented = true,
        Converters = { new EnteroFlexible(), new BoolFlexible() },
    };

    /// <summary>Último error al leer un perfil (para avisar en vez de seguir con un perfil vacío).</summary>
    public static string? UltimoError { get; private set; }

    public static PerfilMapeo? Cargar(string ruta)
    {
        UltimoError = null;
        try { return File.Exists(ruta) ? JsonSerializer.Deserialize<PerfilMapeo>(File.ReadAllText(ruta), Opciones) : null; }
        catch (Exception ex)
        {
            UltimoError = $"{Path.GetFileName(ruta)}: {ex.Message}";
            try { App.Registrar(new InvalidDataException("No se pudo leer el perfil " + ruta, ex)); } catch { }
            return null;
        }
    }

    /// <summary>
    /// Guarda el perfil. Antes de sobrescribir, deja una copia del archivo anterior en la carpeta "respaldos"
    /// (se conservan las 20 más nuevas de cada perfil): así ningún perfil se pierde por un error.
    /// </summary>
    public void Guardar(string ruta)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(ruta)!);
        try
        {
            if (File.Exists(ruta))
            {
                var carpeta = Path.Combine(Path.GetDirectoryName(ruta)!, "respaldos");
                Directory.CreateDirectory(carpeta);
                var nombre = Path.GetFileNameWithoutExtension(ruta);
                File.Copy(ruta, Path.Combine(carpeta, $"{nombre}_{DateTime.Now:yyyyMMdd_HHmmss}.json"), overwrite: true);
                foreach (var viejo in Directory.GetFiles(carpeta, nombre + "_*.json").OrderByDescending(f => f).Skip(20))
                    File.Delete(viejo);
            }
        }
        catch { }
        var tmp = ruta + ".tmp";
        File.WriteAllText(tmp, JsonSerializer.Serialize(this, Opciones));
        File.Move(tmp, ruta, overwrite: true);
    }

    public PerfilMapeo Clonar() => JsonSerializer.Deserialize<PerfilMapeo>(JsonSerializer.Serialize(this, Opciones), Opciones)!;

    /// <summary>Perfil inicial para empezar a mapear desde cero.</summary>
    public static PerfilMapeo Nuevo(string nombre) => new()
    {
        Nombre = nombre,
        Joystick = new JoystickMapeo
        {
            Cx = 0.13, Cy = 0.72, Radio = 0.04,
            Teclas = new() { ["W"] = new[] { 0d, -1 }, ["S"] = new[] { 0d, 1 }, ["A"] = new[] { -1d, 0 }, ["D"] = new[] { 1d, 0 } },
        },
        Camara = new CamaraMapeo(),
    };
}

public sealed class JoystickMapeo
{
    [JsonExtensionData] public Dictionary<string, JsonElement>? Extra { get; set; }
    [JsonPropertyName("activo")] public bool Activo { get; set; } = true;
    [JsonPropertyName("cx")] public double Cx { get; set; }
    [JsonPropertyName("cy")] public double Cy { get; set; }
    [JsonPropertyName("radius")] public double Radio { get; set; } = 0.03;
    [JsonPropertyName("keys")] public Dictionary<string, double[]> Teclas { get; set; } = new();
    [JsonPropertyName("oculto")] public bool Oculto { get; set; }
    /// <summary>Con dos direcciones opuestas a la vez (A + D) gana la última pulsada en vez de quedarse quieto.</summary>
    [JsonPropertyName("last_input_priority")] public bool UltimaGana { get; set; } = true;
    /// <summary>Tecla para caminar: mientras se mantiene, el joystick se mueve menos.</summary>
    [JsonPropertyName("walk_key")] public string TeclaCaminar { get; set; } = "";
    [JsonPropertyName("walk_factor")] public double FactorCaminar { get; set; } = 0.5;
}

public sealed class CamaraMapeo
{
    [JsonExtensionData] public Dictionary<string, JsonElement>? Extra { get; set; }
    [JsonPropertyName("activo")] public bool Activo { get; set; } = true;
    [JsonPropertyName("cx")] public double Cx { get; set; } = 0.75;
    [JsonPropertyName("cy")] public double Cy { get; set; } = 0.5;
    [JsonPropertyName("sensitivity_x")] public double SensX { get; set; } = 0.6;
    [JsonPropertyName("sensitivity_y")] public double SensY { get; set; } = 0.45;
    [JsonPropertyName("free_mouse_key")] public string TeclaMouseLibre { get; set; } = "Alt";
    [JsonPropertyName("invert_x")] public bool InvertirX { get; set; }
    [JsonPropertyName("invert_y")] public bool InvertirY { get; set; }
    [JsonPropertyName("zone_size")] public double Zona { get; set; } = 0.18;
    [JsonPropertyName("oculto")] public bool Oculto { get; set; }
    /// <summary>Liberar cursor: false = mientras se mantiene la tecla, true = una pulsada lo suelta y otra lo vuelve a tomar.</summary>
    /// <summary>Clic izquierdo dispara Y apunta: el dedo de la cámara se apoya en el botón de disparo y se arrastra desde ahí.</summary>
    [JsonPropertyName("aim_from_fire")] public bool ApuntarDesdeDisparo { get; set; } = true;
    /// <summary>DPI del mouse: la sensibilidad se calcula para 800 DPI y se ajusta sola a tu mouse.</summary>
    [JsonPropertyName("mouse_dpi")] public int Dpi { get; set; } = 800;
    /// <summary>Suavizado de la cámara 0–100 (0 = crudo). Reparte los saltos del mouse entre cuadros sin cambiar la sensibilidad.</summary>
    [JsonPropertyName("smoothing")] public double SuavizadoGuardado { get; set; } = 30;
    /// <summary>0–100. Los perfiles de otros programas lo guardan como fracción (0.1 = 10).</summary>
    [JsonIgnore]
    public int Suavizado
    {
        get => (int)Math.Round(Math.Clamp(SuavizadoGuardado is > 0 and < 1 ? SuavizadoGuardado * 100 : SuavizadoGuardado, 0, 100));
        set => SuavizadoGuardado = Math.Clamp(value, 0, 100);
    }
    [JsonPropertyName("free_mouse_toggle")] public bool MouseLibreAlternar { get; set; }
    /// <summary>Tecla de la mira (ADS). La tecla sigue tocando su botón; además cambia la sensibilidad.</summary>
    [JsonPropertyName("ads_key")] public string TeclaMira { get; set; } = "mouse_right";
    /// <summary>"toggle": cada pulsada entra/sale de la mira (como en Free Fire). "hold": solo mientras se mantiene.</summary>
    [JsonPropertyName("ads_mode")] public string ModoMira { get; set; } = "toggle";
    /// <summary>Multiplicador de sensibilidad con la mira puesta (1 = igual que sin mira).</summary>
    [JsonPropertyName("ads_sensitivity")] public double SensMira { get; set; } = 1.0;
    /// <summary>Teclas para subir/bajar la sensibilidad en plena partida.</summary>
    [JsonPropertyName("sens_up_key")] public string TeclaSensMas { get; set; } = "PageUp";
    [JsonPropertyName("sens_down_key")] public string TeclaSensMenos { get; set; } = "PageDown";
}

public sealed class BotonMapeo
{
    [JsonExtensionData] public Dictionary<string, JsonElement>? Extra { get; set; }
    [JsonPropertyName("key")] public string Tecla { get; set; } = "";
    [JsonPropertyName("x")] public double X { get; set; }
    [JsonPropertyName("y")] public double Y { get; set; }
    [JsonPropertyName("label")] public string? Etiqueta { get; set; }
    [JsonPropertyName("mode")] public string? Modo { get; set; }
    [JsonPropertyName("size")] public double Tamano { get; set; } = 30;
    [JsonPropertyName("repeat_ms")] public int RepetirMs { get; set; }
    [JsonPropertyName("x2")] public double X2 { get; set; }
    [JsonPropertyName("y2")] public double Y2 { get; set; }
    [JsonPropertyName("duration_ms")] public int DuracionMs { get; set; }
    [JsonPropertyName("sostener")] public bool Sostener { get; set; }
    [JsonPropertyName("oculto")] public bool Oculto { get; set; }

    /// <summary>Texto corto para la marca sobre la pantalla.</summary>
    [JsonIgnore]
    public string TextoTecla => Tecla.ToLowerInvariant() switch
    {
        "mouse_left" => "LMB",
        "mouse_right" => "RMB",
        "mouse_middle" => "MMB",
        "mouse_x1" => "X1",
        "mouse_x2" => "X2",
        "wheel_up" => "R↑",
        "wheel_down" => "R↓",
        "space" => "␣",
        "capslock" => "Caps",
        "oemcomma" => ",",
        "oemperiod" => ".",
        "leftshift" or "shift" => "Shift",
        _ => Tecla.Length > 5 ? Tecla[..5] : Tecla,
    };
}

/// <summary>Lee enteros aunque vengan con decimales o como texto ("0.1", 30.0): un perfil nunca debe fallar por eso.</summary>
internal sealed class EnteroFlexible : JsonConverter<int>
{
    public override int Read(ref Utf8JsonReader r, Type t, JsonSerializerOptions o)
    {
        if (r.TokenType == JsonTokenType.Number) return r.TryGetInt32(out var i) ? i : (int)Math.Round(Math.Clamp(r.GetDouble(), int.MinValue, int.MaxValue));
        if (r.TokenType == JsonTokenType.String && double.TryParse(r.GetString(), System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var d)) return (int)Math.Round(d);
        if (r.TokenType is JsonTokenType.True or JsonTokenType.False) return r.GetBoolean() ? 1 : 0;
        if (r.TokenType == JsonTokenType.Null) return 0;
        r.Skip();
        return 0;
    }
    public override void Write(Utf8JsonWriter w, int v, JsonSerializerOptions o) => w.WriteNumberValue(v);
}

/// <summary>Lee true/false aunque venga como 0/1 o como texto.</summary>
internal sealed class BoolFlexible : JsonConverter<bool>
{
    public override bool Read(ref Utf8JsonReader r, Type t, JsonSerializerOptions o) => r.TokenType switch
    {
        JsonTokenType.True => true,
        JsonTokenType.False => false,
        JsonTokenType.Number => r.GetDouble() != 0,
        JsonTokenType.String => r.GetString() is "1" or "true" or "True" or "sí" or "si",
        _ => false,
    };
    public override void Write(Utf8JsonWriter w, bool v, JsonSerializerOptions o) => w.WriteBooleanValue(v);
}
