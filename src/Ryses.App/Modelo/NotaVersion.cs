using System.Text.Json.Serialization;

namespace Ryses.App;

/// <summary>Una entrada de la línea de tiempo de versiones de Ryses.</summary>
public sealed class NotaVersion
{
    [JsonPropertyName("version")] public string Version { get; set; } = "";
    [JsonPropertyName("fecha")] public string Fecha { get; set; } = "";
    [JsonPropertyName("titulo")] public string Titulo { get; set; } = "";
    [JsonPropertyName("cambios")] public List<string> Cambios { get; set; } = new();

    /// <summary>Lo que esta versión añadió respecto a la anterior.</summary>
    public string Resumen => string.Join(" · ", Cambios);

    /// <summary>Para el tooltip: qué tiene la versión actual que esta no tenía.</summary>
    public string Comparacion { get; set; } = "";
}
