using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace Ryses.App;

/// <summary>Icono de trazo sobre una caja de 24×24; con Aro=true se dibuja dentro de un círculo de borde dorado.</summary>
public class Icono : Control
{
    static Icono() => DefaultStyleKeyProperty.OverrideMetadata(typeof(Icono), new FrameworkPropertyMetadata(typeof(Icono)));

    // Sin trazo indicado, el icono usa el color de texto del tema (blanco en oscuro, negro en claro).
    // SetCurrentValue no pisa lo que pongan los estilos, plantillas o disparadores.
    public Icono()
    {
        if (Application.Current?.TryFindResource("Tinta") is Brush tinta) SetCurrentValue(TrazoProperty, tinta);
    }

    public static readonly DependencyProperty DatosProperty = DependencyProperty.Register(nameof(Datos), typeof(Geometry), typeof(Icono));
    public static readonly DependencyProperty TrazoProperty = DependencyProperty.Register(nameof(Trazo), typeof(Brush), typeof(Icono), new FrameworkPropertyMetadata(new SolidColorBrush(Color.FromRgb(0x1A, 0x1A, 0x1F))));
    public static readonly DependencyProperty TamanoProperty = DependencyProperty.Register(nameof(Tamano), typeof(double), typeof(Icono), new FrameworkPropertyMetadata(18.0));
    public static readonly DependencyProperty GrosorProperty = DependencyProperty.Register(nameof(Grosor), typeof(double), typeof(Icono), new FrameworkPropertyMetadata(2.0));

    public Geometry? Datos { get => (Geometry?)GetValue(DatosProperty); set => SetValue(DatosProperty, value); }
    public Brush Trazo { get => (Brush)GetValue(TrazoProperty); set => SetValue(TrazoProperty, value); }
    public double Tamano { get => (double)GetValue(TamanoProperty); set => SetValue(TamanoProperty, value); }
    public double Grosor { get => (double)GetValue(GrosorProperty); set => SetValue(GrosorProperty, value); }
}

/// <summary>Propiedades adjuntas para los estilos: icono y descripción de un control.</summary>
public static class Ui
{
    public static readonly DependencyProperty IcoProperty = DependencyProperty.RegisterAttached("Ico", typeof(Geometry), typeof(Ui), new FrameworkPropertyMetadata(null, FrameworkPropertyMetadataOptions.None));
    public static Geometry? GetIco(DependencyObject o) => (Geometry?)o.GetValue(IcoProperty);
    public static void SetIco(DependencyObject o, Geometry? v) => o.SetValue(IcoProperty, v);

    public static readonly DependencyProperty VeloProperty = DependencyProperty.RegisterAttached("Velo", typeof(Brush), typeof(Ui), new FrameworkPropertyMetadata(null));
    public static Brush? GetVelo(DependencyObject o) => (Brush?)o.GetValue(VeloProperty);
    public static void SetVelo(DependencyObject o, Brush? v) => o.SetValue(VeloProperty, v);

    public static readonly DependencyProperty DescProperty = DependencyProperty.RegisterAttached("Desc", typeof(string), typeof(Ui), new FrameworkPropertyMetadata(null));
    public static string? GetDesc(DependencyObject o) => (string?)o.GetValue(DescProperty);
    public static void SetDesc(DependencyObject o, string? v) => o.SetValue(DescProperty, v);
}
