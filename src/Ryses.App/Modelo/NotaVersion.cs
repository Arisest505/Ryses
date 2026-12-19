using System.Text.Json.Serialization;

namespace Ryses.App;

/// <summary>Una entrada de la línea de tiempo de versiones de Ryses.</summary>
public sealed class NotaVersion : Observable
{
    [JsonPropertyName("version")] public string Version { get; set; } = "";
    [JsonPropertyName("fecha")] public string Fecha { get; set; } = "";
    [JsonPropertyName("titulo")] public string Titulo { get; set; } = "";
    [JsonPropertyName("cambios")] public List<string> Cambios { get; set; } = new();

    /// <summary>Microversiones que junta esta versión mediana (ej. "Incluye 0.1.1 a 0.1.6").</summary>
    [JsonIgnore] public string Incluye { get; set; } = "";

    /// <summary>True solo en la versión instalada: se muestra abierta.</summary>
    public bool EsActual { get; set; }

    private bool _expandido;
    /// <summary>Las versiones anteriores empiezan cerradas; se abren al pulsar el punto.</summary>
    public bool Expandido { get => _expandido; set => Set(ref _expandido, value); }
}
