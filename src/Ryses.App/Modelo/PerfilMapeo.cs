using System.IO;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace Ryses.App;

/// <summary>Perfil del mapeador (mismo formato JSON v2 que guarda LyXel en mapper_profiles_iphone).</summary>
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

    /// <summary>Campos de LyXel que Ryses no usa: se conservan tal cual al guardar.</summary>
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
        "space" => "␣",
        "capslock" => "Caps",
        "oemcomma" => ",",
        "oemperiod" => ".",
        "leftshift" or "shift" => "Shift",
        _ => Tecla.Length > 5 ? Tecla[..5] : Tecla,
    };
}
