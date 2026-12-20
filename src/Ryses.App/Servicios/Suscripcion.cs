using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace Ryses.App;

/// <summary>
/// Ryses Plus: comprueba la clave de licencia sin internet.
/// La clave es "RYS1.&lt;datos&gt;.&lt;firma&gt;": los datos (correo, plan, vencimiento) van firmados con
/// ECDSA P-256 por el dueño de Ryses. La app solo lleva la clave PÚBLICA, así que nadie puede
/// fabricar claves válidas aunque lea el código. La clave privada nunca entra al repositorio.
/// </summary>
public sealed class Suscripcion : Observable
{
    // Clave pública de Ryses (SubjectPublicKeyInfo, P-256). Cambiarla invalida todas las claves emitidas.
    private const string ClavePublica =
        "MFkwEwYHKoZIzj0CAQYIKoZIzj0DAQcDQgAEkZXC0sND0rSGhUPFcF6fm/CRLAqsT9pXljuOBYKwBlOhL/Nix5lENnnEsWcpCVSsY45Yh9ARLwFhs0avqMgqQw==";

    private bool _activa;
    private string _plan = "gratis";
    private string _correo = "";
    private DateTime? _vence;
    private string _mensaje = "Estás usando Ryses gratis.";
    private DateTime? _inicioPrueba;
    private bool _pruebaUsada;

    private const string ClaveRegistro = @"Software\Ryses";

    private static string? LeerRegistro(string nombre)
    {
        try { using var k = Microsoft.Win32.Registry.CurrentUser.OpenSubKey(ClaveRegistro); return k?.GetValue(nombre) as string; } catch { return null; }
    }

    private static void EscribirRegistro(string nombre, string valor)
    {
        try { using var k = Microsoft.Win32.Registry.CurrentUser.CreateSubKey(ClaveRegistro); k?.SetValue(nombre, valor); } catch { }
    }

    private static DateTime? LeerFecha(string? t) => DateTime.TryParseExact(t, "yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture,
        System.Globalization.DateTimeStyles.None, out var d) ? d.Date : null;

    private static string Texto(DateTime d) => d.ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture);

    /// <summary>
    /// Fecha de hoy para Plus. Ryses recuerda la fecha más nueva que vio: si alguien atrasa el reloj de
    /// Windows, Plus no vuelve a la vida. Para pruebas, RYSES_PRUEBA_FECHA (yyyy-MM-dd) solo puede adelantar la fecha.
    /// </summary>
    public static DateTime Hoy
    {
        get
        {
            var hoy = DateTime.Today;
            var vista = LeerFecha(LeerRegistro("UltimaFecha"));
            if (vista is { } v && v > hoy && v <= hoy.AddYears(20)) hoy = v;
            else if (vista == null || hoy > vista) EscribirRegistro("UltimaFecha", Texto(hoy));
            if (LeerFecha(Environment.GetEnvironmentVariable("RYSES_PRUEBA_FECHA")) is { } prueba && prueba > hoy) hoy = prueba;
            return hoy;
        }
    }

    /// <summary>
    /// Código de esta PC (RYS-XXXX-XXXX-XXXX-XXXX). El cliente te lo manda y su clave se genera solo para su equipo:
    /// si comparte la clave, en otra PC no sirve. Sale del identificador de Windows del equipo, resumido con SHA-256.
    /// </summary>
    public static string CodigoEquipo { get; } = CalcularCodigoEquipo();

    private static string CalcularCodigoEquipo()
    {
        string? id = null;
        try
        {
            using var hklm = Microsoft.Win32.RegistryKey.OpenBaseKey(Microsoft.Win32.RegistryHive.LocalMachine, Microsoft.Win32.RegistryView.Registry64);
            using var k = hklm.OpenSubKey(@"SOFTWARE\Microsoft\Cryptography");
            id = k?.GetValue("MachineGuid") as string;
        }
        catch { }
        if (string.IsNullOrWhiteSpace(id)) id = Environment.MachineName;
        var h = SHA256.HashData(Encoding.UTF8.GetBytes("ryses-equipo|" + id.Trim().ToLowerInvariant()));
        const string letras = "ABCDEFGHJKLMNPQRSTUVWXYZ23456789";   // sin 0/O ni 1/I para dictarlo sin errores
        var sb = new StringBuilder("RYS");
        for (var i = 0; i < 16; i++) { if (i % 4 == 0) sb.Append('-'); sb.Append(letras[h[i] % letras.Length]); }
        return sb.ToString();
    }

    private static string Normalizar(string codigo) => new string(codigo.ToUpperInvariant().Where(char.IsLetterOrDigit).ToArray());

    /// <summary>Días de Ryses Plus completo al instalar.</summary>
    public const int DiasPrueba = 7;

    /// <summary>True si hay una clave válida y sin vencer.</summary>
    public bool Activa { get => _activa; private set { if (Set(ref _activa, value)) { Avisar(nameof(Etiqueta)); Avisar(nameof(Inactiva)); } } }
    public bool Inactiva => !_activa;
    public string Plan { get => _plan; private set => Set(ref _plan, value); }
    public string Correo { get => _correo; private set => Set(ref _correo, value); }
    public DateTime? Vence { get => _vence; private set { if (Set(ref _vence, value)) Avisar(nameof(VenceTexto)); } }
    public string Mensaje { get => _mensaje; private set => Set(ref _mensaje, value); }
    public string Etiqueta => !_activa ? "GRATIS" : EsPrueba ? "PRUEBA" : "PLUS";
    /// <summary>True mientras dura la prueba gratis (sin clave).</summary>
    public bool EsPrueba => _activa && _plan == "prueba";
    public string VenceTexto => _vence is { } v ? v.ToString("dd/MM/yyyy") : "—";

    /// <summary>Comprueba una clave. Devuelve true y deja la suscripción activa si es válida.</summary>
    public bool Comprobar(string? clave)
    {
        var hoy = Hoy;
        var r = Validar(clave, hoy);
        // Quien ya activó una clave no vuelve a la prueba gratis (ni al quitarla ni cuando vence)
        if (r.ok && !_pruebaUsada) { _pruebaUsada = true; EscribirRegistro("PruebaUsada", "1"); }
        if (!r.ok && !_pruebaUsada && _inicioPrueba is { } ini && hoy < ini.AddDays(DiasPrueba))
        {
            // Sin clave válida pero dentro de la prueba: Plus completo hasta que termine
            var fin = ini.AddDays(DiasPrueba);
            var dias = (int)Math.Ceiling((fin - hoy).TotalDays);
            var error = (clave ?? "").Trim().Length > 0 ? r.mensaje + " " : "";
            r = (true, "prueba", "Prueba gratis", fin, $"{error}Prueba gratis de Ryses Plus: te quedan {dias} día{(dias == 1 ? "" : "s")} (hasta el {fin:dd/MM/yyyy}).");
            Plan = "prueba";
            Activa = true; Correo = r.correo; Vence = r.vence; Mensaje = r.mensaje;
            Avisar(nameof(Etiqueta)); Avisar(nameof(EsPrueba));
            return false;   // la clave escrita no es válida, aunque Plus siga activo por la prueba
        }
        Activa = r.ok;
        Plan = r.ok ? r.plan : "gratis";
        Correo = r.ok ? r.correo : "";
        Vence = r.ok ? r.vence : null;
        Mensaje = r.mensaje;
        Avisar(nameof(Etiqueta)); Avisar(nameof(EsPrueba));
        return r.ok;
    }

    public void Quitar()
    {
        Activa = false; Plan = "gratis"; Correo = ""; Vence = null;
        Mensaje = "Clave quitada. Estás usando Ryses gratis.";
        Comprobar("");   // si la prueba sigue vigente, vuelve a ella
    }

    /// <summary>
    /// Fija el inicio de la prueba: el más antiguo entre el registro de Windows y la configuración
    /// (así borrar la configuración no reinicia la prueba). La primera vez empieza hoy.
    /// </summary>
    public void PrepararPrueba(Config cfg)
    {
        var hoy = Hoy;
        var fechas = new[] { LeerFecha(LeerRegistro("PruebaInicio")), LeerFecha(cfg.PruebaInicio) }.Where(d => d != null && d <= hoy).Select(d => d!.Value).ToList();
        var inicio = fechas.Count > 0 ? fechas.Min() : hoy;
        var texto = Texto(inicio);
        cfg.PruebaInicio = texto;
        EscribirRegistro("PruebaInicio", texto);
        _inicioPrueba = inicio;
        _pruebaUsada = LeerRegistro("PruebaUsada") == "1" || cfg.PruebaUsada;
        cfg.PruebaUsada = _pruebaUsada;
    }

    internal static (bool ok, string plan, string correo, DateTime? vence, string mensaje) Validar(string? clave, DateTime hoy)
    {
        clave = (clave ?? "").Trim();
        if (clave.Length == 0) return (false, "", "", null, "Estás usando Ryses gratis.");
        var partes = clave.Split('.');
        if (partes.Length != 3 || partes[0] != "RYS1") return (false, "", "", null, "La clave no tiene el formato de Ryses (RYS1.…).");
        try
        {
            var datos = DesdeBase64Url(partes[1]);
            var firma = DesdeBase64Url(partes[2]);
            using var ec = ECDsa.Create();
            ec.ImportSubjectPublicKeyInfo(Convert.FromBase64String(ClavePublica), out _);
            if (!ec.VerifyData(datos, firma, HashAlgorithmName.SHA256, DSASignatureFormat.IeeeP1363FixedFieldConcatenation))
                return (false, "", "", null, "La clave no es válida (la firma no coincide).");

            using var doc = JsonDocument.Parse(Encoding.UTF8.GetString(datos));
            var raiz = doc.RootElement;
            var plan = raiz.TryGetProperty("plan", out var p) ? p.GetString() ?? "plus" : "plus";
            var correo = raiz.TryGetProperty("correo", out var c) ? c.GetString() ?? "" : "";
            DateTime? vence = raiz.TryGetProperty("vence", out var v) && DateTime.TryParse(v.GetString(), out var f) ? f.Date : null;
            // Clave ligada a una PC: solo sirve en el equipo cuyo código se usó al generarla
            if (raiz.TryGetProperty("equipo", out var eq) && eq.GetString() is { Length: > 0 } equipo && Normalizar(equipo) != Normalizar(CodigoEquipo))
                return (false, plan, correo, vence, "Esta clave es de otra PC. Pide tu clave con el código de esta PC (está aquí abajo).");
            if (vence is { } fin && fin < hoy)
                return (false, plan, correo, vence, $"Tu Ryses Plus venció el {fin:dd/MM/yyyy}. Renueva para volver a usarlo.");
            return (true, plan, correo, vence, vence is { } h ? $"Ryses Plus activo hasta el {h:dd/MM/yyyy}." : "Ryses Plus activo.");
        }
        catch
        {
            return (false, "", "", null, "La clave está incompleta o dañada. Cópiala de nuevo.");
        }
    }

    private static byte[] DesdeBase64Url(string s)
    {
        s = s.Replace('-', '+').Replace('_', '/');
        s += (s.Length % 4) switch { 2 => "==", 3 => "=", _ => "" };
        return Convert.FromBase64String(s);
    }
}
