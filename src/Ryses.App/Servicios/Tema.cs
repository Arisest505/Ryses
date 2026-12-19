using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Effects;

namespace Ryses.App;

/// <summary>
/// Apariencia de Ryses: fondo (claro u oscuro tipo iPhone), color de los bordes y acentos, y color de los
/// componentes oscuros. Se aplica al abrir la app, antes de crear cualquier ventana: así todos los estilos
/// toman los colores elegidos. Cambiarlos pide reiniciar Ryses (tarda un segundo).
/// </summary>
public static class Tema
{
    public static readonly (string nombre, string hex)[] Acentos =
    {
        ("Rojo", "#E0313B"), ("Dorado", "#C8A24B"), ("Plata", "#B8BCC6"), ("Azul", "#3D8BFF"),
        ("Morado", "#9B5CFF"), ("Verde", "#2EBD7A"), ("Naranja", "#FF8A3D"), ("Rosa", "#FF4F9A"),
    };

    public static readonly (string nombre, string hex)[] Oscuros =
    {
        ("Negro", "#0D0D0F"), ("Grafito", "#1B1C21"), ("Azul noche", "#0D1424"), ("Vino", "#1C0B0F"),
    };

    public const string AcentoPredeterminado = "#E0313B";
    public const string OscuroPredeterminado = "#0D0D0F";

    public static Color Acento { get; private set; } = Hex(AcentoPredeterminado);
    public static Color AcentoClaro { get; private set; } = Aclarar(Hex(AcentoPredeterminado), 0.35);
    public static Color Oscuro { get; private set; } = Hex(OscuroPredeterminado);
    public static bool FondoOscuro { get; private set; } = true;
    /// <summary>Texto normal de la app: blanco en fondo oscuro, oscuro en fondo claro.</summary>
    public static Color Texto { get; private set; } = Color.FromRgb(0xF4, 0xF4, 0xF6);
    /// <summary>Texto que va encima de los componentes oscuros (blanco salvo que se elija un "negro" claro).</summary>
    public static Color SobreOscuro { get; private set; } = Colors.White;
    /// <summary>Texto que va encima del color de acento (botón principal, insignias).</summary>
    public static Color SobreAcento { get; private set; } = Colors.White;

    /// <summary>Luminancia relativa (0 = negro, 1 = blanco).</summary>
    public static double Luz(Color c)
    {
        static double L(byte v) { var x = v / 255.0; return x <= 0.03928 ? x / 12.92 : Math.Pow((x + 0.055) / 1.055, 2.4); }
        return 0.2126 * L(c.R) + 0.7152 * L(c.G) + 0.0722 * L(c.B);
    }

    /// <summary>Elige blanco u oscuro según cuál se lea mejor sobre el color dado.</summary>
    public static Color Contraste(Color fondo, Color oscuro) =>
        (1.05 / (Luz(fondo) + 0.05)) >= ((Luz(fondo) + 0.05) / (Luz(oscuro) + 0.05)) ? Colors.White : oscuro;

    public static Color Hex(string? hex, string? respaldo = null)
    {
        try { return (Color)ColorConverter.ConvertFromString(string.IsNullOrWhiteSpace(hex) ? respaldo ?? "#000000" : hex.Trim()); }
        catch { return (Color)ColorConverter.ConvertFromString(respaldo ?? "#000000"); }
    }

    public static bool EsHex(string? hex)
    {
        if (string.IsNullOrWhiteSpace(hex)) return false;
        try { ColorConverter.ConvertFromString(hex.Trim()); return hex.Trim().StartsWith('#'); }
        catch { return false; }
    }

    public static string AHex(Color c) => $"#{c.R:X2}{c.G:X2}{c.B:X2}";

    public static Color Aclarar(Color c, double t) =>
        Color.FromRgb((byte)(c.R + (255 - c.R) * t), (byte)(c.G + (255 - c.G) * t), (byte)(c.B + (255 - c.B) * t));

    public static Color ConAlfa(Color c, byte a) => Color.FromArgb(a, c.R, c.G, c.B);

    /// <summary>Color en formato COLORREF (0x00BBGGRR) para la barra de título de Windows.</summary>
    public static int Bgr(Color c) => c.R | (c.G << 8) | (c.B << 16);

    /// <summary>Lee la configuración y reemplaza los colores de la app. Llamar antes de crear ventanas.</summary>
    /// <summary>True si el color es uno de los de la lista (los colores propios son de Ryses Plus).</summary>
    public static bool EsDeLista(string? hex, bool acento) =>
        (acento ? Acentos : Oscuros).Any(c => string.Equals(c.hex, hex?.Trim(), StringComparison.OrdinalIgnoreCase));

    public static void Aplicar(Config cfg, bool plus = true)
    {
        // Sin Ryses Plus solo valen los colores de la lista; un color propio vuelve al predeterminado
        if (!plus && !EsDeLista(cfg.ColorAcento, true)) cfg.ColorAcento = AcentoPredeterminado;
        if (!plus && !EsDeLista(cfg.ColorOscuro, false)) cfg.ColorOscuro = OscuroPredeterminado;
        Acento = Hex(cfg.ColorAcento, AcentoPredeterminado);
        AcentoClaro = Aclarar(Acento, 0.35);
        Oscuro = Hex(cfg.ColorOscuro, OscuroPredeterminado);
        FondoOscuro = cfg.Apariencia != "claro";
        var oscuro2 = Aclarar(Oscuro, 0.06);
        var tintaOscura = Luz(Oscuro) < 0.2 ? Oscuro : Color.FromRgb(0x1A, 0x1A, 0x1F);
        Texto = FondoOscuro ? Color.FromRgb(0xF4, 0xF4, 0xF6) : tintaOscura;
        SobreOscuro = Contraste(Oscuro, Color.FromRgb(0x0D, 0x0D, 0x0F));
        SobreAcento = Contraste(Acento, tintaOscura);
        Poner("Sobre.Oscuro", SobreOscuro);
        foreach (var a in new[] { 0x80, 0x99, 0xB3 }) Poner($"Sobre.Oscuro.{a:X2}", ConAlfa(SobreOscuro, (byte)a));
        Poner("Sobre.Acento", SobreAcento);

        // Colores base
        Poner("C.Oro", Acento);
        Poner("C.OroClaro", AcentoClaro);
        Poner("C.Negro", Oscuro);
        Poner("C.Negro2", oscuro2);

        // Acentos (bordes, selección, iconos)
        Poner("Oro", Acento);
        Poner("OroClaro", AcentoClaro);
        Poner("OroSuave", ConAlfa(Acento, 0x29));
        Poner("Borde.Oro", ConAlfa(Acento, 0x8C));
        foreach (var a in new[] { 0x14, 0x17, 0x1F, 0x26, 0x33, 0x40, 0x59, 0x80, 0x8C, 0x99, 0xB3, 0xCC, 0xE6 })
            Poner($"Acento.{a:X2}", ConAlfa(Acento, (byte)a));
        PonerSombra("SombraOro", Acento);
        Poner("C.Acento.1A", ConAlfa(Acento, 0x1A));
        Poner("C.Acento.24", ConAlfa(Acento, 0x24));
        Poner("C.Perilla", FondoOscuro ? Color.FromRgb(0xB4, 0xB4, 0xBC) : Oscuro);

        // Componentes oscuros (cuadritos de iconos, tarjeta del iPhone, barra lateral del video)
        Poner("Negro", Oscuro);
        Poner("Negro2", oscuro2);
        Poner("Sup.Oscura", ConAlfa(Oscuro, 0xDB));
        Poner("Sup.Lateral", ConAlfa(Oscuro, 0xF2));

        if (FondoOscuro)
        {
            // Oscuro tipo iPhone: cristal oscuro translúcido, texto claro
            var vidrio = Color.FromRgb(0x24, 0x24, 0x2A);
            Poner("C.Texto", Color.FromRgb(0xF4, 0xF4, 0xF6));
            Poner("C.TextoSuave", Color.FromRgb(0xB4, 0xB4, 0xBC));
            Poner("C.Vidrio", ConAlfa(vidrio, 0xB3));
            Poner("C.Vidrio.D9", ConAlfa(vidrio, 0xD9));
            Poner("Tinta", Color.FromRgb(0xF4, 0xF4, 0xF6));
            Poner("C.Tinta", Color.FromRgb(0xF4, 0xF4, 0xF6));
            Poner("C.Gris", Color.FromRgb(0xA6, 0xA6, 0xAF));
            Poner("C.GrisClaro", Color.FromRgb(0x7A, 0x7A, 0x84));
            Poner("Sup.Barra", ConAlfa(vidrio, 0x73));
            Poner("Sup.Tarjeta", ConAlfa(vidrio, 0x80));
            Poner("Gris", Color.FromRgb(0xA6, 0xA6, 0xAF));
            Poner("GrisClaro", Color.FromRgb(0x7A, 0x7A, 0x84));
            Poner("Sup.App", ConAlfa(vidrio, 0x59));
            Poner("Sup.Control", ConAlfa(vidrio, 0xA6));
            Poner("Borde.Claro", Color.FromArgb(0x2E, 0xFF, 0xFF, 0xFF));
            Poner("Linea", Color.FromArgb(0x1F, 0xFF, 0xFF, 0xFF));
            foreach (var a in new[] { 0x66, 0x99, 0xB3, 0xCC, 0xD9, 0xE6, 0xF2, 0xF5, 0xFF })
                Poner($"Vidrio.{a:X2}", ConAlfa(vidrio, (byte)Math.Min(0xE6, a * 0.8)));
            foreach (var a in new[] { 0x0D, 0x1A, 0x1F, 0x26, 0x33, 0x40 })
                Poner($"Tinte.{a:X2}", Color.FromArgb((byte)a, 0xFF, 0xFF, 0xFF));
        }
        else
        {
            Poner("C.Texto", tintaOscura);
            Poner("Tinta", tintaOscura);
            Poner("C.Tinta", tintaOscura);
            foreach (var a in new[] { 0x0D, 0x1A, 0x1F, 0x26, 0x33, 0x40 })
                Poner($"Tinte.{a:X2}", ConAlfa(Oscuro, (byte)a));
        }
    }

    /// <summary>Reemplaza un color o pincel en el diccionario donde está definido (antes de que se use).</summary>
    private static void Poner(string clave, Color c)
    {
        foreach (var d in Diccionarios(Application.Current.Resources))
        {
            if (!d.Contains(clave)) continue;
            switch (d[clave])
            {
                case SolidColorBrush b when !b.IsFrozen: b.Color = c; break;
                case SolidColorBrush: d[clave] = new SolidColorBrush(c); break;
                case Color: d[clave] = c; break;
            }
        }
    }

    private static void PonerSombra(string clave, Color c)
    {
        foreach (var d in Diccionarios(Application.Current.Resources))
            if (d.Contains(clave) && d[clave] is DropShadowEffect s)
                d[clave] = new DropShadowEffect { BlurRadius = s.BlurRadius, ShadowDepth = s.ShadowDepth, Opacity = s.Opacity, Color = c };
    }

    private static IEnumerable<ResourceDictionary> Diccionarios(ResourceDictionary raiz)
    {
        yield return raiz;
        foreach (var m in raiz.MergedDictionaries)
            foreach (var d in Diccionarios(m))
                yield return d;
    }
}
