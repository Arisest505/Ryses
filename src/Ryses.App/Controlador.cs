using System.Collections.ObjectModel;
using System.Diagnostics;
using System.IO;
using System.Text.Json;
using System.Windows;
using System.Windows.Threading;

namespace Ryses.App;

public class PasoVM : Observable
{
    private string _estado = "pendiente";
    private string _detalle = "";
    public PasoVM(string codigo, string nombre) { Codigo = codigo; Nombre = nombre; }
    public string Codigo { get; }
    public string Nombre { get; }
    public string Estado { get => _estado; set { if (Set(ref _estado, value)) Avisar(nameof(Etiqueta)); } }
    public string Detalle { get => _detalle; set => Set(ref _detalle, value); }
    public string Etiqueta => Estado switch { "ok" => "listo", "esperando" => "en curso", "falta" => "revisar", _ => "pendiente" };
}

public record Registro(string Hora, string Texto, string Tipo);

/// <summary>Estado de toda la app; las vistas se enlazan a este objeto (DataContext).</summary>
public sealed class Controlador : Observable
{
    private readonly Dispatcher _ui = Application.Current?.Dispatcher ?? Dispatcher.CurrentDispatcher;

    public Config Config { get; }
    public ObservableCollection<Perfil> Perfiles { get; }
    public MotorIphone Iphone { get; } = new();
    public Android Android { get; } = new();
    /// <summary>Ryses Plus (funciones para suscriptores).</summary>
    public Suscripcion Plus { get; } = new();

    public ObservableCollection<PasoVM> Pasos { get; } = new()
    {
        new("IOS-AMDS", "Servicio de Apple"),
        new("IOS-USB", "iPhone conectado"),
        new("IOS-LOCK", "Desbloqueado"),
        new("IOS-TRUST", "Confiar en esta PC"),
        new("IOS-VERSION", "iOS 17.4 o más nuevo"),
        new("IOS-DEVMODE", "Modo desarrollador"),
        new("IOS-DDI", "Imagen de desarrollador"),
        new("IOS-BRIDGE", "Túnel del control"),
        new("IOS-TOUCH", "Control táctil"),
    };
    private static IEnumerable<PasoVM> PasosIphone() => new PasoVM[] { new("IOS-AMDS","Servicio de Apple"), new("IOS-USB","iPhone conectado"), new("IOS-LOCK","Desbloqueado"), new("IOS-TRUST","Confiar en esta PC"), new("IOS-VERSION","iOS compatible"), new("IOS-DEVMODE","Modo desarrollador"), new("IOS-DDI","Imagen de desarrollador"), new("IOS-BRIDGE","Túnel del control"), new("IOS-TOUCH","Control táctil") };
    private static IEnumerable<PasoVM> PasosAndroid() => new PasoVM[] { new("ANDROID-ADB","Servicio ADB"), new("ANDROID-USB","Android detectado"), new("ANDROID-AUTH","Depuración autorizada"), new("ANDROID-VIDEO","Imagen y control") };
    public ObservableCollection<Registro> Registros { get; } = new();
    public ObservableCollection<DispositivoAndroid> Dispositivos { get; } = new();
    public ObservableCollection<string> Codificadores { get; } = new();
    public ObservableCollection<string> PerfilesMapeador { get; } = new();

    private Perfil _perfil;
    private string _estado = "Listo para conectar";
    private string _fase = "detenido";   // detenido | conectando | conectado | transmitiendo | error
    private string _dispositivo = "Sin dispositivo";
    private string _resolucion = "";
    private string _latencia = "—";
    private double _latenciaMs;
    private string _fps = "—";
    private string _bateria = "";
    private int _noLeidos;
    private int _progreso;
    private string _resolucionAndroid = "Sin detectar";
    private string _dpiAndroid = "Sin detectar";
    private string _avisoMapeador = "";
    private readonly List<double> _serie = new();
    private bool _abrirPendiente;
    private int _puertoVideo;
    private SesionJuego? _juego;
    private DateTime _ultimoCuadro = DateTime.MinValue;
    private DateTime _ultimaRecuperacion = DateTime.MinValue;
    private DispatcherTimer? _vigia;
    private readonly List<DateTime> _recuperaciones = new();
    private bool _pausado;
    private readonly List<double> _muestras = new();
    private DateTime _inicioConexion = DateTime.Now;
    private DateTime _ultimoPaso = DateTime.Now;

    public Controlador()
    {
        Config = Almacen.CargarConfig();
        if (!EsIphone) { Pasos.Clear(); foreach (var paso in PasosAndroid()) Pasos.Add(paso); }
        var perfiles = Almacen.CargarPerfiles();
        Perfiles = new ObservableCollection<Perfil>(perfiles);
        _perfil = Perfiles.FirstOrDefault(p => p.Nombre == Config.PerfilActivo) ?? Perfiles[0];

        Iphone.Registros = Config.RegistrosDetallados;
        Iphone.ModoCambiado += modo => _ui.BeginInvoke(() =>
        {
            if (Config.VideoIphone == modo) return;
            Config.VideoIphone = modo;
            Avisar(nameof(Config));
            Guardar();
        });
        Iphone.Evento += ev => _ui.BeginInvoke(() => AlEvento(ev));
        Iphone.Aviso += t => _ui.BeginInvoke(() => Anotar(t, "motor"));
        Iphone.Latencia += ms => _ui.BeginInvoke(() => { if (EsIphone) AlLatencia(ms); });
        Iphone.FpsIphone += (f, perdidos, mbps) => _ui.BeginInvoke(() => { if (EsIphone) AlFpsIphone(f, perdidos, mbps); });
        Iphone.Agotado += () => _ui.BeginInvoke(() =>
        {
            if (!EsIphone || _mantenimiento) return;
            _pausado = true; _abrirPendiente = false;
            Fase = "pausado";
            Estado = "En pausa · revisa el cable y pulsa Reanudar";
            Avisar(nameof(Pausado)); Avisar(nameof(TextoPausa)); Avisar(nameof(EnSesion)); Avisar(nameof(TextoBotonInicio));
        });
        Android.Salida += t => _ui.BeginInvoke(() => Anotar(t, "android"));
        Android.Fps += f => _ui.BeginInvoke(() => { if (!EsIphone) { Fps = f + " fps"; Agregar(f); } });
        Android.SesionTerminada += () => _ui.BeginInvoke(() => { if (EsIphone || Android.SesionActiva) return; Fase = "detenido"; Estado = "Sesión de Android cerrada"; Fps = "—"; });
        CargarMapeador();
        Plus.Comprobar(Config.Licencia);
        // Si Plus venció, los perfiles y colores de Plus vuelven a los normales
        if (_perfil.EsPlus && !Plus.Activa) { _perfil = Perfiles.FirstOrDefault(p => !p.EsPlus) ?? _perfil; Config.PerfilActivo = _perfil.Nombre; }
        // Legacy (alta calidad) es de Plus en iOS 27 o más nuevo
        if (Config.VideoIphone == "legacy" && !LegacyPermitido)
        {
            Config.VideoIphone = "nuevo";
            _ui.BeginInvoke(() => Ventanas.Dialogo.Informar("Conexión en Main", "Legacy requiere Plus en iOS 27 o posterior. Conecta tu iPhone para comprobar su versión."));
        }
        _revisionInicial = EsIphone ? RevisarLegacyAsync() : Task.CompletedTask;

        // Plus se revisa también con la app abierta: si vence (o se quita la clave) los beneficios se van al momento
        _plusAntes = Plus.Activa;
        Plus.PropertyChanged += (_, e) => { if (e.PropertyName == nameof(Suscripcion.Activa)) _ui.BeginInvoke(AlCambiarPlus); };
        var revisarPlus = new DispatcherTimer(DispatcherPriority.Background, _ui) { Interval = TimeSpan.FromMinutes(5) };
        revisarPlus.Tick += (_, _) => RevisarPlus();
        revisarPlus.Start();
        Microsoft.Win32.SystemEvents.TimeChanged += (_, _) => _ui.BeginInvoke(RevisarPlus);
        Microsoft.Win32.SystemEvents.PowerModeChanged += (_, e) => { if (e.Mode == Microsoft.Win32.PowerModes.Resume) _ui.BeginInvoke(RevisarPlus); };
    }

    private bool _plusAntes;

    /// <summary>Se avisa cuando Plus termina con la app abierta, con la lista de lo que cambió.</summary>
    public event Action<List<string>, bool>? PlusTerminado;

    /// <summary>Vuelve a comprobar la clave (o la prueba) con la fecha de hoy.</summary>
    public void RevisarPlus()
    {
        if (Plus.Activa) Plus.Comprobar(Config.Licencia);
    }

    private void AlCambiarPlus()
    {
        var antes = _plusAntes;
        _plusAntes = Plus.Activa;
        if (Plus.Activa || !antes) return;
        var cambios = QuitarBeneficiosPlus(out var reiniciar);
        Anotar(Plus.Mensaje.Length > 0 ? Plus.Mensaje : "Tu Ryses Plus terminó. Estás usando Ryses gratis.", "aviso");
        PlusTerminado?.Invoke(cambios, reiniciar);
    }

    /// <summary>
    /// Sin Plus: todo vuelve a lo de Ryses gratis (perfil, Legacy, colores, fondo, mapeos).
    /// Devuelve qué cambió; reiniciar = los colores necesitan volver a abrir Ryses.
    /// </summary>
    public List<string> QuitarBeneficiosPlus(out bool reiniciar)
    {
        var cambios = new List<string>();
        reiniciar = false;
        if (_perfil.EsPlus)
        {
            var normal = Perfiles.FirstOrDefault(p => !p.EsPlus) ?? _perfil;
            _perfil = normal; Config.PerfilActivo = normal.Nombre;
            Avisar(nameof(Perfil)); Avisar(nameof(Comando));
            cambios.Add($"Perfil de rendimiento: vuelve a «{normal.Nombre}»");
        }
        if (Config.VideoIphone == "legacy" && !LegacyPermitido)
        {
            CambiarModoIphone("nuevo");
            cambios.Add("Conexión: Legacy (alta calidad) pasa a Main");
        }
        if (!Tema.EsDeLista(Config.ColorAcento, true) || !Tema.EsDeLista(Config.ColorOscuro, false))
        {
            if (!Tema.EsDeLista(Config.ColorAcento, true)) Config.ColorAcento = Tema.AcentoPredeterminado;
            if (!Tema.EsDeLista(Config.ColorOscuro, false)) Config.ColorOscuro = Tema.OscuroPredeterminado;
            reiniciar = true;
            cambios.Add("Colores propios: vuelven a los de Ryses (al reiniciar)");
        }
        if (Config.Fondo == "degradado") cambios.Add("Fondo degradado: vuelve al fondo normal");
        if (!string.IsNullOrWhiteSpace(Config.ImagenFondo)) cambios.Add("Imagen de fondo: se oculta");
        if (PerfilesMapeador.Count > 1) cambios.Add($"Mapeo: te quedas con «{MapeoActual}»; cambiar a otro pide Plus");
        cambios.Add("Imagen: sesiones de 60 minutos, marca Ryses y suavizado básico");
        Guardar();
        return cambios;
    }

    /// <summary>Devuelve el iPhone a los controladores de Apple tras usar Legacy.</summary>
    public async Task RestaurarAppleAsync()
    {
        if (_mantenimiento) return;
        _mantenimiento = true;
        try
        {
            _abrirPendiente = false;
            _juego?.Cerrar();
            await Iphone.DetenerAsync();
            Fase = "detenido";
            Estado = "Conexión detenida. Pulsa conectar al terminar.";
            var ok = await PreparadorLegacy.EjecutarAsync("restaurar");
            Anotar(ok == true ? "Revisión terminada. Reconecta el cable y verifica Dispositivos Apple." :
                   ok == null ? "Cancelaste el permiso de Windows" : "No se pudo restaurar; revisa el registro del ayudante",
                   ok == true ? "ok" : "aviso");
        }
        catch (Exception ex) { Anotar("Restaurar Apple: " + ex.Message, "aviso"); }
        finally { _mantenimiento = false; }
    }

    /// <summary>Legacy da ~4 veces más calidad que Main. Es de Ryses Plus, salvo en iOS 17–26,
    /// donde es el único modo con imagen y queda gratis.</summary>
    public bool LegacyPermitido => Plus.Activa || (Config.IosMayor >= 17 && Config.IosMayor < 27);

    /// <summary>La PC ya está preparada para Legacy (ayudante autorizado una vez).</summary>
    public bool LegacyPreparado { get => _legacyPreparado; private set { if (Set(ref _legacyPreparado, value)) Avisar(nameof(TextoLegacyPreparado)); } }
    private bool _legacyPreparado;
    public string TextoLegacyPreparado => LegacyPreparado
        ? "Esta PC está lista: Ryses pone el driver solo cada vez que entras en Legacy."
        : "Falta preparar esta PC. Se autoriza una sola vez con permiso de administrador.";

    private readonly Task _revisionInicial;
    private bool _mantenimiento, _apagando;
    public async Task RevisarLegacyAsync() => LegacyPreparado = await PreparadorLegacy.PreparadaAsync();

    /// <summary>Prepara (o quita) el driver de Legacy. Windows pide permiso de administrador.</summary>
    public async Task PrepararLegacyAsync(bool quitar = false)
    {
        if (_mantenimiento) return;
        _mantenimiento = true;
        try
        {
            _abrirPendiente = false;
            _juego?.Cerrar();
            await Iphone.DetenerAsync();
            Fase = "detenido";
            Estado = "Conexión detenida. Pulsa conectar al terminar.";
            var ok = await PreparadorLegacy.EjecutarAsync(quitar ? "quitar" : "instalar");
            if (ok == null) { Anotar("Cancelaste el permiso de Windows; no se cambió nada", "aviso"); return; }
            await RevisarLegacyAsync();
            if (quitar) Anotar(ok == true ? "Se quitó la preparación de Legacy de esta PC" : "No se pudo quitar todo; revisa el registro del ayudante", ok == true ? "ok" : "aviso");
            else Anotar(ok == true && LegacyPreparado ? "Esta PC quedó lista para Legacy (alta calidad)" : "No se pudo preparar la PC para Legacy", ok == true && LegacyPreparado ? "ok" : "aviso");
        }
        catch (Exception ex) { Anotar("Preparar Legacy: " + ex.Message, "aviso"); }
        finally { _mantenimiento = false; }
    }

    // ------------------------------------------------------------------ Propiedades enlazables
    public Perfil Perfil
    {
        get => _perfil;
        set
        {
            if (value == null) return;
            // Gama Alta, Modo Ligero y Máxima Calidad son de Ryses Plus
            if (value.EsPlus && !Plus.Activa)
            {
                Anotar($"«{value.Nombre}» es un perfil de Ryses Plus. Actívalo en Ryses Plus para usarlo.", "aviso");
                _ui.BeginInvoke(() => Avisar(nameof(Perfil)));   // la lista vuelve a marcar el perfil actual
                return;
            }
            if (Set(ref _perfil, value)) { Config.PerfilActivo = value.Nombre; Avisar(nameof(Comando)); }
        }
    }
    public string Estado { get => _estado; set => Set(ref _estado, value); }
    public string Fase { get => _fase; set { if (Set(ref _fase, value)) { Avisar(nameof(EnSesion)); Avisar(nameof(TextoBotonInicio)); } } }
    /// <summary>Hay imagen en pantalla o se está esperando para mostrarla.</summary>
    public bool EnSesion => (_juego?.Abierta ?? false) || _abrirPendiente;
    public string TextoBotonInicio => EnSesion ? "CERRAR IMAGEN" : EsIphone ? "VER MI IPHONE" : "VER MI ANDROID";
    public SesionJuego Juego => _juego ??= CrearJuego();
    public bool Pausado => _pausado;
    public string TextoPausa => _pausado ? "Reanudar" : "Pausar";
    public int PuertoVideo => _puertoVideo;
    public string ComandoIphone => Transmision.Comando(_puertoVideo, Perfil);
    public string Dispositivo { get => _dispositivo; set => Set(ref _dispositivo, value); }
    public string Resolucion { get => _resolucion; set => Set(ref _resolucion, value); }
    public string Latencia { get => _latencia; set => Set(ref _latencia, value); }
    public double LatenciaMs { get => _latenciaMs; set => Set(ref _latenciaMs, value); }
    public string Fps { get => _fps; set => Set(ref _fps, value); }
    public string Bateria { get => _bateria; set => Set(ref _bateria, value); }
    public int NoLeidos { get => _noLeidos; set => Set(ref _noLeidos, value); }
    public int Progreso { get => _progreso; set => Set(ref _progreso, value); }
    public string ResolucionAndroid { get => _resolucionAndroid; set => Set(ref _resolucionAndroid, value); }
    public string DpiAndroid { get => _dpiAndroid; set => Set(ref _dpiAndroid, value); }
    public string AvisoMapeador { get => _avisoMapeador; set => Set(ref _avisoMapeador, value); }
    public IReadOnlyList<double> Serie => _serie;
    public string Comando => Android.Comando(Perfil, Config);
    public bool EsIphone => Config.Plataforma == "iphone";

    // Información solo dice si cada parte está lista: ni rutas ni nombres de lo que hay por dentro
    public string EstadoMotorIphone => File.Exists(Rutas.Motor) ? "Listo" : "No encontrado";
    public string EstadoEjecutor => Rutas.Scrcpy != null ? "Listo" : "No encontrado";
    public string EstadoAndroid => Rutas.Adb != null ? "Listo" : "Próximamente";
    public string EstadoProyecto => Directory.Exists(Rutas.Raiz) ? "Listo" : "No encontrado";
    public string EstadoPerfiles => $"{Perfiles.Count} perfiles · {PerfilesMapeador.Count} de mapeo";
    public string RutaDatos => Almacen.Carpeta;

    // ------------------------------------------------------------------ Ryses gratis: 1 perfil de mapeo

    /// <summary>El perfil de mapeo que usa Ryses gratis (el elegido, o el primero que haya).</summary>
    public string MapeoActual => string.IsNullOrWhiteSpace(Config.MapeadorPerfil) ? PerfilesMapeador.FirstOrDefault() ?? "" : Config.MapeadorPerfil;

    /// <summary>Gratis se juega con un solo perfil de mapeo; Plus (o la prueba) tiene ilimitados.</summary>
    public bool PuedeCrearMapeo()
    {
        if (Plus.Activa || PerfilesMapeador.Count == 0) return true;
        Anotar("Ryses gratis usa 1 perfil de mapeo. Con Ryses Plus tienes perfiles ilimitados.", "aviso");
        return false;
    }

    public bool PuedeCambiarMapeo(string nombre)
    {
        if (Plus.Activa || nombre == MapeoActual) return true;
        Anotar($"Ryses gratis usa 1 perfil de mapeo («{MapeoActual}»). Con Ryses Plus cambias entre todos.", "aviso");
        return false;
    }
    public string VersionCorta => "V " + (typeof(Controlador).Assembly.GetName().Version?.ToString(3) ?? "0.0.3");
    public string Version => "Ryses " + VersionCorta;

    /// <summary>Línea de tiempo de versiones (versiones.json en la raíz del proyecto).</summary>
    public IReadOnlyList<NotaVersion> Notas { get; } = CargarNotas();

    /// <summary>
    /// Notas de versión agrupadas: solo se muestran versiones medianas (0.1.0, 0.2.0…) y mayores (1.0.0…).
    /// Las microversiones (0.1.1, 0.1.2…) se juntan dentro de su versión mediana. Ver docs/REGLAS_VERSIONADO.md.
    /// </summary>
    private static IReadOnlyList<NotaVersion> CargarNotas()
    {
        try
        {
            var ruta = Path.Combine(Rutas.Raiz, "versiones.json");
            if (!File.Exists(ruta)) return Array.Empty<NotaVersion>();
            var lista = JsonSerializer.Deserialize<List<NotaVersion>>(File.ReadAllText(ruta)) ?? new();
            var actual = typeof(Controlador).Assembly.GetName().Version ?? new System.Version(0, 0, 0);
            static System.Version V(string s) => System.Version.TryParse(s, out var v) ? v : new System.Version(0, 0, 0);

            var grupos = new List<NotaVersion>();
            foreach (var g in lista.GroupBy(n => (V(n.Version).Major, V(n.Version).Minor))
                                   .OrderByDescending(g => g.Key.Major).ThenByDescending(g => g.Key.Minor))
            {
                var notas = g.OrderByDescending(n => V(n.Version)).ToList();   // la más nueva primero
                var ultima = notas[0];
                var cambios = notas.SelectMany(n => n.Cambios).Distinct(StringComparer.OrdinalIgnoreCase).Take(10).ToList();
                var micros = notas.Select(n => V(n.Version).Build).Where(b => b > 0).OrderBy(b => b).ToList();
                var esActual = actual.Major == g.Key.Major && actual.Minor == g.Key.Minor;
                grupos.Add(new NotaVersion
                {
                    Version = $"{g.Key.Major}.{g.Key.Minor}.0",
                    Fecha = ultima.Fecha,
                    Titulo = ultima.Titulo,
                    Cambios = cambios,
                    Incluye = micros.Count > 0 ? $"Incluye {g.Key.Major}.{g.Key.Minor}.{micros[0]} a {g.Key.Major}.{g.Key.Minor}.{micros[^1]}" : "",
                    EsActual = esActual,
                    Expandido = esActual,   // la versión instalada se ve siempre abierta
                });
            }
            return grupos;
        }
        catch { return Array.Empty<NotaVersion>(); }
    }

    public event Action? SerieCambio;

    public async void CambiarPlataforma(string p)
    {
        p = p == "android" ? "android" : "iphone";
        if (Config.Plataforma == p) return;
        if (_mantenimiento) return;
        _mantenimiento = true;
        _abrirPendiente = false;
        _juego?.Cerrar();
        Config.Plataforma = p;
        try { await Iphone.DetenerAsync(); } finally { _mantenimiento = false; }
        _puertoVideo = 0; _pausado = false;
        Fase = "detenido"; Estado = "Listo para conectar"; Dispositivo = "Sin dispositivo"; Fps = Latencia = "-"; Progreso = 0;
        Pasos.Clear();
        if (EsIphone) foreach (var paso in PasosIphone()) Pasos.Add(paso);
        else foreach (var paso in PasosAndroid()) Pasos.Add(paso);
        Avisar(nameof(Pausado)); Avisar(nameof(TextoPausa)); Avisar(nameof(EnSesion));
        _serie.Clear();
        SerieCambio?.Invoke();
        Avisar(nameof(EsIphone)); Avisar(nameof(Metrica)); Avisar(nameof(MetricaUnidad)); Avisar(nameof(MetricaTitulo)); Avisar(nameof(TextoBotonInicio));
        CargarMapeador();
        Guardar();
        if (EsIphone) Precalentar(); else await DetectarDispositivos();
    }

    public void RefrescarComando() => Avisar(nameof(Comando));

    // ------------------------------------------------------------------ Sesión
    public void Alternar()
    {
        if (EnSesion) _ = Detener(); else Iniciar();
    }

    private SesionJuego CrearJuego()
    {
        var j = new SesionJuego(this);
        j.Cambio += () =>
        {
            Avisar(nameof(EnSesion)); Avisar(nameof(TextoBotonInicio));
            if (j.Abierta)
            {
                if (Fase != "transmitiendo") Fase = "abriendo";
            }
            else if (Fase is "transmitiendo" or "abriendo") { Fase = EsIphone && Iphone.Conectado ? "conectado" : "detenido"; Fps = "—"; Estado = EsIphone && Iphone.Conectado ? "Conectado · listo para ver" : "Detenido"; }
        };
        return j;
    }

    /// <summary>
    /// Arranca el puente apenas se abre Ryses (el iPhone queda siempre enchufado): así, al pulsar
    /// INICIAR la imagen aparece al instante.
    /// </summary>
    public void Precalentar()
    {
        if (!EsIphone) { _ = DetectarDispositivos(); return; }
        // Legacy cambia la configuración USB. Solo activarlo a petición del usuario.
        if (Config.ConectarAlAbrir && Config.VideoIphone != "legacy" && !Iphone.EnMarcha && !_pausado) ConectarMotor();
    }

    /// <summary>
    /// PAUSA: cierra la imagen y apaga el puente por completo, sin reintentos en segundo plano.
    /// Nada vuelve a conectarse hasta pulsar Reanudar (o "Ver mi iPhone").
    /// </summary>
    public async Task AlternarPausa()
    {
        if (_pausado)
        {
            _pausado = false;
            Avisar(nameof(Pausado)); Avisar(nameof(TextoPausa));
            Anotar("Reanudado", "info");
            if (EsIphone) ConectarMotor(); else await IniciarAndroidAsync();
            return;
        }
        _pausado = true;
        _abrirPendiente = false;
        _juego?.Cerrar();
        if (EsIphone) await Iphone.DetenerAsync(); else Android.DetenerScrcpy();
        _puertoVideo = 0;
        foreach (var paso in Pasos) { paso.Estado = "pendiente"; paso.Detalle = ""; }
        Progreso = 0;
        Fase = "pausado";
        Estado = "En pausa · no se está usando el iPhone";
        Latencia = "—"; Fps = "—";
        Anotar("En pausa: Ryses dejó de conectarse al iPhone", "info");
        Avisar(nameof(Pausado)); Avisar(nameof(TextoPausa)); Avisar(nameof(EnSesion)); Avisar(nameof(TextoBotonInicio));
    }

    private async void ConectarMotor()
    {
        await _revisionInicial;
        if (!EsIphone || _apagando || _pausado || Iphone.EnMarcha || _mantenimiento) return;
        if (Config.VideoIphone == "legacy" && !LegacyPreparado)
        {
            _abrirPendiente = false;
            Fase = "detenido";
            Estado = "En Conexión, pulsa Preparar esta PC y vuelve a conectar.";
            Avisar(nameof(TextoBotonInicio));
            return;
        }
        foreach (var p in Pasos) { p.Estado = "pendiente"; p.Detalle = ""; }
        Progreso = 0;
        _puertoVideo = 0;
        _inicioConexion = _ultimoPaso = DateTime.Now;
        _muestras.Clear();
        RegistrarTiempo("INICIO conexión (modo " + Config.VideoIphone + ")");
        Fase = "conectando";
        Estado = "Preparando el iPhone…";
        Iphone.Registros = Config.RegistrosDetallados;
        Iphone.Iniciar(Config.VideoIphone);
    }

    public void Iniciar()
    {
        Guardar();
        if (_pausado) { _pausado = false; Avisar(nameof(Pausado)); Avisar(nameof(TextoPausa)); }
        if (_mantenimiento || Juego.Abierta || _abrirPendiente) return;
        if (!EsIphone) { _ = IniciarAndroidAsync(); return; }
        if (_puertoVideo > 0 && Iphone.EnMarcha)
        {
            AbrirImagen();
            return;
        }
        _abrirPendiente = true;
        Avisar(nameof(EnSesion)); Avisar(nameof(TextoBotonInicio));
        if (!Iphone.EnMarcha) ConectarMotor();
        else
        {
            if (Fase == "error") Iphone.Enviar("r");
            Estado = "Esperando la imagen del iPhone…";
        }
    }

    private async Task IniciarAndroidAsync()
    {
        if (!Android.Disponible || !Android.ScrcpyDisponible)
        {
            Fase = "error"; Estado = "Falta el motor de Android. Reinstala Ryses.";
            Anotar(Estado, "aviso"); return;
        }
        _abrirPendiente = true; Fase = "conectando";
        await DetectarDispositivos();
        if (EsIphone || _pausado || !_abrirPendiente) return;
        _abrirPendiente = false;
        Avisar(nameof(EnSesion)); Avisar(nameof(TextoBotonInicio));
        if (!Dispositivos.Any(d => d.Serial == Config.Serial && d.Estado == "device"))
        {
            Fase = "error"; Estado = "Conecta y desbloquea Android, acepta la depuración USB y vuelve a detectar.";
            Anotar(Estado, "aviso"); return;
        }
        Fase = "abriendo"; Estado = "Iniciando la imagen de Android.";
        if (!Juego.Abrir(0)) { Fase = "error"; Estado = "No se pudo iniciar la imagen de Android."; }
    }

    private void AbrirImagen()
    {
        _abrirPendiente = false;
        RegistrarTiempo("ABRIR imagen");
        _ultimoCuadro = DateTime.Now;   // margen para que lleguen los primeros cuadros
        IniciarVigia();
        if (!Juego.Abrir(_puertoVideo)) { Fase = "error"; Estado = "No se pudo abrir la imagen"; }
        else Estado = "Esperando imagen en la PC…";
        Avisar(nameof(EnSesion)); Avisar(nameof(TextoBotonInicio));
    }

    /// <summary>Cierra la imagen. El puente sigue listo para volver a abrirla al instante.</summary>
    public Task Detener()
    {
        _abrirPendiente = false;
        if (_juego?.Abierta == true) _juego.Cerrar();
        Fase = EsIphone && Iphone.Conectado ? "conectado" : (EsIphone && Iphone.EnMarcha ? "conectando" : "detenido");
        Estado = EsIphone && Iphone.Conectado ? "Conectado · listo para ver" : "Detenido";
        Fps = "—";
        Avisar(nameof(EnSesion)); Avisar(nameof(TextoBotonInicio));
        return Task.CompletedTask;
    }

    /// <summary>
    /// Si la imagen está abierta pero el iPhone deja de mandar cuadros (otra conexión se quedó con
    /// el video, el iPhone se bloqueó…), se pide al puente que reconecte y la imagen se reabre sola.
    /// </summary>
    private void IniciarVigia()
    {
        if (_vigia != null) return;
        _vigia = new DispatcherTimer(DispatcherPriority.Background, _ui) { Interval = TimeSpan.FromSeconds(2) };
        _vigia.Tick += (_, _) =>
        {
            if (!EsIphone || _juego?.Abierta != true || _pausado) return;
            var ahora = DateTime.Now;
            // Un iPhone con la pantalla quieta manda pocos cuadros: solo se actúa tras 15 s sin ninguno
            if (ahora - _ultimoCuadro < TimeSpan.FromSeconds(15) || ahora - _ultimaRecuperacion < TimeSpan.FromSeconds(30)) return;
            if (Config.VideoIphone == "legacy")
            {
                _ultimaRecuperacion = ahora;
                Estado = "Legacy sin cuadros. Desbloquea el iPhone o pulsa Reconectar.";
                Fase = "abriendo";
                Anotar(Estado, "aviso");
                return;
            }
            _recuperaciones.RemoveAll(t => ahora - t > TimeSpan.FromMinutes(5));
            if (_recuperaciones.Count >= 2)
            {
                _ultimaRecuperacion = ahora;
                Anotar("La imagen sigue sin llegar. Usa Reconectar o Pausar si no estás usando el iPhone.", "aviso");
                return;
            }
            _recuperaciones.Add(ahora);
            _ultimaRecuperacion = ahora;
            Anotar("El iPhone dejó de mandar imagen; reconectando…", "aviso");
            Fps = "—";
            _juego.Cerrar();
            _abrirPendiente = true;
            _puertoVideo = 0;
            Estado = "Reconectando la imagen…";
            if (Iphone.EnMarcha) _ = Iphone.ReiniciarAsync(); else ConectarMotor();
            Avisar(nameof(EnSesion)); Avisar(nameof(TextoBotonInicio));
        };
        _vigia.Start();
    }

    /// <summary>Apaga todo (al cerrar Ryses).</summary>
    public void Apagar()
    {
        _apagando = true;
        _abrirPendiente = false;
        _juego?.Cerrar();
        Iphone.DetenerYa();
    }

    public async Task ReiniciarMotor()
    {
        if (!EsIphone) { await Detener(); _pausado = false; await IniciarAndroidAsync(); return; }
        if (_pausado) { _pausado = false; Avisar(nameof(Pausado)); Avisar(nameof(TextoPausa)); }
        _juego?.Cerrar();
        await Iphone.DetenerAsync();
        _abrirPendiente = true;
        ConectarMotor();
    }

    public void Reintentar()
    {
        if (Iphone.EnMarcha) { Iphone.Enviar("r"); Anotar("Reintento solicitado", "motor"); }
        else Iniciar();
    }

    /// <summary>Tiempos de cada paso de conexión en Documents\Ryses\registros\conexion_AAAAMMDD.log.</summary>
    private void RegistrarTiempo(string que)
    {
        try
        {
            var ahora = DateTime.Now;
            var dir = Path.Combine(Almacen.Carpeta, "registros");
            Directory.CreateDirectory(dir);
            File.AppendAllText(Path.Combine(dir, $"conexion_{ahora:yyyyMMdd}.log"),
                $"{ahora:HH:mm:ss.fff}  +{(ahora - _ultimoPaso).TotalMilliseconds,6:F0} ms  (total {(ahora - _inicioConexion).TotalSeconds,5:F1} s)  {que}{Environment.NewLine}");
            _ultimoPaso = ahora;
        }
        catch { }
    }

    public void MarcarImagen() { if (!EsIphone) { Fase = "transmitiendo"; Estado = "Android en pantalla"; foreach (var paso in Pasos) paso.Estado = "ok"; Progreso = 100; } RegistrarTiempo("IMAGEN en pantalla"); }

    public void AlFps(int f, int saltados = 0)
    {
        if (f > 0 && _juego?.Abierta == true)
        {
            _ultimoCuadro = DateTime.Now;
            if (Fase != "transmitiendo")
            {
                Fase = "transmitiendo";
                Estado = "Transmitiendo";
                Anotar("Imagen confirmada en la PC", "ok");
            }
        }
        Fps = f + " fps";
        FpsSaltados = saltados;
        _juego?.RefrescarBarra();
    }

    /// <summary>Cuadros que manda el iPhone (medidos en el puente, antes de decodificar). Con FPS de la PC dice dónde se pierden.</summary>
    public int FpsIphone { get; private set; } = -1;
    public int FpsSaltados { get; private set; }
    public int PaquetesPerdidos { get; private set; }

    /// <summary>Mbps que llegan del iPhone en el último segundo (calidad real de la imagen).</summary>
    public string MbpsIphone { get => _mbpsIphone; private set => Set(ref _mbpsIphone, value); }
    private string _mbpsIphone = "—";

    private void AlFpsIphone(int f, int perdidos, double mbps)
    {
        FpsIphone = f;
        PaquetesPerdidos = perdidos;
        if (mbps >= 0) MbpsIphone = mbps.ToString("0.0", System.Globalization.CultureInfo.CurrentCulture) + " Mbps";
        _juego?.RefrescarBarra();
    }

    /// <summary>Guarda la versión de iOS del iPhone y, si Legacy ya no le corresponde (iOS 27+ sin Plus), vuelve a Main.</summary>
    private void RevisarIos(string? ios)
    {
        if (int.TryParse((ios ?? "").Split('.')[0], out var mayor) && mayor > 0 && mayor != Config.IosMayor)
        {
            Config.IosMayor = mayor;
            Guardar();
        }
        if (Config.VideoIphone == "legacy" && !LegacyPermitido)
        {
            Anotar("Legacy (alta calidad) es de Ryses Plus en iOS 27 o más nuevo. Ryses sigue en Main.", "aviso");
            CambiarModoIphone("nuevo");
            Ventanas.Dialogo.Informar("Conexión en Main", "Legacy requiere Plus para este iPhone. Puedes continuar en Main.");
        }
    }

    public bool CambiarModoIphone(string modo)
    {
        if (modo == "legacy" && !LegacyPermitido)
        {
            var mensaje = Config.IosMayor == 0 ? "Conecta primero el iPhone para identificar su versión de iOS." :
                "Para usar Legacy desde iOS 27, activa Ryses Plus.";
            Anotar(mensaje, "aviso");
            Ventanas.Dialogo.Informar("Legacy no disponible", mensaje);
            return false;
        }
        if (modo == "legacy" && !LegacyPreparado)
        {
            if (Ventanas.Dialogo.Preguntar("Preparar esta PC", "Legacy necesita el ayudante actualizado. Windows pedirá permiso. Al terminar vuelve a seleccionar Legacy.", "Preparar esta PC"))
                _ = PrepararLegacyAsync();
            return false;
        }
        if (_mantenimiento) return false;
        Config.VideoIphone = modo;
        Iphone.CambiarModo(modo);
        Guardar();
        return true;
    }

    public void BotonTelefono(string nombre)
    {
        if (EsIphone)
        {
            if (!Iphone.Enviar("b " + nombre)) Anotar("Conecta el iPhone para usar los botones", "aviso");
            return;
        }
        var codigo = nombre switch { "inicio" => 3, "vol_mas" => 24, "vol_menos" => 25, _ => 0 };
        if (codigo == 0) return;
        var s = string.IsNullOrEmpty(Config.Serial) ? "" : $"-s {Config.Serial} ";
        _ = Android.AdbAsync(s + $"shell input keyevent {codigo}", 5000);
    }

    public void Captura()
    {
        Directory.CreateDirectory(Almacen.CarpetaCapturas);
        var ruta = Path.Combine(Almacen.CarpetaCapturas, $"ryses_{DateTime.Now:yyyyMMdd_HHmmss}.png");
        if (EsIphone)
        {
            if (Iphone.Enviar("g " + ruta)) Anotar("Captura guardada en " + ruta, "info");
            else Anotar("Conecta el iPhone para hacer capturas", "aviso");
        }
        else _ = CapturaAndroid(ruta);
    }

    private async Task CapturaAndroid(string ruta)
    {
        var tmp = "/sdcard/ryses_captura.png";
        var s = string.IsNullOrEmpty(Config.Serial) ? "" : $"-s {Config.Serial} ";
        await Android.AdbAsync(s + $"shell screencap -p {tmp}");
        var (c, _) = await Android.AdbAsync(s + $"pull {tmp} \"{ruta}\"");
        Anotar(c == 0 ? "Captura guardada en " + ruta : "No se pudo hacer la captura", c == 0 ? "info" : "aviso");
    }

    public void Toque(int dedo, bool abajo, double x, double y) =>
        Iphone.Enviar(FormattableString.Invariant($"t {dedo} {(abajo ? 1 : 0)} {x:F4} {y:F4}"));

    // ------------------------------------------------------------------ Eventos del motor
    private void AlEvento(EventoMotor ev)
    {
        if (!EsIphone || _mantenimiento) return;
        switch (ev.Tipo)
        {
            case "hola":
                Anotar("Motor en línea", "motor");
                break;
            case "paso":
                RegistrarTiempo($"{ev["codigo"]} {ev["estado"]}");
                var paso = Pasos.FirstOrDefault(p => p.Codigo == ev["codigo"]);
                if (paso != null)
                {
                    paso.Estado = ev["estado"] ?? "esperando";
                    paso.Detalle = ev["detalle"] ?? "";
                }
                Progreso = (int)Math.Round(100.0 * Pasos.Count(p => p.Estado == "ok") / Pasos.Count);
                if (paso != null && paso.Estado != "ok")
                    Estado = string.IsNullOrEmpty(paso.Detalle) ? paso.Nombre + "…" : paso.Detalle;
                break;
            case "telefono":
                RevisarIos(ev["ios"]);
                break;
            case "listo":
                RegistrarTiempo("LISTO " + ev["modelo"]);
                foreach (var p in Pasos) p.Estado = "ok";
                Progreso = 100;
                if (Fase != "transmitiendo") Fase = "conectado";
                if (int.TryParse(ev["ancho"], out var anc) && anc > 0) Juego.Ancho = anc;
                if (int.TryParse(ev["alto"], out var alt) && alt > 0) Juego.Alto = alt;
                if (int.TryParse(ev["grados"], out var gr)) Juego.Grados = gr;
                if (ev["modelo"] is { } m) Dispositivo = $"{m} · iOS {ev["ios"]}";
                RevisarIos(ev["ios"]);
                if (ev["ancho"] is { } an && an != "0") Resolucion = $"{an}×{ev["alto"]}";
                Estado = "Conectado";
                Anotar($"Listo · {Dispositivo} {Resolucion}", "ok");
                break;
            case "video":
                if (int.TryParse(ev["puerto"], out var puerto) && puerto > 0)
                {
                    var cambio = puerto != _puertoVideo;
                    _puertoVideo = puerto;
                    RegistrarTiempo("VIDEO puerto " + puerto);
                    Avisar(nameof(ComandoIphone));
                    Anotar("Canal de vídeo disponible", "motor");
                    if (Juego.Abierta && cambio) { Juego.Cerrar(); AbrirImagen(); }
                    else if (_abrirPendiente || (Config.AbrirImagenAlConectar && !Juego.Abierta)) AbrirImagen();
                    else Estado = "Conectado · pulsa «Ver mi iPhone»";
                }
                break;
            case "video_preparando":
                Fase = "preparando_video";
                Estado = ev["detalle"] ?? "Esperando vídeo…";
                Anotar(Estado, "motor");
                break;
            case "video_estado":
                if (Config.VideoIphone == "legacy" && ev["estado"] == "falta")
                {
                    _puertoVideo = 0;
                    _abrirPendiente = false;
                    Estado = ev["detalle"] ?? "Legacy sin imagen. Pulsa Reconectar.";
                    Fase = "error";
                    Avisar(nameof(EnSesion)); Avisar(nameof(TextoBotonInicio));
                }
                goto case "video_aviso";
            case "video_aviso":
                Anotar(ev["detalle"] ?? "Aviso de video", "aviso");
                break;
            case "orientacion":
                if (int.TryParse(ev["grados"], out var g2)) Juego.Grados = g2;
                Anotar("Orientación: " + ev["grados"] + "°", "info");
                break;
            case "desconectado":
            case "error":
                FpsIphone = -1;
                MbpsIphone = "—";
                if (_pausado) break;
                _puertoVideo = 0;
                if (_juego?.Abierta == true) { _juego.Cerrar(); _abrirPendiente = true; }
                Fase = "conectando";
                Estado = "Reconectando…";
                Anotar((ev["detalle"] ?? ev.Tipo), "aviso");
                break;
            case "fin":
                if (_pausado) break;
                Fase = "detenido";
                Estado = "Motor detenido";
                break;
        }
    }

    private void AlLatencia(double ms)
    {
        // Mediana de las últimas 5 medidas: un pico suelto (Python ocupado un instante) no ensucia el número
        if (Fase is "conectando" or "pausado") return;
        _muestras.Add(ms);
        if (_muestras.Count > 5) _muestras.RemoveAt(0);
        ms = _muestras.OrderBy(x => x).ElementAt(_muestras.Count / 2);
        LatenciaMs = ms;
        Latencia = ms < 1 ? "<1 ms" : $"{ms:F0} ms";
        Agregar(ms);
        _juego?.RefrescarBarra();
    }

    private void Agregar(double v)
    {
        _serie.Add(v);
        if (_serie.Count > 40) _serie.RemoveAt(0);
        Avisar(nameof(Metrica));
        SerieCambio?.Invoke();
    }

    /// <summary>Número grande de Inicio: latencia del control (iPhone) o FPS (Android).</summary>
    public string Metrica => _serie.Count == 0 ? "—" : (EsIphone ? _serie[^1].ToString("F0") : _serie[^1].ToString("F0"));
    public string MetricaUnidad => EsIphone ? "ms" : "fps";
    public string MetricaTitulo => EsIphone ? "Latencia del control" : "Cuadros por segundo";

    /// <summary>
    /// Los avisos que ve el usuario no nombran lo que Ryses usa por dentro ni sus rutas internas.
    /// El detalle técnico completo sigue en los archivos de registro de la PC.
    /// </summary>
    private static readonly (System.Text.RegularExpressions.Regex patron, string cambio)[] Genericos =
    {
        (new(@"[A-Za-z]:\\[^\s""'«»]*?\\(engine|bin|runtime)\\[^\s""'«»]*", System.Text.RegularExpressions.RegexOptions.IgnoreCase), "(archivo interno)"),
        (new(@"\b(engine|bin)[\\/][^\s""'«»]+", System.Text.RegularExpressions.RegexOptions.IgnoreCase), "(archivo interno)"),
        (new(@"https?://\S+", System.Text.RegularExpressions.RegexOptions.IgnoreCase), ""),
        (new(@"\bpymobiledevice3?\b", System.Text.RegularExpressions.RegexOptions.IgnoreCase), "motor iPhone"),
        (new(@"\bscrcpy(\.exe)?\b", System.Text.RegularExpressions.RegexOptions.IgnoreCase), "motor de video"),
        (new(@"\bpython(w)?(\.exe)?\b", System.Text.RegularExpressions.RegexOptions.IgnoreCase), "motor"),
        (new(@"\badb(\.exe)?\b", System.Text.RegularExpressions.RegexOptions.IgnoreCase), "enlace Android"),
        (new(@"\b(ffmpeg|libav\w*)\b", System.Text.RegularExpressions.RegexOptions.IgnoreCase), "decodificador"),
        (new(@"\bLyXel\b", System.Text.RegularExpressions.RegexOptions.IgnoreCase), "Ryses"),
    };

    public static string Generico(string texto)
    {
        foreach (var (patron, cambio) in Genericos) texto = patron.Replace(texto, cambio);
        return texto.Trim();
    }

    public void Anotar(string texto, string tipo)
    {
        if (string.IsNullOrWhiteSpace(texto)) return;
        texto = Generico(texto);
        if (texto.Length == 0) return;
        Registros.Insert(0, new Registro(DateTime.Now.ToString("HH:mm:ss"), texto.Length > 160 ? texto[..160] + "…" : texto, tipo));
        while (Registros.Count > 200) Registros.RemoveAt(Registros.Count - 1);
        if (tipo is "aviso" or "ok") NoLeidos++;
    }

    // ------------------------------------------------------------------ Android
    public async Task DetectarDispositivos()
    {
        Dispositivos.Clear();
        foreach (var d in await Android.DispositivosAsync()) Dispositivos.Add(d);
        Anotar(Dispositivos.Count == 0 ? "No hay dispositivos Android conectados" : $"{Dispositivos.Count} dispositivo(s) detectado(s)", "info");
        if (!Dispositivos.Any(d => d.Serial == Config.Serial && d.Estado == "device")) Config.Serial = Dispositivos.FirstOrDefault(d => d.Estado == "device")?.Serial ?? "";
        if (!EsIphone) {
            var listo = !string.IsNullOrEmpty(Config.Serial);
            foreach (var paso in Pasos) paso.Estado = paso.Codigo switch { "ANDROID-ADB" => Android.Disponible ? "ok" : "falta", "ANDROID-USB" => Dispositivos.Count > 0 ? "ok" : "falta", "ANDROID-AUTH" => listo ? "ok" : "falta", _ => "pendiente" };
            Progreso = Pasos.Count == 0 ? 0 : 100 * Pasos.Count(p => p.Estado == "ok") / Pasos.Count;
            if (!EnSesion) { Fase = listo ? "conectado" : "detenido"; Estado = listo ? "Android listo para ver" : "Conecta Android y autoriza la depuración USB"; }
        }
        if (Dispositivos.FirstOrDefault(d => d.Serial == Config.Serial) is { } sel) Dispositivo = sel.Titulo; else if (!EsIphone) Dispositivo = "Sin dispositivo";
    }

    public async Task ActualizarBateria()
    {
        var b = await Android.BateriaAsync(Config.Serial);
        Bateria = b is { } n ? n + " %" : "";
    }

    public async Task DetectarIp()
    {
        var ip = await Android.DetectarIpAsync(Config.Serial);
        if (ip != null) { Config.WifiIp = ip; Anotar("IP del teléfono: " + ip, "info"); }
        else Anotar("No se pudo detectar la IP; activa el Wi-Fi del teléfono", "aviso");
    }

    public async Task ConectarWifi()
    {
        if (string.IsNullOrEmpty(Config.WifiIp)) await DetectarIp();
        if (string.IsNullOrEmpty(Config.WifiIp)) return;
        await Android.HabilitarPuertoAsync(Config.Serial, Config.WifiPuerto);
        await Task.Delay(1200);
        if (await Android.ConectarWifiAsync(Config.WifiIp, Config.WifiPuerto))
        {
            Config.Serial = $"{Config.WifiIp}:{Config.WifiPuerto}";
            Anotar($"Conectado por Wi-Fi a {Config.Serial}. Ya puedes quitar el cable.", "ok");
            await DetectarDispositivos();
        }
        else Anotar("No se pudo alcanzar el teléfono por Wi-Fi", "aviso");
        Guardar();
    }

    public async Task LeerPantallaAndroid()
    {
        ResolucionAndroid = Limpio(await Android.ResolucionAsync(Config.Serial));
        DpiAndroid = Limpio(await Android.DpiAsync(Config.Serial));
    }

    private static string Limpio(string t) => string.Join(" · ", t.Split('\n').Select(x => x.Trim()).Where(x => x.Length > 0));

    public async Task DetectarCodificadores()
    {
        Codificadores.Clear();
        foreach (var c in await Android.CodificadoresAsync(Config.Serial)) Codificadores.Add(c);
        Anotar(Codificadores.Count == 0 ? "Codificadores no detectados" : $"{Codificadores.Count} codificadores detectados", "info");
    }

    // ------------------------------------------------------------------ Perfiles
    public void NuevoPerfil(string nombre, bool desdeCero)
    {
        nombre = NombreLibre(nombre);
        var p = desdeCero ? new Perfil { Nombre = nombre, Modificado = DateTime.Now.ToString("yyyy-MM-dd HH:mm") } : Perfil.Clonar(nombre);
        Perfiles.Add(p);
        Perfil = p;
        Guardar();
        Anotar("Perfil creado: " + nombre, "ok");
    }

    public void EliminarPerfil(Perfil p)
    {
        if (Perfiles.Count <= 1) return;
        var i = Perfiles.IndexOf(p);
        Perfiles.Remove(p);
        if (ReferenceEquals(Perfil, p)) Perfil = Perfiles[Math.Clamp(i - 1, 0, Perfiles.Count - 1)];
        Guardar();
    }

    public void RestaurarOficiales()
    {
        foreach (var o in Almacen.PerfilesOficiales())
        {
            var actual = Perfiles.FirstOrDefault(p => p.Nombre == o.Nombre);
            if (actual != null) Perfiles[Perfiles.IndexOf(actual)] = o; else Perfiles.Insert(0, o);
        }
        Perfil = Perfiles.FirstOrDefault(p => p.Nombre == Config.PerfilActivo) ?? Perfiles[0];
        Guardar();
        Anotar("Perfiles oficiales restaurados", "ok");
    }

    public void Importar(string ruta)
    {
        try
        {
            var p = Almacen.ImportarPerfil(ruta);
            if (p == null) return;
            p.Nombre = NombreLibre(p.Nombre);
            p.Oficial = false;
            Perfiles.Add(p);
            Perfil = p;
            Guardar();
            Anotar("Perfil importado: " + p.Nombre, "ok");
        }
        catch (Exception ex) { Anotar("Error al importar: " + ex.Message, "aviso"); }
    }

    public string NombreLibre(string nombre)
    {
        nombre = string.IsNullOrWhiteSpace(nombre) ? "Perfil" : nombre.Trim();
        var final = nombre; var n = 2;
        while (Perfiles.Any(p => p.Nombre.Equals(final, StringComparison.OrdinalIgnoreCase))) final = $"{nombre} ({n++})";
        return final;
    }

    public void Guardar()
    {
        Perfil.Modificado = DateTime.Now.ToString("yyyy-MM-dd HH:mm");
        try { Almacen.Guardar(Config, Perfiles); } catch (Exception ex) { Anotar("No se pudo guardar: " + ex.Message, "aviso"); }
        RefrescarComando();
    }

    // ------------------------------------------------------------------ Mapeador
    public void CargarMapeador()
    {
        PerfilesMapeador.Clear();
        foreach (var carpeta in EsIphone ? new[] { Rutas.CarpetaMapeosRyses, Rutas.CarpetaMapeadorIphone } : new[] { Rutas.CarpetaMapeadorAndroid })
            if (Directory.Exists(carpeta))
                foreach (var f in Directory.GetFiles(carpeta, "*.json"))
                {
                    var n = Path.GetFileNameWithoutExtension(f);
                    if (!PerfilesMapeador.Contains(n)) PerfilesMapeador.Add(n);
                }
        AvisoMapeador = PerfilesMapeador.Count == 0
            ? "No hay perfiles de mapeo todavía."
            : $"{PerfilesMapeador.Count} perfiles de mapeo encontrados.";
    }

    /// <summary>Importa una configuración de BlueStacks (.cfg) o un perfil de Ryses (.json) y lo deja elegido.</summary>
    public string? ImportarMapeo(string ruta)
    {
        if (!PuedeCrearMapeo()) return null;
        try
        {
            var r = ImportadorMapeo.Importar(ruta);
            var nombre = NombreMapeoLibre(Path.GetFileNameWithoutExtension(ruta), EsIphone);
            r.Perfil.Nombre = nombre;
            r.Perfil.Guardar(Path.Combine(Rutas.CarpetaMapeos(EsIphone), nombre + ".json"));
            Config.MapeadorPerfil = nombre;
            Guardar();
            CargarMapeador();
            Anotar($"Importado «{nombre}»: {r.Controles} controles" + (r.Omitidos > 0 ? $" ({r.Omitidos} sin equivalente)" : "") + " · " + r.Detalle, "ok");
            if (_juego?.Abierta == true && !_juego.Editando) _juego.RecargarPerfil();
            return nombre;
        }
        catch (Exception ex)
        {
            Anotar("No se pudo importar: " + ex.Message, "error");
            return null;
        }
    }

    /// <summary>Nombre válido para archivo.</summary>
    public static string NombreArchivo(string nombre)
    {
        var n = string.Concat((nombre ?? "").Split(Path.GetInvalidFileNameChars())).Trim();
        return n.Length == 0 ? "Mi mapeo" : n;
    }

    /// <summary>Nombre de perfil que no existe todavía .</summary>
    public static string NombreMapeoLibre(string nombre, bool iphone = true)
    {
        var b = NombreArchivo(nombre);
        var n = b;
        for (var i = 2; Rutas.ArchivoMapeo(n, iphone) != null; i++) n = $"{b} {i}";
        return n;
    }

    // ------------------------------------------------------------------ Utilidades
    public static void Abrir(string ruta)
    {
        try { Process.Start(new ProcessStartInfo(ruta) { UseShellExecute = true }); } catch { }
    }

    public void AbrirRegistros()
    {
        var c = Directory.Exists(Rutas.CarpetaRegistrosIphone) ? Rutas.CarpetaRegistrosIphone : Almacen.Carpeta;
        Directory.CreateDirectory(c);
        Abrir(c);
    }

    public void LimpiarRegistros()
    {
        Registros.Clear();
        NoLeidos = 0;
        try
        {
            if (Directory.Exists(Rutas.CarpetaRegistrosIphone))
                foreach (var f in Directory.GetFiles(Rutas.CarpetaRegistrosIphone, "*.log").OrderByDescending(f => f).Skip(3)) File.Delete(f);
        }
        catch { }
        Anotar("Registros limpiados (se conservan los 3 más recientes)", "info");
    }

    public string PrepararRegistrosParaEnviar()
    {
        var destino = Path.Combine(Almacen.Carpeta, $"registros_{DateTime.Now:yyyyMMdd_HHmmss}.zip");
        Directory.CreateDirectory(Almacen.Carpeta);
        var tmp = Path.Combine(Path.GetTempPath(), "ryses_registros_" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(tmp);
        File.WriteAllLines(Path.Combine(tmp, "ryses_eventos.txt"), Registros.Reverse().Select(r => $"{r.Hora} [{r.Tipo}] {r.Texto}"));
        if (Directory.Exists(Rutas.CarpetaRegistrosIphone))
            foreach (var f in Directory.GetFiles(Rutas.CarpetaRegistrosIphone, "*.log").OrderByDescending(f => f).Take(3))
                File.Copy(f, Path.Combine(tmp, Path.GetFileName(f)), true);
        System.IO.Compression.ZipFile.CreateFromDirectory(tmp, destino);
        try { Directory.Delete(tmp, true); } catch { }
        Anotar("Registros listos para enviar: " + destino, "ok");
        return destino;
    }
}


