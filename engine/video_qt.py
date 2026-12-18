import logging
import queue
import struct
import threading
import time
from dataclasses import dataclass, field
from typing import BinaryIO, Callable, Iterator, Optional

log = logging.getLogger("puente.qt")

VID_APPLE = 0x05AC
CLASE_VENDEDOR = 0xFF
SUBCLASE_MUX = 0xFE
SUBCLASE_QT = 0x2A
PEDIDO_QT = 0x52
TIPO_PEDIDO_QT = 0x40

PING = 0x70696E67
SYNC = 0x73796E63
ASYN = 0x6173796E
RPLY = 0x72706C79

CWPA = 0x63777061
AFMT = 0x61666D74
CVRP = 0x63767270
CLOK = 0x636C6F6B
TIME = 0x74696D65
SKEW = 0x736B6577
OG = 0x676F2120
STOP = 0x73746F70

FEED = 0x66656564
EAT = 0x65617421
SPRP = 0x73707270
TJMP = 0x746A6D70
SRAT = 0x73726174
TBAS = 0x74626173
RELS = 0x72656C73
NEED = 0x6E656564
HPD1 = 0x68706431
HPA1 = 0x68706131
HPD0 = 0x68706430
HPA0 = 0x68706130

KEYV = 0x6B657976
STRK = 0x7374726B
IDXK = 0x6964786B
BULV = 0x62756C76
DICT = 0x64696374
DATV = 0x64617476
STRV = 0x73747276
NMBV = 0x6E6D6276

FDSC = 0x66647363
VIDE = 0x76696465
SOUN = 0x736F756E
MDIA = 0x6D646961
VDIM = 0x7664696D
CODC = 0x636F6463
AVC1 = 0x61766331
EXTN = 0x6578746E
ASBD = 0x61736264

SBUF = 0x73627566
OPTS = 0x6F707473
STIA = 0x73746961
SDAT = 0x73646174
SATT = 0x73617474
SARY = 0x73617279
SSIZ = 0x7373697A
NSMP = 0x6E736D70

LPCM = 0x6C70636D
REF_VACIA = 1
CABECERA_PING = 0x0000000100000000
SUMA_AUDIO = 1000
SUMA_VIDEO = 0x1000AF
SUMA_RELOJ = 0x10000
ESCALA_NS = 1_000_000_000
BANDERA_REDONDEADO = 1
LARGO_CMTIME = 24
CLAVE_ATOMOS = 49
CLAVE_AVCC = 105
INICIO_NAL = b"\x00\x00\x00\x01"
NAL_IDR = 5
NAL_SPS = 7
NAL_PPS = 8
TOPE_PAQUETE = 32 * 1024 * 1024
TAM_LECTURA = 512 * 1024
CADA_RITMO = 10.0
HUECO = 0.025
LECTURA_MS = 500
ESCRITURA_MS = 2000
ERRNO_ESPERA = (110, 116, 10060)


class ErrorQT(Exception):
    def __init__(self, detalle: str, codigo: str = "qt_error"):
        super().__init__(detalle)
        self.codigo = codigo
        self.detalle = detalle


LECTURA_FALLIDA = (ErrorQT, struct.error, ValueError, IndexError)


def _u32(datos, pos: int = 0) -> int:
    return struct.unpack_from("<I", datos, pos)[0]


def _u64(datos, pos: int = 0) -> int:
    return struct.unpack_from("<Q", datos, pos)[0]


def _cabecera(largo: int, magia: int) -> bytes:
    return struct.pack("<II", largo, magia)


def _nombre(magia: int) -> str:
    return magia.to_bytes(4, "big").decode("ascii", "replace")


def _largo_magia(datos, esperada: int) -> int:
    if len(datos) < 8:
        raise ErrorQT(f"bloque corto ({len(datos)} bytes) donde iba {_nombre(esperada)}")
    largo, magia = struct.unpack_from("<II", datos, 0)
    if magia != esperada:
        raise ErrorQT(f"se esperaba {_nombre(esperada)} y llegó {_nombre(magia)}")
    if largo < 8 or largo > len(datos):
        raise ErrorQT(f"largo {largo} inválido en {_nombre(esperada)} ({len(datos)} bytes)")
    return largo


@dataclass(frozen=True)
class Numero:
    tipo: int
    valor: float

    def a_bytes(self) -> bytes:
        if self.tipo == 6:
            return struct.pack("<Bd", 6, float(self.valor))
        if self.tipo == 4:
            return struct.pack("<BQ", 4, int(self.valor))
        if self.tipo in (3, 5):
            return struct.pack("<BI", self.tipo, int(self.valor))
        raise ErrorQT(f"número de tipo {self.tipo} sin formato")

    @staticmethod
    def de_bytes(datos) -> "Numero":
        tipo = datos[0]
        if tipo == 6 and len(datos) == 9:
            return Numero(6, struct.unpack_from("<d", datos, 1)[0])
        if tipo == 4 and len(datos) == 9:
            return Numero(4, _u64(datos, 1))
        if tipo in (3, 5) and len(datos) == 5:
            return Numero(tipo, _u32(datos, 1))
        raise ErrorQT(f"número de tipo {tipo} con {len(datos)} bytes")


@dataclass(frozen=True)
class TiempoCM:
    valor: int
    escala: int
    banderas: int = 0
    epoca: int = 0

    def a_bytes(self) -> bytes:
        return struct.pack("<QIIQ", self.valor & 0xFFFFFFFFFFFFFFFF, self.escala, self.banderas, self.epoca)

    @staticmethod
    def de_bytes(datos, pos: int = 0) -> "TiempoCM":
        if len(datos) - pos < LARGO_CMTIME:
            raise ErrorQT("CMTime corto")
        return TiempoCM(*struct.unpack_from("<qiIq", datos, pos))

    def segundos(self) -> float:
        return self.valor / self.escala if self.escala else 0.0


class Reloj:
    def __init__(self, ref: int, escala: int = ESCALA_NS):
        self.ref = ref
        self.escala = escala
        self.inicio = time.perf_counter_ns()

    def tiempo(self) -> TiempoCM:
        ns = time.perf_counter_ns() - self.inicio
        valor = ns if self.escala == ESCALA_NS else int(ns * self.escala / ESCALA_NS)
        return TiempoCM(valor, self.escala, BANDERA_REDONDEADO, 0)


def leer_dict(datos, magia: int = DICT) -> dict:
    largo = _largo_magia(datos, magia)
    resto = memoryview(datos)[8:largo]
    salida: dict = {}
    while len(resto):
        largo_par = _largo_magia(resto, KEYV)
        clave, valor = _leer_par(resto[8:largo_par])
        salida[clave] = valor
        resto = resto[largo_par:]
    return salida


def _leer_par(par):
    largo_clave = _u32(par)
    magia = _u32(par, 4)
    if largo_clave < 8 or largo_clave > len(par):
        raise ErrorQT(f"clave con largo {largo_clave} inválido")
    if magia == STRK:
        clave = bytes(par[8:largo_clave]).decode("utf-8", "replace")
    elif magia == IDXK:
        clave = struct.unpack_from("<H", par, 8)[0]
    else:
        raise ErrorQT(f"clave de tipo {_nombre(magia)} desconocida")
    return clave, _leer_valor(par[largo_clave:])


def _leer_valor(datos):
    if len(datos) < 8:
        raise ErrorQT("valor corto")
    largo, magia = struct.unpack_from("<II", datos, 0)
    if largo < 8 or largo > len(datos):
        raise ErrorQT(f"valor {_nombre(magia)} con largo {largo} inválido")
    if magia == STRV:
        return bytes(datos[8:largo]).decode("utf-8", "replace")
    if magia == DATV:
        return bytes(datos[8:largo])
    if magia == BULV:
        return datos[8] == 1
    if magia == NMBV:
        return Numero.de_bytes(bytes(datos[8:largo]))
    if magia == DICT:
        return leer_dict(datos[:largo])
    if magia == FDSC:
        return leer_formato(datos[:largo])
    raise ErrorQT(f"valor de tipo {_nombre(magia)} desconocido")


def escribir_dict(valores: dict, magia: int = DICT) -> bytes:
    cuerpo = b"".join(_escribir_par(clave, valor) for clave, valor in valores.items())
    return _cabecera(len(cuerpo) + 8, magia) + cuerpo


def _escribir_par(clave, valor) -> bytes:
    if isinstance(clave, str):
        texto = clave.encode("utf-8")
        parte_clave = _cabecera(len(texto) + 8, STRK) + texto
    else:
        parte_clave = _cabecera(10, IDXK) + struct.pack("<H", clave)
    parte_valor = _escribir_valor(valor)
    return _cabecera(len(parte_clave) + len(parte_valor) + 8, KEYV) + parte_clave + parte_valor


def _escribir_valor(valor) -> bytes:
    if isinstance(valor, bool):
        return _cabecera(9, BULV) + (b"\x01" if valor else b"\x00")
    if isinstance(valor, float):
        valor = Numero(6, valor)
    elif isinstance(valor, int):
        valor = Numero(3 if 0 <= valor < 1 << 32 else 4, valor)
    if isinstance(valor, Numero):
        datos = valor.a_bytes()
        return _cabecera(len(datos) + 8, NMBV) + datos
    if isinstance(valor, str):
        datos = valor.encode("utf-8")
        return _cabecera(len(datos) + 8, STRV) + datos
    if isinstance(valor, (bytes, bytearray, memoryview)):
        datos = bytes(valor)
        return _cabecera(len(datos) + 8, DATV) + datos
    if isinstance(valor, dict):
        return escribir_dict(valor)
    raise ErrorQT(f"no sé escribir un valor {type(valor).__name__}")


@dataclass
class Formato:
    tipo: int
    ancho: int = 0
    alto: int = 0
    codec: int = 0
    extensiones: dict = field(default_factory=dict)
    sps: list = field(default_factory=list)
    pps: list = field(default_factory=list)
    largo_nal: int = 4
    audio: Optional[tuple] = None

    def parametros(self) -> list:
        return list(self.sps) + list(self.pps)


def leer_avcc(avcc) -> tuple[list, list, int]:
    avcc = bytes(avcc)
    if len(avcc) < 7:
        raise ErrorQT("avcC corto")
    largo_nal = (avcc[4] & 3) + 1
    pos = 5
    listas = []
    for mascara in (0x1F, 0xFF):
        cantidad = avcc[pos] & mascara
        pos += 1
        nals = []
        for _ in range(cantidad):
            largo = struct.unpack_from(">H", avcc, pos)[0]
            pos += 2
            if pos + largo > len(avcc):
                raise ErrorQT("avcC truncado")
            nals.append(avcc[pos:pos + largo])
            pos += largo
        listas.append(nals)
        if pos >= len(avcc):
            listas.append([])
            break
    return listas[0], listas[1], largo_nal


def leer_formato(datos) -> Formato:
    largo = _largo_magia(datos, FDSC)
    resto = memoryview(datos)[8:largo]
    largo_tipo = _largo_magia(resto, MDIA)
    tipo = _u32(resto, 8)
    resto = resto[largo_tipo:]
    if tipo == SOUN:
        largo_asbd = _largo_magia(resto, ASBD)
        asbd = struct.unpack_from("<dIIIIIIII", resto[8:largo_asbd], 0)
        return Formato(SOUN, audio=asbd)
    largo_dim = _largo_magia(resto, VDIM)
    ancho, alto = struct.unpack_from("<II", resto, 8)
    resto = resto[largo_dim:]
    largo_codec = _largo_magia(resto, CODC)
    codec = _u32(resto, 8)
    resto = resto[largo_codec:]
    extensiones = leer_dict(resto, EXTN) if len(resto) else {}
    formato = Formato(VIDE, ancho, alto, codec, extensiones)
    atomos = extensiones.get(CLAVE_ATOMOS)
    avcc = atomos.get(CLAVE_AVCC) if isinstance(atomos, dict) else None
    if isinstance(avcc, bytes):
        formato.sps, formato.pps, formato.largo_nal = leer_avcc(avcc)
    elif codec == AVC1:
        log.warning("el formato no trae avcC (SPS/PPS)")
    return formato


@dataclass
class Muestra:
    tipo: int
    pts: Optional[TiempoCM] = None
    formato: Optional[Formato] = None
    datos: bytes = b""
    cantidad: int = 0
    tamanos: list = field(default_factory=list)
    tiempos: list = field(default_factory=list)
    adjuntos: dict = field(default_factory=dict)
    sary: dict = field(default_factory=dict)

    def segundos(self) -> float:
        if self.pts is not None:
            return self.pts.segundos()
        if self.tiempos:
            return self.tiempos[0][1].segundos()
        return 0.0


def leer_muestra(datos, tipo: int) -> Muestra:
    largo = _largo_magia(datos, SBUF)
    resto = memoryview(datos)[8:largo]
    muestra = Muestra(tipo)
    while len(resto):
        if len(resto) < 8:
            raise ErrorQT("resto corto dentro de sbuf")
        largo_bloque, magia = struct.unpack_from("<II", resto, 0)
        if magia == OPTS:
            muestra.pts = TiempoCM.de_bytes(resto, 8)
            resto = resto[8 + LARGO_CMTIME:]
            continue
        if largo_bloque < 8 or largo_bloque > len(resto):
            raise ErrorQT(f"bloque {_nombre(magia)} con largo {largo_bloque} inválido")
        bloque = resto[:largo_bloque]
        if magia == SDAT:
            muestra.datos = bytes(bloque[8:])
        elif magia == STIA:
            for pos in range(8, largo_bloque - 3 * LARGO_CMTIME + 1, 3 * LARGO_CMTIME):
                muestra.tiempos.append(tuple(TiempoCM.de_bytes(bloque, pos + i * LARGO_CMTIME) for i in range(3)))
        elif magia == NSMP:
            muestra.cantidad = _u32(bloque, 8)
        elif magia == SSIZ:
            muestra.tamanos = list(struct.unpack_from(f"<{(largo_bloque - 8) // 4}I", bloque, 8))
        elif magia == FDSC:
            muestra.formato = leer_formato(bloque)
        elif magia == SATT:
            try:
                muestra.adjuntos = leer_dict(bloque, SATT)
            except ErrorQT as error:
                log.debug("satt sin leer: %s", error)
        elif magia == SARY:
            try:
                muestra.sary = leer_dict(bloque[8:])
            except ErrorQT as error:
                log.debug("sary sin leer: %s", error)
        else:
            raise ErrorQT(f"bloque {_nombre(magia)} desconocido dentro de sbuf")
        resto = resto[largo_bloque:]
    return muestra


_aviso_sobrante = False


def separar_nals(datos: bytes, largo_nal: int = 4) -> list:
    nals = []
    pos = 0
    while pos + largo_nal <= len(datos):
        largo = int.from_bytes(datos[pos:pos + largo_nal], "big")
        pos += largo_nal
        if largo == 0 or pos + largo > len(datos):
            raise ErrorQT(f"NAL de {largo} bytes fuera del cuadro")
        nals.append(datos[pos:pos + largo])
        pos += largo
    if pos != len(datos):
        global _aviso_sobrante
        if not _aviso_sobrante:
            _aviso_sobrante = True
            log.warning("el cuadro trae %d bytes sobrantes después del último NAL", len(datos) - pos)
    return nals


def anexo_b(nals: list) -> bytes:
    return b"".join(INICIO_NAL + bytes(nal) for nal in nals)


def tipo_nal(nal: bytes) -> int:
    return nal[0] & 0x1F if nal else -1


def paquete_ping() -> bytes:
    return struct.pack("<IIQ", 16, PING, CABECERA_PING)


def respuesta_reloj(ref: int, correlacion: int) -> bytes:
    return struct.pack("<IIQIQ", 28, RPLY, correlacion, 0, ref)


def respuesta_tiempo(correlacion: int, tiempo: TiempoCM) -> bytes:
    return struct.pack("<IIQI", 44, RPLY, correlacion, 0) + tiempo.a_bytes()


def respuesta_sin_error(correlacion: int) -> bytes:
    datos = escribir_dict({"Error": Numero(3, 0)})
    return struct.pack("<IIQI", len(datos) + 20, RPLY, correlacion, 0) + datos


def respuesta_og(correlacion: int) -> bytes:
    return struct.pack("<IIQQ", 24, RPLY, correlacion, 0)


def respuesta_sesgo(correlacion: int, sesgo: float) -> bytes:
    return struct.pack("<IIQId", 28, RPLY, correlacion, 0, sesgo)


def respuesta_stop(correlacion: int) -> bytes:
    return struct.pack("<IIQII", 24, RPLY, correlacion, 0, 0)


def paquete_asyn_dict(valores: dict, subtipo: int, ref: int) -> bytes:
    datos = escribir_dict(valores)
    return struct.pack("<IIQI", len(datos) + 20, ASYN, ref, subtipo) + datos


def paquete_asyn(subtipo: int, ref: int) -> bytes:
    return struct.pack("<IIQI", 20, ASYN, ref, subtipo)


def asbd_por_defecto() -> bytes:
    return struct.pack("<dIIIIIIIIdd", 48000.0, LPCM, 12, 4, 1, 4, 2, 16, 0, 48000.0, 48000.0)


def dict_hpd1(ancho: int = 1920, alto: int = 1200) -> dict:
    return {
        "Valeria": True,
        "HEVCDecoderSupports444": True,
        "DisplaySize": {"Width": Numero(6, float(ancho)), "Height": Numero(6, float(alto))},
    }


def dict_hpa1() -> dict:
    return {
        "BufferAheadInterval": Numero(6, 0.07300000000000001),
        "deviceUID": "Valeria",
        "ScreenLatency": Numero(6, 0.04),
        "formats": asbd_por_defecto(),
        "EDIDAC3Support": Numero(3, 0),
        "deviceName": "Valeria",
    }


@dataclass
class Cuadro:
    datos: bytes
    pts: float
    llegada: float
    clave: bool
    ancho: int
    alto: int
    numero: int
    parametros: list = field(default_factory=list)


class Separador:
    def __init__(self):
        self._buffer = bytearray()

    def agregar(self, datos) -> list:
        self._buffer += datos
        paquetes = []
        while len(self._buffer) >= 4:
            largo = _u32(self._buffer)
            if largo < 8 or largo > TOPE_PAQUETE:
                raise ErrorQT(f"paquete con largo {largo} imposible")
            if len(self._buffer) < largo:
                break
            paquetes.append(bytes(self._buffer[4:largo]))
            del self._buffer[:largo]
        return paquetes

    def pendientes(self) -> int:
        return len(self._buffer)


def _mediana_p95(valores: list) -> tuple:
    if not valores:
        return 0.0, 0.0
    orden = sorted(valores)
    return orden[len(orden) // 2], orden[min(len(orden) - 1, round(0.95 * (len(orden) - 1)))]


class Ritmo:
    def __init__(self, pts_previo: Optional[float] = None) -> None:
        self.inicio = time.perf_counter()
        self.pts_previo = pts_previo
        self.cuadros = 0
        self.intervalos: list = []
        self.esperas: list = []
        self.procesos: list = []
        self.edades: list = []
        self.bytes = 0
        self.mayor = 0

    def resumen(self, ahora: float) -> str:
        duracion = max(ahora - self.inicio, 1e-6)
        lapso = sum(self.intervalos)
        huecos = sum(1 for intervalo in self.intervalos if intervalo > HUECO)
        espera = _mediana_p95(self.esperas)
        proceso = _mediana_p95(self.procesos)
        edad = _mediana_p95(self.edades)
        return (
            f"ritmo: cuadros={self.cuadros / duracion:.1f}/s "
            f"segun_iphone={len(self.intervalos) / lapso if lapso > 0 else 0.0:.1f}/s huecos={huecos} "
            f"espera={espera[0] * 1000:.1f}/{espera[1] * 1000:.1f}ms "
            f"proceso={proceso[0] * 1000:.1f}/{proceso[1] * 1000:.1f}ms "
            f"edad={edad[0] * 1000:.1f}/{edad[1] * 1000:.1f}ms "
            f"mbps={self.bytes * 8 / duracion / 1e6:.1f} kb_max={self.mayor // 1024}"
        )


class Procesador:
    def __init__(
        self,
        escribir: Callable[[bytes], None],
        al_cuadro: Callable[[Cuadro], None],
        al_audio: Optional[Callable[[Muestra], None]] = None,
        ancho: int = 1920,
        alto: int = 1200,
        parametros_en_clave: bool = True,
    ):
        self.escribir = escribir
        self.al_cuadro = al_cuadro
        self.al_audio = al_audio
        self.ancho_pedido = ancho
        self.alto_pedido = alto
        self.parametros_en_clave = parametros_en_clave
        self.ref_audio = REF_VACIA
        self.reloj_audio: Optional[Reloj] = None
        self.reloj: Optional[Reloj] = None
        self.need: Optional[bytes] = None
        self.formato: Optional[Formato] = None
        self.formato_pedido: dict = {}
        self.cuadros = 0
        self.audios = 0
        self.errores = 0
        self.debe_detener = False
        self.motivo = ""
        self._parametros_pendientes = False
        self._sin_referencia = False
        self._audio_inicio: Optional[tuple] = None
        self._audio_ultimo: Optional[tuple] = None
        self._liberaciones = 0
        self._aviso = threading.Condition()
        self._ritmo = Ritmo()
        self._ultimo_need: Optional[float] = None

    def recibir(self, paquete: bytes) -> None:
        if len(paquete) < 4:
            self._detener("paquete vacío")
            return
        magia = _u32(paquete)
        if magia == PING:
            log.debug("PING")
            self.escribir(paquete_ping())
        elif magia == SYNC:
            self._sync(paquete)
        elif magia == ASYN:
            self._asyn(paquete)
        else:
            self._detener(f"paquete {_nombre(magia)} desconocido")

    def _detener(self, motivo: str) -> None:
        log.warning("QuickTime: %s", motivo)
        self.debe_detener = True
        self.motivo = motivo

    def _sync(self, paquete: bytes) -> None:
        if len(paquete) < 24:
            self._detener("SYNC corto")
            return
        subtipo = _u32(paquete, 12)
        ref = _u64(paquete, 4)
        correlacion = _u64(paquete, 16)
        log.debug("SYNC %s ref=%x correlación=%x", _nombre(subtipo), ref, correlacion)
        if subtipo == OG:
            self.escribir(respuesta_og(correlacion))
        elif subtipo == CWPA:
            self.ref_audio = _u64(paquete, 24)
            propio = self.ref_audio + SUMA_AUDIO
            self.reloj_audio = Reloj(propio)
            hpd1 = paquete_asyn_dict(dict_hpd1(self.ancho_pedido, self.alto_pedido), HPD1, REF_VACIA)
            self.escribir(hpd1)
            self.escribir(hpd1)
            self.escribir(respuesta_reloj(propio, correlacion))
            self.escribir(paquete_asyn_dict(dict_hpa1(), HPA1, self.ref_audio))
        elif subtipo == CVRP:
            ref_video = _u64(paquete, 24)
            if len(paquete) > 32:
                try:
                    self.formato_pedido = leer_dict(paquete[32:])
                except LECTURA_FALLIDA as error:
                    log.debug("CVRP sin leer: %s", error)
            if self.formato is None:
                for valor in self.formato_pedido.values():
                    if isinstance(valor, Formato) and valor.tipo == VIDE and valor.ancho and valor.alto:
                        self.formato = valor
                        self._parametros_pendientes = True
                        log.info("formato del CVRP: %dx%d", valor.ancho, valor.alto)
                        break
            self.need = paquete_asyn(NEED, ref_video)
            self.escribir(self.need)
            self.escribir(respuesta_reloj(ref_video + SUMA_VIDEO, correlacion))
        elif subtipo == CLOK:
            self.reloj = Reloj(ref + SUMA_RELOJ)
            self.escribir(respuesta_reloj(ref + SUMA_RELOJ, correlacion))
        elif subtipo == TIME:
            if self.reloj is None:
                self.reloj = Reloj(ref)
            self.escribir(respuesta_tiempo(correlacion, self.reloj.tiempo()))
        elif subtipo == AFMT:
            self.escribir(respuesta_sin_error(correlacion))
        elif subtipo == SKEW:
            self.escribir(respuesta_sesgo(correlacion, self.sesgo()))
        elif subtipo == STOP:
            self.escribir(respuesta_stop(correlacion))
        else:
            self._detener(f"SYNC {_nombre(subtipo)} desconocido")

    def _asyn(self, paquete: bytes) -> None:
        if len(paquete) < 16:
            self._detener("ASYN corto")
            return
        subtipo = _u32(paquete, 12)
        if subtipo == FEED:
            llegada = time.perf_counter()
            if self._ultimo_need is not None:
                self._ritmo.esperas.append(llegada - self._ultimo_need)
                self._ultimo_need = None
            try:
                self._video(leer_muestra(paquete[16:], VIDE))
            except LECTURA_FALLIDA as error:
                self.errores += 1
                self._sin_referencia = True
                log.warning("FEED sin leer: %s", error)
            if self.need is not None:
                self.escribir(self.need)
                self._ultimo_need = time.perf_counter()
                self._ritmo.procesos.append(self._ultimo_need - llegada)
        elif subtipo == EAT:
            try:
                self._audio(leer_muestra(paquete[16:], SOUN))
            except LECTURA_FALLIDA as error:
                log.debug("EAT! sin leer: %s", error)
        elif subtipo == RELS:
            with self._aviso:
                self._liberaciones += 1
                self._aviso.notify_all()
            log.debug("RELS ref=%x", _u64(paquete, 4))
        elif subtipo in (SPRP, TJMP, SRAT, TBAS):
            log.debug("ASYN %s", _nombre(subtipo))
        else:
            self._detener(f"ASYN {_nombre(subtipo)} desconocido")

    def _video(self, muestra: Muestra) -> None:
        if muestra.formato is not None and muestra.formato.tipo == VIDE:
            self.formato = muestra.formato
            self._parametros_pendientes = True
            log.info(
                "formato %dx%d %s, %d SPS, %d PPS",
                muestra.formato.ancho, muestra.formato.alto, _nombre(muestra.formato.codec),
                len(muestra.formato.sps), len(muestra.formato.pps),
            )
        if not muestra.datos:
            return
        formato = self.formato
        largo_nal = formato.largo_nal if formato else 4
        nals = separar_nals(muestra.datos, largo_nal)
        tipos = {tipo_nal(nal) for nal in nals}
        clave = NAL_IDR in tipos
        if self._sin_referencia:
            if not clave:
                return
            self._sin_referencia = False
        trae_parametros = NAL_SPS in tipos and NAL_PPS in tipos
        previos = []
        if formato and not trae_parametros and (self._parametros_pendientes or (clave and self.parametros_en_clave)):
            previos = formato.parametros()
        self._parametros_pendientes = False
        self.cuadros += 1
        pts = muestra.segundos()
        ahora = time.perf_counter()
        self._medir(pts, ahora, len(muestra.datos))
        self.al_cuadro(Cuadro(
            anexo_b(previos + nals),
            pts,
            ahora,
            clave,
            formato.ancho if formato else 0,
            formato.alto if formato else 0,
            self.cuadros,
            formato.parametros() if formato else [],
        ))

    def _medir(self, pts: float, ahora: float, tam: int) -> None:
        ritmo = self._ritmo
        ritmo.cuadros += 1
        if ritmo.pts_previo is not None and pts > ritmo.pts_previo:
            ritmo.intervalos.append(pts - ritmo.pts_previo)
        ritmo.pts_previo = pts
        if self.reloj is not None:
            ritmo.edades.append(ahora - (self.reloj.inicio / ESCALA_NS + pts))
        ritmo.bytes += tam
        ritmo.mayor = max(ritmo.mayor, tam)
        if ahora - ritmo.inicio >= CADA_RITMO:
            log.info("%s", ritmo.resumen(ahora))
            self._ritmo = Ritmo(pts)

    def _audio(self, muestra: Muestra) -> None:
        self.audios += 1
        if muestra.pts is not None and self.reloj_audio is not None:
            ahora = self.reloj_audio.tiempo()
            if self._audio_inicio is None:
                self._audio_inicio = (muestra.pts, ahora)
            self._audio_ultimo = (muestra.pts, ahora)
        if self.al_audio is not None:
            self.al_audio(muestra)

    def sesgo(self) -> float:
        if self._audio_inicio is None or self._audio_ultimo is None:
            return 48000.0
        inicio_disp, inicio_local = self._audio_inicio
        ultimo_disp, ultimo_local = self._audio_ultimo
        escala = inicio_disp.escala or 48000
        dif_disp = ultimo_disp.valor - inicio_disp.valor
        dif_local = ultimo_local.valor - inicio_local.valor
        if dif_disp <= 0 or not inicio_local.escala:
            return float(escala)
        return escala * (dif_local * escala / inicio_local.escala) / dif_disp

    def esperar_liberacion(self, cuantas: int, espera: float) -> bool:
        limite = time.monotonic() + espera
        with self._aviso:
            while self._liberaciones < cuantas:
                resta = limite - time.monotonic()
                if resta <= 0:
                    return False
                self._aviso.wait(resta)
        return True

    def paquetes_cierre(self) -> list:
        return [paquete_asyn(HPA0, self.ref_audio), paquete_asyn(HPD0, REF_VACIA)]


def _usb():
    import usb.core
    import usb.util
    return usb


def configuraciones(dispositivo) -> tuple[Optional[int], Optional[int]]:
    mux = qt = None
    for config in dispositivo:
        tiene_mux = tiene_qt = False
        for interfaz in config:
            if interfaz.bInterfaceClass != CLASE_VENDEDOR:
                continue
            if interfaz.bInterfaceSubClass == SUBCLASE_QT:
                tiene_qt = True
            elif interfaz.bInterfaceSubClass == SUBCLASE_MUX:
                tiene_mux = True
        if tiene_qt:
            qt = config.bConfigurationValue
        elif tiene_mux:
            mux = config.bConfigurationValue
    return mux, qt


def numero_serie(dispositivo) -> Optional[str]:
    usb = _usb()
    try:
        texto = usb.util.get_string(dispositivo, dispositivo.iSerialNumber)
    except (usb.core.USBError, ValueError, NotImplementedError) as error:
        log.debug("sin número de serie: %s", error)
        return None
    return texto.strip("\x00") if texto else None


def buscar_iphones(backend=None) -> list:
    usb = _usb()
    encontrados = usb.core.find(find_all=True, idVendor=VID_APPLE, backend=backend) or []
    salida = []
    for dispositivo in encontrados:
        try:
            mux, qt = configuraciones(dispositivo)
        except usb.core.USBError as error:
            log.debug("no pude leer las configuraciones de %04x: %s", dispositivo.idProduct, error)
            continue
        if mux is not None or qt is not None:
            salida.append(dispositivo)
    return salida


def _es_qt(interfaz) -> bool:
    return interfaz.bInterfaceClass == CLASE_VENDEDOR and interfaz.bInterfaceSubClass == SUBCLASE_QT


def interfaz_qt_activa(dispositivo):
    usb = _usb()
    try:
        config = dispositivo.get_active_configuration()
    except (usb.core.USBError, NotImplementedError) as error:
        log.debug("sin configuración activa: %s", error)
        return None
    return usb.util.find_descriptor(config, custom_match=_es_qt)


def describir(dispositivo) -> list:
    usb = _usb()
    lineas = [f"{dispositivo.idVendor:04x}:{dispositivo.idProduct:04x}, {dispositivo.bNumConfigurations} configuraciones"]
    try:
        activa = dispositivo.get_active_configuration().bConfigurationValue
    except (usb.core.USBError, NotImplementedError):
        activa = None
    lineas.append(f"configuración activa: {activa if activa is not None else 'desconocida'}")
    for config in dispositivo:
        for interfaz in config:
            marca = " (QuickTime)" if _es_qt(interfaz) else " (usbmux)" if interfaz.bInterfaceClass == CLASE_VENDEDOR and interfaz.bInterfaceSubClass == SUBCLASE_MUX else ""
            lineas.append(
                f"  config {config.bConfigurationValue} interfaz {interfaz.bInterfaceNumber}.{interfaz.bAlternateSetting}: "
                f"clase {interfaz.bInterfaceClass:02x} subclase {interfaz.bInterfaceSubClass:02x}, "
                f"{interfaz.bNumEndpoints} endpoints{marca}"
            )
    return lineas


def _qt_disponible(dispositivo, cambiar_config: bool) -> bool:
    if interfaz_qt_activa(dispositivo) is not None:
        return True
    return cambiar_config and configuraciones(dispositivo)[1] is not None


def activar_qt(dispositivo, backend=None, espera: float = 10.0, cambiar_config: bool = False):
    usb = _usb()
    if _qt_disponible(dispositivo, cambiar_config):
        return dispositivo
    serie = numero_serie(dispositivo)
    try:
        dispositivo.ctrl_transfer(TIPO_PEDIDO_QT, PEDIDO_QT, 0, 2, None)
    except usb.core.USBError as error:
        log.warning("el pedido 0x52 para activar QuickTime dio error (suele pasar y aun así funciona): %s", error)
    usb.util.dispose_resources(dispositivo)
    limite = time.monotonic() + espera
    ultimo = None
    while time.monotonic() < limite:
        time.sleep(0.5)
        for candidato in buscar_iphones(backend):
            if serie and numero_serie(candidato) != serie:
                continue
            ultimo = candidato
            if _qt_disponible(candidato, cambiar_config):
                return candidato
    detalle = "el iPhone no mostró la interfaz de QuickTime (clase ff, subclase 2a) después del pedido 0x52"
    if ultimo is not None:
        detalle += ": " + " | ".join(describir(ultimo))
    error = ErrorQT(detalle, "qt_interface_missing")
    error.dispositivo = ultimo
    raise error


def desactivar_qt(dispositivo, intentos: int = 5, cambiar_config: bool = False) -> None:
    usb = _usb()
    try:
        mux, qt = configuraciones(dispositivo)
    except usb.core.USBError as error:
        log.debug("no pude leer las configuraciones al desactivar: %s", error)
        return
    if qt is None and interfaz_qt_activa(dispositivo) is None:
        return
    for _ in range(intentos):
        try:
            dispositivo.ctrl_transfer(TIPO_PEDIDO_QT, PEDIDO_QT, 0, 0, None)
        except usb.core.USBError as error:
            log.debug("pedido para desactivar QuickTime: %s", error)
        if cambiar_config and mux is not None:
            try:
                dispositivo.set_configuration(mux)
            except usb.core.USBError as error:
                log.debug("volver a la config %d: %s", mux, error)
    usb.util.dispose_resources(dispositivo)


def _es_espera(error) -> bool:
    usb = _usb()
    if isinstance(error, getattr(usb.core, "USBTimeoutError", ())):
        return True
    return getattr(error, "errno", None) in ERRNO_ESPERA or "timeout" in str(error).lower()


class Sesion:
    def __init__(
        self,
        dispositivo,
        al_cuadro: Optional[Callable[[Cuadro], None]] = None,
        al_audio: Optional[Callable[[Muestra], None]] = None,
        ancho: int = 1920,
        alto: int = 1200,
        volcado: Optional[BinaryIO] = None,
        cambiar_config: bool = False,
    ):
        self.dispositivo = dispositivo
        self.cambiar_config = cambiar_config
        self._cola: "queue.Queue[Optional[Cuadro]]" = queue.Queue(maxsize=240)
        self.procesador = Procesador(self._escribir, al_cuadro or self._encolar, al_audio, ancho, alto)
        self.volcado = volcado
        self.error: Optional[BaseException] = None
        self._separador = Separador()
        self._parar = threading.Event()
        self._candado = threading.Lock()
        self._hilo: Optional[threading.Thread] = None
        self._entrada = None
        self._salida = None
        self._interfaz: Optional[int] = None

    def abrir(self) -> None:
        usb = _usb()
        interfaz = interfaz_qt_activa(self.dispositivo)
        if interfaz is None and self.cambiar_config:
            qt = configuraciones(self.dispositivo)[1]
            if qt is not None:
                try:
                    self.dispositivo.set_configuration(qt)
                except usb.core.USBError as error:
                    log.warning("no pude cambiar a la configuración %d: %s", qt, error)
                interfaz = interfaz_qt_activa(self.dispositivo)
        if interfaz is None:
            raise ErrorQT(
                "la configuración activa no trae la interfaz de QuickTime: " + " | ".join(describir(self.dispositivo)),
                "qt_interface_missing",
            )
        self._interfaz = interfaz.bInterfaceNumber
        usb.util.claim_interface(self.dispositivo, self._interfaz)
        bulk = [e for e in interfaz if usb.util.endpoint_type(e.bmAttributes) == usb.util.ENDPOINT_TYPE_BULK]
        self._entrada = next((e for e in bulk if usb.util.endpoint_direction(e.bEndpointAddress) == usb.util.ENDPOINT_IN), None)
        self._salida = next((e for e in bulk if usb.util.endpoint_direction(e.bEndpointAddress) == usb.util.ENDPOINT_OUT), None)
        if self._entrada is None or self._salida is None:
            raise ErrorQT("la interfaz de QuickTime no trae los dos endpoints bulk")
        for endpoint in (self._entrada, self._salida):
            try:
                self.dispositivo.clear_halt(endpoint)
            except usb.core.USBError as error:
                log.warning("clear halt %02x: %s", endpoint.bEndpointAddress, error)
        log.info(
            "QuickTime listo: interfaz %d, entrada %02x, salida %02x",
            self._interfaz, self._entrada.bEndpointAddress, self._salida.bEndpointAddress,
        )
        self._hilo = threading.Thread(target=self._leer, name="qt-lector", daemon=True)
        self._hilo.start()

    def _escribir(self, datos: bytes) -> None:
        with self._candado:
            self._salida.write(datos, ESCRITURA_MS)

    def _encolar(self, cuadro: Optional[Cuadro]) -> None:
        try:
            self._cola.put_nowait(cuadro)
        except queue.Full:
            self._cola.get_nowait()
            self._cola.put_nowait(cuadro)

    def _leer(self) -> None:
        usb = _usb()
        try:
            while not self._parar.is_set():
                try:
                    trozo = self._entrada.read(TAM_LECTURA, LECTURA_MS)
                except usb.core.USBError as error:
                    if _es_espera(error):
                        continue
                    if not self._parar.is_set():
                        self.error = error
                        log.warning("lectura USB: %s", error)
                    break
                if self.volcado is not None:
                    self.volcado.write(bytes(trozo))
                for paquete in self._separador.agregar(trozo):
                    self.procesador.recibir(paquete)
                if self.procesador.debe_detener:
                    break
        except Exception as error:
            self.error = error
            log.exception("el lector de QuickTime se detuvo")
        finally:
            self._encolar(None)

    def cuadros(self, espera: float = 1.0) -> Iterator[Cuadro]:
        while True:
            try:
                cuadro = self._cola.get(timeout=espera)
            except queue.Empty:
                if self._hilo is None or not self._hilo.is_alive():
                    return
                continue
            if cuadro is None:
                return
            yield cuadro

    def vivo(self) -> bool:
        return self._hilo is not None and self._hilo.is_alive()

    def detener(self, espera: float = 3.0) -> None:
        usb = _usb()
        if self._salida is not None and self.vivo():
            try:
                for paquete in self.procesador.paquetes_cierre():
                    self._escribir(paquete)
                for cuantas in (1, 2):
                    if not self.procesador.esperar_liberacion(cuantas, espera):
                        log.warning("el iPhone no confirmó el cierre (%d de 2)", cuantas - 1)
                        break
                else:
                    self._escribir(paquete_asyn(HPD0, REF_VACIA))
            except usb.core.USBError as error:
                log.warning("cierre de QuickTime: %s", error)
        self._parar.set()
        if self._hilo is not None:
            self._hilo.join(LECTURA_MS / 1000 + 2)
        if self._interfaz is not None:
            try:
                usb.util.release_interface(self.dispositivo, self._interfaz)
            except usb.core.USBError as error:
                log.debug("soltar interfaz: %s", error)
            self._interfaz = None
