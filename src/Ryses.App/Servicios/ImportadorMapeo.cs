using System.IO;
using System.Text.Json;

namespace Ryses.App;

/// <summary>
/// Importa controles de teclado desde una configuración de BlueStacks (.cfg) o un perfil de LyXel/Ryses (.json).
/// BlueStacks guarda las posiciones en % de la pantalla del juego: se pasan tal cual a 0–1.
/// </summary>
public static class ImportadorMapeo
{
    public sealed record Resultado(PerfilMapeo Perfil, int Controles, int Omitidos, string Detalle);

    public static Resultado Importar(string ruta)
    {
        var texto = File.ReadAllText(ruta);
        using var doc = JsonDocument.Parse(texto, new JsonDocumentOptions { AllowTrailingCommas = true, CommentHandling = JsonCommentHandling.Skip });
        var raiz = doc.RootElement;
        var nombre = Path.GetFileNameWithoutExtension(ruta);
        if (raiz.TryGetProperty("ControlSchemes", out var esquemas)) return DesdeBluestacks(raiz, esquemas, nombre);

        // Perfil de LyXel o de Ryses
        var p = PerfilMapeo.Cargar(ruta) ?? throw new InvalidDataException("El archivo no es un perfil de mapeo válido.");
        var n = p.Botones.Count + (p.Joystick is { Activo: true } ? 1 : 0) + (p.Camara is { Activo: true } ? 1 : 0);
        return new Resultado(p, n, 0, "Perfil de LyXel/Ryses");
    }

    private static Resultado DesdeBluestacks(JsonElement raiz, JsonElement esquemas, string nombre)
    {
        // Se usa el esquema marcado como seleccionado; si no hay, el primero editado; si no, el primero
        JsonElement? elegido = null;
        foreach (var e in esquemas.EnumerateArray())
            if (Bool(e, "Selected")) { elegido = e; break; }
        if (elegido == null)
            foreach (var e in esquemas.EnumerateArray())
                if (!Bool(e, "BuiltIn")) { elegido = e; break; }
        if (elegido == null)
            foreach (var e in esquemas.EnumerateArray()) { elegido = e; break; }
        if (elegido == null) throw new InvalidDataException("La configuración no tiene esquemas de control.");

        var traducciones = Traducciones(raiz);
        string Etiqueta(JsonElement c, string campo)
        {
            if (c.TryGetProperty("Guidance", out var g) && g.ValueKind == JsonValueKind.Object && g.TryGetProperty(campo, out var t) && t.ValueKind == JsonValueKind.String)
            {
                var en = t.GetString() ?? "";
                return traducciones.TryGetValue(en, out var es) ? es.Trim() : en;
            }
            return "";
        }

        var p = new PerfilMapeo { Nombre = nombre, AspectoOrigen = 16.0 / 9.0 };
        int n = 0, omitidos = 0;
        var tiposOmitidos = new HashSet<string>();
        foreach (var c in elegido.Value.GetProperty("GameControls").EnumerateArray())
        {
            var tipo = Texto(c, "Type");
            var x = Num(c, "X") / 100.0;
            var y = Num(c, "Y") / 100.0;
            switch (tipo)
            {
                case "Dpad":
                    p.Joystick = new JoystickMapeo
                    {
                        Cx = x, Cy = y,
                        Radio = Math.Clamp(Num(c, "XRadius") / 100.0 * 0.8, 0.012, 0.12),
                        Teclas = new Dictionary<string, double[]>(),
                        Oculto = !Bool(c, "ShowOnOverlay", true),
                    };
                    void Dir(string campo, double dx, double dy)
                    {
                        var k = Tecla(Texto(c, campo));
                        if (k != null) p.Joystick!.Teclas[k] = new[] { dx, dy };
                    }
                    Dir("KeyUp", 0, -1); Dir("KeyDown", 0, 1); Dir("KeyLeft", -1, 0); Dir("KeyRight", 1, 0);
                    n++;
                    break;

                case "Pan":
                    var sens = Num(c, "Sensitivity");
                    var sx = Math.Clamp(sens > 0 ? sens * 0.36 : 0.6, 0.1, 2);
                    p.Camara = new CamaraMapeo
                    {
                        Cx = x, Cy = y, SensX = Math.Round(sx, 2), SensY = Math.Round(sx * 0.7, 2),
                        Oculto = !Bool(c, "ShowOnOverlay", true),
                    };
                    var inicio = Tecla(Texto(c, "KeyStartStop"));
                    if (inicio != null && !inicio.StartsWith("mouse_")) p.TeclaActivar = inicio;
                    if (Bool(c, "IsShootOnClickEnabled") && c.TryGetProperty("LButtonX", out _))
                        p.Botones.Add(new BotonMapeo { Tecla = "mouse_left", X = Num(c, "LButtonX") / 100.0, Y = Num(c, "LButtonY") / 100.0, Modo = "hold", Etiqueta = Etiqueta(c, "KeyAction") is { Length: > 0 } a ? a : "Disparar" });
                    n++;
                    break;

                case "Tap":
                case "Tap Repeat":
                case "TapRepeat":
                    var tecla = Tecla(Texto(c, "Key"));
                    if (tecla == null) { omitidos++; break; }   // sin tecla de teclado (solo mando)
                    var raton = tecla.StartsWith("mouse_");
                    p.Botones.Add(new BotonMapeo
                    {
                        Tecla = tecla, X = x, Y = y,
                        Modo = tipo == "Tap" ? (raton ? "hold" : "tap") : "repeat",
                        RepetirMs = tipo == "Tap" ? 0 : Math.Max(40, (int)Num(c, "Delay", 120)),
                        Etiqueta = Etiqueta(c, "Key") is { Length: > 0 } e ? e : tecla,
                        Oculto = !Bool(c, "ShowOnOverlay", true),
                    });
                    n++;
                    break;

                case "Swipe":
                    var ts = Tecla(Texto(c, "Key"));
                    if (ts == null) { omitidos++; break; }
                    p.Botones.Add(new BotonMapeo { Tecla = ts, X = x, Y = y, X2 = Math.Clamp(x + 0.08, 0, 1), Y2 = y, Modo = "swipe", DuracionMs = 160, Etiqueta = Etiqueta(c, "Key") });
                    n++;
                    break;

                default:
                    omitidos++;
                    if (!string.IsNullOrEmpty(tipo)) tiposOmitidos.Add(tipo);
                    break;
            }
        }
        var detalle = $"BlueStacks · esquema «{Texto(elegido.Value, "Name")}»" + (tiposOmitidos.Count > 0 ? " · sin equivalente: " + string.Join(", ", tiposOmitidos) : "");
        return new Resultado(p, n, omitidos, detalle);
    }

    /// <summary>Nombre de tecla de BlueStacks → nombre que entiende el motor del mapeador de Ryses.</summary>
    public static string? Tecla(string? k)
    {
        if (string.IsNullOrWhiteSpace(k)) return null;
        k = k.Trim();
        if (k.StartsWith("Gamepad", StringComparison.OrdinalIgnoreCase) || k.Contains(" + ")) return null;
        return k switch
        {
            "MouseLButton" => "mouse_left",
            "MouseRButton" => "mouse_right",
            "MouseMButton" => "mouse_middle",
            "MouseXButton1" => "mouse_x1",
            "MouseXButton2" => "mouse_x2",
            "Escape" => "Escape",
            "Return" => "Enter",
            "LeftShift" or "RightShift" => "Shift",
            "LeftCtrl" or "RightCtrl" or "Control" => "Ctrl",
            "LeftAlt" or "RightAlt" => "Alt",
            "Capital" => "CapsLock",
            _ when k.Length == 2 && k[0] == 'D' && char.IsDigit(k[1]) => k[1].ToString(),
            _ => k,
        };
    }

    private static Dictionary<string, string> Traducciones(JsonElement raiz)
    {
        var d = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        if (raiz.TryGetProperty("Strings", out var s) && s.TryGetProperty("es-ES", out var es) && es.ValueKind == JsonValueKind.Object)
            foreach (var p in es.EnumerateObject())
                if (p.Value.ValueKind == JsonValueKind.String) d[p.Name] = p.Value.GetString() ?? p.Name;
        return d;
    }

    private static string Texto(JsonElement e, string campo) =>
        e.TryGetProperty(campo, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString() ?? "" : "";

    private static double Num(JsonElement e, string campo, double defecto = 0)
    {
        if (!e.TryGetProperty(campo, out var v)) return defecto;
        if (v.ValueKind == JsonValueKind.Number) return v.GetDouble();
        return v.ValueKind == JsonValueKind.String && double.TryParse(v.GetString(), System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var d) ? d : defecto;
    }

    private static bool Bool(JsonElement e, string campo, bool defecto = false) =>
        e.TryGetProperty(campo, out var v) ? v.ValueKind == JsonValueKind.True || (v.ValueKind != JsonValueKind.False && defecto) : defecto;
}
