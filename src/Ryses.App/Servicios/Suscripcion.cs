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

    /// <summary>True si hay una clave válida y sin vencer.</summary>
    public bool Activa { get => _activa; private set { if (Set(ref _activa, value)) { Avisar(nameof(Etiqueta)); Avisar(nameof(Inactiva)); } } }
    public bool Inactiva => !_activa;
    public string Plan { get => _plan; private set => Set(ref _plan, value); }
    public string Correo { get => _correo; private set => Set(ref _correo, value); }
    public DateTime? Vence { get => _vence; private set { if (Set(ref _vence, value)) Avisar(nameof(VenceTexto)); } }
    public string Mensaje { get => _mensaje; private set => Set(ref _mensaje, value); }
    public string Etiqueta => _activa ? "PLUS" : "GRATIS";
    public string VenceTexto => _vence is { } v ? v.ToString("dd/MM/yyyy") : "—";

    /// <summary>Comprueba una clave. Devuelve true y deja la suscripción activa si es válida.</summary>
    public bool Comprobar(string? clave)
    {
        var r = Validar(clave);
        Activa = r.ok;
        Plan = r.ok ? r.plan : "gratis";
        Correo = r.ok ? r.correo : "";
        Vence = r.ok ? r.vence : null;
        Mensaje = r.mensaje;
        return r.ok;
    }

    public void Quitar()
    {
        Activa = false; Plan = "gratis"; Correo = ""; Vence = null;
        Mensaje = "Clave quitada. Estás usando Ryses gratis.";
    }

    private static (bool ok, string plan, string correo, DateTime? vence, string mensaje) Validar(string? clave)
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
            if (vence is { } fin && fin < DateTime.Today)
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
