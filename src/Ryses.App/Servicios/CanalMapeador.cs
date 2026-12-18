using System.Buffers.Binary;
using System.Collections.Concurrent;
using System.IO;
using System.Net.Sockets;

namespace Ryses.App;

/// <summary>
/// Canal "M" del puente: mismo camino de baja latencia que usaba el mapeador de LyXel.
/// Cada toque es un mensaje de 32 bytes con el formato inject-touch de scrcpy.
/// Se envía desde un hilo propio para no frenar los ganchos de teclado y mouse.
/// </summary>
public sealed class CanalMapeador : IDisposable
{
    public const int Escala = 10000;
    private readonly BlockingCollection<byte[]> _cola = new(new ConcurrentQueue<byte[]>(), 512);
    private TcpClient? _tcp;
    private NetworkStream? _red;
    private Thread? _hilo;
    private volatile bool _vivo;

    public bool Conectado => _vivo && _tcp is { Connected: true };
    public event Action<string>? Aviso;

    public async Task<bool> ConectarAsync(int puerto)
    {
        Cerrar();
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

    /// <summary>accion: 0 = bajar, 1 = subir, 2 = mover. x, y normalizados (0..1) tal como se ve la pantalla.</summary>
    public void Tocar(ulong puntero, byte accion, double x, double y)
    {
        if (!_vivo) return;
        var m = new byte[32];
        m[0] = 2;
        m[1] = accion;
        BinaryPrimitives.WriteUInt64BigEndian(m.AsSpan(2), puntero);
        BinaryPrimitives.WriteInt32BigEndian(m.AsSpan(10), (int)Math.Round(Math.Clamp(x, 0, 1) * Escala));
        BinaryPrimitives.WriteInt32BigEndian(m.AsSpan(14), (int)Math.Round(Math.Clamp(y, 0, 1) * Escala));
        BinaryPrimitives.WriteUInt16BigEndian(m.AsSpan(18), Escala);
        BinaryPrimitives.WriteUInt16BigEndian(m.AsSpan(20), Escala);
        BinaryPrimitives.WriteUInt16BigEndian(m.AsSpan(22), accion == 1 ? (ushort)0 : (ushort)0xFFFF);
        _cola.TryAdd(m);
    }

    private void Enviar()
    {
        foreach (var m in _cola.GetConsumingEnumerable())
        {
            var red = _red;
            if (!_vivo || red == null) continue;
            try { red.Write(m, 0, m.Length); }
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
        while (_cola.TryTake(out _)) { }
        try { _red?.Dispose(); } catch { }
        try { _tcp?.Dispose(); } catch { }
        _red = null; _tcp = null;
    }

    public void Dispose() => Cerrar();
}
