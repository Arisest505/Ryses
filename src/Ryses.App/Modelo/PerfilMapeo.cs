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

    private static readonly JsonSerializerOptions Opciones = new() { PropertyNameCaseInsensitive = true, ReadCommentHandling = JsonCommentHandling.Skip, AllowTrailingCommas = true, NumberHandling = JsonNumberHandling.AllowReadingFromString, WriteIndented = true };

    public static PerfilMapeo? Cargar(string ruta)
    {
        try { return File.Exists(ruta) ? JsonSerializer.Deserialize<PerfilMapeo>(File.ReadAllText(ruta), Opciones) : null; }
        catch { return null; }
    }

    public void Guardar(string ruta)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(ruta)!);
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
    [JsonPropertyName("smoothing")] public int Suavizado { get; set; } = 30;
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
