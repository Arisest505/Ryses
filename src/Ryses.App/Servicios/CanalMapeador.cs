using System.Buffers.Binary;
using System.IO;
using System.Net.Sockets;

namespace Ryses.App;

/// <summary>
/// Canal "M" del puente: camino de baja latencia para los toques del mapeador.
/// Cada toque es un mensaje de 32 bytes con el formato inject-touch de scrcpy.
/// Se envía desde un hilo propio para no frenar los ganchos de teclado y mouse.
/// </summary>
public sealed class CanalMapeador : IDisposable
{
    public const int Escala = 10000;
    private TcpClient? _tcp;
    private NetworkStream? _red;
    private Thread? _hilo;
    private volatile bool _vivo;

    private bool _android;
    private int _ancho = Escala, _alto = Escala;
    public void DimensionAndroid(int ancho, int alto) { _ancho = Math.Clamp(ancho, 1, 65535); _alto = Math.Clamp(alto, 1, 65535); }
    public bool Conectado => _vivo && _tcp is { Connected: true };
    public event Action<string>? Aviso;

    public async Task<bool> ConectarAsync(int puerto)
    {
        Cerrar();
        _android = false;
        try
        {
            var tcp = new TcpClient { NoDelay = true };
            await tcp.ConnectAsync("127.0.0.1", puerto).WaitAsync(TimeSpan.FromSeconds(3));
            var red = tcp.GetStream();
            red.WriteByte((byte)'M');
            red.Flush();
            var saludo = new byte[1];
            red.ReadTimeout = 3000;
            if (await red.ReadAsync(saludo).AsTask().WaitAsync(TimeSpan.FromSeconds(3)) != 1)
            {
                tcp.Dispose();
                Aviso?.Invoke("El puente no aceptó el mapeador");
                return false;
            }
            _tcp = tcp; _red = red; _vivo = true;
            if (_hilo == null)
            {
                _hilo = new Thread(Enviar) { IsBackground = true, Name = "ryses-mapeador", Priority = ThreadPriority.AboveNormal };
                _hilo.Start();
            }
            return true;
        }
        catch (Exception ex)
        {
            Aviso?.Invoke("No se pudo abrir el canal del mapeador: " + ex.Message);
            return false;
        }
    }

    public async Task<bool> ConectarAndroidAsync(int puerto)
    {
        Cerrar(); _android = true;
        var tcp = new TcpClient { NoDelay = true };
        try {
            await tcp.ConnectAsync("127.0.0.1", puerto).WaitAsync(TimeSpan.FromSeconds(3));
            var red = tcp.GetStream();
            var saludo = new byte[1];
            if (await red.ReadAsync(saludo).AsTask().WaitAsync(TimeSpan.FromSeconds(3)) != 1 || saludo[0] != 0) throw new IOException("Canal Android no disponible");
            _tcp = tcp; _red = red; _vivo = true;
            if (_hilo == null) { _hilo = new Thread(Enviar) { IsBackground = true, Name = "ryses-mapeador" }; _hilo.Start(); }
            _ = Task.Run(async () => { try { var datos = new byte[4096]; while (await red.ReadAsync(datos) > 0) { } } catch { } finally { if (ReferenceEquals(_tcp, tcp)) _vivo = false; } });
            return true;
        } catch { tcp.Dispose(); return false; }
    }

    private struct Toque { public ulong Puntero; public byte Accion; public double X, Y; }
    private readonly object _cerrojo = new();
    private List<Toque> _pendientes = new(64);
    private List<Toque> _enviando = new(64);
    private readonly AutoResetEvent _hay = new(false);

    /// <summary>
    /// accion: 0 = bajar, 1 = subir, 2 = mover. x, y normalizados (0..1) tal como se ve la pantalla.
    /// Bajar y subir nunca se descartan. Los movimientos de un mismo dedo que aún no salieron se fusionan
    /// en el último: con un mouse de 1000 Hz no se acumula retraso y se manda siempre la posición más nueva.
    /// </summary>
    public void Tocar(ulong puntero, byte accion, double x, double y)
    {
        if (!_vivo) return;
        lock (_cerrojo)
        {
            if (accion == 2)
            {
                for (var i = _pendientes.Count - 1; i >= 0; i--)
                {
                    if (_pendientes[i].Puntero != puntero) continue;
                    if (_pendientes[i].Accion == 2) { _pendientes[i] = new Toque { Puntero = puntero, Accion = 2, X = x, Y = y }; return; }
                    break;
                }
            }
            _pendientes.Add(new Toque { Puntero = puntero, Accion = accion, X = x, Y = y });
        }
        _hay.Set();
    }

    /// <summary>Suelta los dedos indicados (los que no estén apoyados los ignora el puente).</summary>
    public void Soltar(IEnumerable<ulong> punteros)
    {
        foreach (var p in punteros) Tocar(p, 1, 0, 0);
    }

    private void Escribir(Span<byte> m, in Toque t)
    {
        var ancho = _android ? _ancho : Escala; var alto = _android ? _alto : Escala;
        m[0] = 2;
        m[1] = t.Accion;
        BinaryPrimitives.WriteUInt64BigEndian(m[2..], t.Puntero);
        BinaryPrimitives.WriteInt32BigEndian(m[10..], (int)Math.Round(Math.Clamp(t.X, 0, 1) * (_android ? ancho - 1 : ancho)));
        BinaryPrimitives.WriteInt32BigEndian(m[14..], (int)Math.Round(Math.Clamp(t.Y, 0, 1) * (_android ? alto - 1 : alto)));
        BinaryPrimitives.WriteUInt16BigEndian(m[18..], (ushort)ancho);
        BinaryPrimitives.WriteUInt16BigEndian(m[20..], (ushort)alto);
        BinaryPrimitives.WriteUInt16BigEndian(m[22..], t.Accion == 1 ? (ushort)0 : (ushort)0xFFFF);
        m[24..32].Clear();
    }

    private void Enviar()
    {
        var buf = new byte[32 * 64];
        while (true)
        {
            _hay.WaitOne();
            lock (_cerrojo) { (_pendientes, _enviando) = (_enviando, _pendientes); }
            if (_enviando.Count == 0) continue;
            var red = _red;
            if (!_vivo || red == null) { _enviando.Clear(); continue; }
            if (buf.Length < _enviando.Count * 32) buf = new byte[_enviando.Count * 32 * 2];
            for (var i = 0; i < _enviando.Count; i++) Escribir(buf.AsSpan(i * 32, 32), _enviando[i]);
            var largo = _enviando.Count * 32;
            _enviando.Clear();
            try { red.Write(buf, 0, largo); }   // todo lo pendiente en una sola escritura
            catch (Exception ex) when (ex is IOException or ObjectDisposedException or InvalidOperationException or SocketException)
            {
                if (_vivo) Aviso?.Invoke("Se cerró el canal del mapeador");
                _vivo = false;
            }
        }
    }

    public void Cerrar()
    {
        _vivo = false;
        lock (_cerrojo) _pendientes.Clear();
        try { _red?.Dispose(); } catch { }
        try { _tcp?.Dispose(); } catch { }
        _red = null; _tcp = null;
    }

    public void Dispose() => Cerrar();
}
