using System.Globalization;
using System.Windows;
using System.Windows.Data;

namespace Ryses.App;

/// <summary>Para grupos de RadioButton enlazados a un texto: marcado si el valor coincide con el parámetro.</summary>
public sealed class Igual : IValueConverter
{
    public object Convert(object? v, Type t, object? p, CultureInfo c) =>
        string.Equals(v?.ToString() ?? "", p?.ToString() ?? "", StringComparison.OrdinalIgnoreCase);
    public object ConvertBack(object? v, Type t, object? p, CultureInfo c) =>
        v is true ? p?.ToString() ?? "" : Binding.DoNothing;
}

public sealed class Visible : IValueConverter
{
    public bool Invertir { get; set; }
    public object Convert(object? v, Type t, object? p, CultureInfo c)
    {
        var b = v switch { bool x => x, int n => n != 0, string s => s.Length > 0, null => false, _ => true };
        return b ^ Invertir ? Visibility.Visible : Visibility.Collapsed;
    }
    public object ConvertBack(object? v, Type t, object? p, CultureInfo c) => Binding.DoNothing;
}

/// <summary>Porcentaje (0-100) a ancho en píxeles de la barra de progreso; parámetro = ancho total.</summary>
public sealed class Porcentaje : IValueConverter
{
    public object Convert(object? v, Type t, object? p, CultureInfo c)
    {
        var total = double.TryParse(p?.ToString(), NumberStyles.Float, CultureInfo.InvariantCulture, out var x) ? x : 100;
        var pct = v is int i ? i : v is double d ? d : 0;
        return Math.Clamp(pct, 0, 100) / 100.0 * total;
    }
    public object ConvertBack(object? v, Type t, object? p, CultureInfo c) => Binding.DoNothing;
}

/// <summary>Índice de alternancia → margen izquierdo escalonado (efecto cronograma).</summary>
public sealed class Escalon : IValueConverter
{
    public object Convert(object? v, Type t, object? p, CultureInfo c) => new Thickness((v is int i ? i : 0) * 16, 3, 0, 3);
    public object ConvertBack(object? v, Type t, object? p, CultureInfo c) => Binding.DoNothing;
}

/// <summary>bool → uno de dos textos ("si|no" en el parámetro).</summary>
public sealed class SiNo : IValueConverter
{
    public object Convert(object? v, Type t, object? p, CultureInfo c)
    {
        var partes = (p?.ToString() ?? "|").Split('|');
        return v is true ? partes[0] : partes.Length > 1 ? partes[1] : "";
    }
    public object ConvertBack(object? v, Type t, object? p, CultureInfo c) => Binding.DoNothing;
}

public static class Textos
{
    public static SiNo Si { get; } = new();
}
