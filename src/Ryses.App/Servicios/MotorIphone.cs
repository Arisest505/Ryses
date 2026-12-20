using System.Diagnostics;
using System.IO;
using System.Text.Json;

namespace Ryses.App;

/// <summary>Evento del puente iPhone (una línea JSON de puente_iphone.py).</summary>
public record EventoMotor(string Tipo, Dictionary<string, string> Datos)
{
    public string? this[string clave] => Datos.TryGetValue(clave, out var v) ? v : null;
}

/// <summary>
/// Dueño único del proceso puente_iphone.py.
/// Incluye: backoff exponencial, circuit breaker Legacy→New,
/// apagado ordenado sin bloquear la interfaz y medición de latencia por ping.
/// </summary>
public sealed class MotorIphone
{
    private static readonly int[] Backoff = { 1, 2, 4, 8, 16, 30 };
    private const int UmbralCircuito = 2;
    private const int VentanaCircuito = 90;

    private readonly SemaphoreSlim _cierre = new(1, 1);
    private Process? _proc;
    private StreamWriter? _stdin;
    private bool _deseado;
    private int _intento;
    private readonly List<DateTime> _caidas = new();
    private CancellationTokenSource? _ping;
    private readonly Stopwatch _reloj = Stopwatch.StartNew();

    public string Modo { get; private set; } = "nuevo";
    public bool Registros { get; set; } = true;
    public bool EnMarcha => _proc is { HasExited: false };
    public bool Conectado { get; private set; }

    public event Action<EventoMotor>? Evento;
    public event Action<string>? Aviso;
    /// <summary>Avisa a la app cuando el circuit breaker cambia Legacy → Main.</summary>
    public event Action<string>? ModoCambiado;
    public event Action<double>? Latencia;
    /// <summary>Cuadros por segundo que el iPhone mandó de verdad (antes de decodificar) y paquetes perdidos en ese segundo.</summary>
    public event Action<int, int, double>? FpsIphone;
    /// <summary>Se rindió tras varios intentos seguidos: Ryses queda en pausa hasta que el usuario reanude.</summary>
    public event Action? Agotado;
    private const int MaxIntentos = 6;

    public void Iniciar(string modo)
    {
        Modo = modo is "legacy" ? "legacy" : "nuevo";
        _deseado = true;
        _intento = 0;
        Lanzar();
    }

    public void CambiarModo(string modo)
    {
        var nuevo = modo is "legacy" ? "legacy" : "nuevo";
        var cambio = nuevo != Modo;
        Modo = nuevo;
        if (cambio) ModoCambiado?.Invoke(Modo);
        if (_deseado) _ = ReiniciarAsync();
    }

    public async Task ReiniciarAsync()
    {
        await DetenerProcesoAsync();
        if (_deseado) Lanzar();
    }

    public async Task DetenerAsync()
    {
        _deseado = false;
        await DetenerProcesoAsync();
    }

    public bool Enviar(string comando)
    {
        var w = _stdin;
        if (w == null || !EnMarcha) return false;
        try { w.WriteLine(comando); return true; } catch { return false; }
    }

    private void Lanzar()
    {
        if (EnMarcha || _cierre.CurrentCount == 0 || !_deseado) return;
        if (!File.Exists(Rutas.Python) || !File.Exists(Rutas.Motor)) { Aviso?.Invoke("No se encontró el motor del iPhone. Vuelve a instalar Ryses."); return; }
        var psi = new ProcessStartInfo
        {
            FileName = Rutas.Python,
            Arguments = $"-X utf8 -u \"{Rutas.Motor}\"",
            WorkingDirectory = Path.GetDirectoryName(Rutas.Motor)!,
            UseShellExecute = false,
            CreateNoWindow = true,
            StandardOutputEncoding = System.Text.Encoding.UTF8,
            StandardErrorEncoding = System.Text.Encoding.UTF8,
            StandardInputEncoding = new System.Text.UTF8Encoding(false),
            RedirectStandardInput = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
        };
        psi.Environment["RYSES_IPHONE_VIDEO"] = Modo;
        psi.Environment["RYSES_REGISTROS"] = Registros ? "1" : "0";
        psi.Environment["PYTHONUNBUFFERED"] = "1";
        psi.Environment["PYTHONIOENCODING"] = "utf-8";

        var p = new Process { StartInfo = psi, EnableRaisingEvents = true };
        try { p.Start(); }
        catch (Exception ex)
        {
            Aviso?.Invoke("No se pudo iniciar el motor del iPhone: " + ex.Message);
            ProgramarReintento();
            return;
        }
        _proc = p;
        _stdin = p.StandardInput;
        _stdin.AutoFlush = true;
        p.Exited += (_, _) => AlSalir(p);
        if (p.HasExited) { AlSalir(p); return; }
        _ = LeerAsync(p);
        _ = Task.Run(async () => { try { while (await p.StandardError.ReadLineAsync() is { } l) { if (l.Contains("Error")) Aviso?.Invoke(l.Trim()); } } catch { } });
        Aviso?.Invoke($"Motor iniciado · modo {(Modo == "legacy" ? "Legacy" : "Main")}");
    }

    private async Task LeerAsync(Process p)
    {
        try
        {
            while (await p.StandardOutput.ReadLineAsync() is { } linea)
            {
                if (string.IsNullOrWhiteSpace(linea)) continue;
                var ev = Parsear(linea);
                if (ev == null) continue;
                if (!ReferenceEquals(p, _proc)) return;
                Procesar(ev);
                Evento?.Invoke(ev);
            }
        }
        catch (Exception ex) { Aviso?.Invoke("Lectura del motor: " + ex.Message); }
    }

    private static EventoMotor? Parsear(string linea)
    {
        try
        {
            using var doc = JsonDocument.Parse(linea);
            var datos = new Dictionary<string, string>();
            string tipo = "?";
            foreach (var prop in doc.RootElement.EnumerateObject())
            {
                if (prop.Name == "e") { tipo = prop.Value.GetString() ?? "?"; continue; }
                datos[prop.Name] = prop.Value.ValueKind == JsonValueKind.String ? prop.Value.GetString() ?? "" : prop.Value.GetRawText();
            }
            return new EventoMotor(tipo, datos);
        }
        catch { return null; }
    }

    private void Procesar(EventoMotor ev)
    {
        switch (ev.Tipo)
        {
            case "listo":
                Conectado = true;
                _intento = 0;
                _caidas.Clear();
                IniciarPing();
                break;
            case "pong":
                if (double.TryParse(ev["t"], System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var t0))
                    Latencia?.Invoke(_reloj.Elapsed.TotalMilliseconds - t0);
                break;
            case "fps_iphone":
                if (int.TryParse(ev["fps"], out var fps))
                    FpsIphone?.Invoke(fps, int.TryParse(ev["perdidos"], out var perdidos) ? perdidos : 0,
                        double.TryParse(ev["mbps"], System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var mbps) ? mbps : -1);
                break;
            case "video_estado":
            case "video_aviso":
                // El modo elegido se respeta: se avisa, pero Ryses nunca cambia a Main por su cuenta.
                if (Modo == "legacy" && ev["codigo"] == "IOS-VIDEO-DRIVER")
                    Aviso?.Invoke("Falta preparar esta PC para Legacy (Conexión → Preparar esta PC). Ryses sigue en Legacy");
                else if (Modo == "legacy" && ev["codigo"] == "IOS-VIDEO-SIN-CUADROS")
                    Aviso?.Invoke("Legacy sigue seleccionado: desbloquea el iPhone, revisa el cable y pulsa Reintentar");
                break;
            case "desconectado":
            case "error":
                Conectado = false;
                RegistrarCaida();
                break;
        }
    }

    private void IniciarPing()
    {
        _ping?.Cancel();
        var cts = _ping = new CancellationTokenSource();
        _ = Task.Run(async () =>
        {
            while (!cts.IsCancellationRequested && Conectado)
            {
                Enviar("p " + _reloj.Elapsed.TotalMilliseconds.ToString("F1", System.Globalization.CultureInfo.InvariantCulture));
                try { await Task.Delay(2000, cts.Token); } catch { break; }
            }
        });
    }

    private void RegistrarCaida()
    {
        var ahora = DateTime.UtcNow;
        _caidas.RemoveAll(t => (ahora - t).TotalSeconds > VentanaCircuito);
        _caidas.Add(ahora);
        if (Modo == "legacy" && _caidas.Count >= UmbralCircuito)
        {
            Aviso?.Invoke("Legacy sigue seleccionado y falla: revisa el cable, desbloquea el iPhone y pulsa Reintentar");
            _caidas.Clear();
        }
    }

    private void AlSalir(Process p)
    {
        if (!ReferenceEquals(p, _proc)) return;
        Conectado = false;
        _ping?.Cancel();
        _proc = null; _stdin = null;
        if (_deseado)
        {
            RegistrarCaida();
            ProgramarReintento();
        }
    }

    private void ProgramarReintento()
    {
        if (!_deseado) return;
        if (Modo == "legacy")
        {
            _deseado = false;
            Aviso?.Invoke("Legacy se detuvo. Pulsa Reconectar para iniciar otra sesión.");
            Agotado?.Invoke();
            return;
        }
        if (_intento >= MaxIntentos)
        {
            _deseado = false;
            Aviso?.Invoke($"El motor falló {MaxIntentos} veces seguidas; queda en pausa");
            Agotado?.Invoke();
            return;
        }
        var espera = Backoff[Math.Min(_intento, Backoff.Length - 1)];
        _intento++;
        Aviso?.Invoke($"El motor se detuvo; reintento en {espera} s");
        _ = Task.Delay(TimeSpan.FromSeconds(espera)).ContinueWith(_ => { if (_deseado && !EnMarcha) Lanzar(); });
    }

    private async Task DetenerProcesoAsync()
    {
        await _cierre.WaitAsync();
        try { await CerrarProcesoAsync(); }
        finally { _cierre.Release(); }
    }

    private async Task CerrarProcesoAsync()
    {
        var p = _proc;
        _proc = null;
        _ping?.Cancel();
        Conectado = false;
        if (p == null) return;
        try { _stdin?.WriteLine("q"); } catch { }
        _stdin = null;
        await Task.Run(() =>
        {
            try { if (!p.WaitForExit(8500)) p.Kill(entireProcessTree: true); } catch { }
        });
    }

    /// <summary>Cierre sincrónico para el evento Closing de la ventana.</summary>
    public void DetenerYa()
    {
        _deseado = false;
        var p = _proc; _proc = null;
        if (p == null) return;
        try { _stdin?.WriteLine("q"); } catch { }
        try { if (!p.WaitForExit(8500)) p.Kill(entireProcessTree: true); } catch { }
    }
}
