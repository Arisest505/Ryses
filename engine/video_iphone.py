import asyncio
import contextlib
import functools
import logging
import os
import socket
import struct
import time
import uuid
from typing import Optional

from packaging.version import Version

from pymobiledevice3.remote.core_device.aac_eld import AAC_ELD_ASC_48K_STEREO_480
from pymobiledevice3.remote.core_device import media_stream_offer as _oferta
from pymobiledevice3.remote.core_device.display_service import DisplayService
from pymobiledevice3.remote.core_device.hid_service import TOUCH_AUTH_SETTLE_SECONDS, UniversalHIDServiceService
from pymobiledevice3.remote.core_device.rtp import (
    extend_sequence,
    rtcp_pli,
    rtcp_receiver_report,
    rtcp_sdes,
    rtp_payload,
)
from pymobiledevice3.remote.core_device.screen_stream import depacketize_hevc, is_key_nal, open_media_receiver

log = logging.getLogger("puente.video")

IOS_VIDEO = Version("27.0")
CODEC_H265 = b"h265"
BANDERA_CONFIG = 1 << 62
BANDERA_CLAVE = 1 << 61
NAL_VPS = 32
NAL_SPS = 33
NAL_PPS = 34
NAL_AUD = 35
CADA_RTCP = 1.0
CADA_PLI = 0.5
SILENCIO_REINICIO = 6.0
TOPE_BUFFER = 4 * 1024 * 1024
GIROS = {0: 0, 90: 1, 180: 2, -90: 3, 270: 3}
CANAL_VIDEO = b"V"
CANAL_CONTROL = b"C"
CANAL_MAPEADOR = b"M"
CANAL_AUDIO = b"A"
SALUDO_MAPEADOR = b"\x00"
CODEC_AAC = b"\x00aac"
CODEC_APAGADO = b"\x00\x00\x00\x00"
ASC_AUDIO = bytes(
    v | 0x10 if i == 2 else v for i, v in enumerate(AAC_ELD_ASC_48K_STEREO_480)
)
RELOJ_AUDIO = 48_000
TOPE_GOP_CUADROS = 600
COLA_MINIMO = 24
COLA_LECTURA = 40
COLA_BANDERAS = (2, 3)
COLA_TOLERANCIA = 0.03
TOPE_GOP_BYTES = 8 * 1024 * 1024
MENSAJE_TOQUE = 2
# Calidad del video: Mbps que se le piden al iPhone (0 = lo que manda por defecto, ~6 Mbps).
CALIDADES_MBPS = (0, 10, 20, 30, 40)
BITRATE_ESTANDAR = 6_000_000
MENSAJES_FIJOS = {0: 13, 2: 31, 3: 20, 4: 1, 5: 0, 6: 0, 7: 0, 8: 1, 10: 1, 11: 0, 14: 2, 15: 0, 17: 0, 18: 1, 19: 0, 20: 0, 21: 4}


async def _largo(lector: asyncio.StreamReader, formato: str) -> int:
    return struct.unpack(formato, await lector.readexactly(struct.calcsize(formato)))[0]


async def leer_mensajes(lector: asyncio.StreamReader, tocar) -> None:
    while True:
        tipo = (await lector.readexactly(1))[0]
        if tipo == MENSAJE_TOQUE:
            d = await lector.readexactly(MENSAJES_FIJOS[MENSAJE_TOQUE])
            puntero = struct.unpack_from(">Q", d, 1)[0]
            x, y, ancho, alto = struct.unpack_from(">iiHH", d, 9)
            await tocar(puntero, d[0], x, y, ancho, alto)
        elif tipo in MENSAJES_FIJOS:
            await lector.readexactly(MENSAJES_FIJOS[tipo])
        elif tipo in (1, 22):
            await lector.readexactly(await _largo(lector, ">I"))
        elif tipo == 9:
            await lector.readexactly(9)
            await lector.readexactly(await _largo(lector, ">I"))
        elif tipo == 12:
            await lector.readexactly(6)
            await lector.readexactly(await _largo(lector, ">B"))
            await lector.readexactly(await _largo(lector, ">H"))
        elif tipo == 13:
            await lector.readexactly(2)
            await lector.readexactly(await _largo(lector, ">H"))
        elif tipo == 16:
            await lector.readexactly(await _largo(lector, ">B"))
        else:
            raise ValueError(f"mensaje desconocido del motor: {tipo}")


def calidad_pedida() -> int:
    """Mbps pedidos desde Ryses (variable RYSES_IPHONE_BITRATE). 0 = estándar del iPhone."""
    try:
        valor = int(os.environ.get("RYSES_IPHONE_BITRATE", "0").strip() or 0)
    except ValueError:
        return 0
    return valor if valor in CALIDADES_MBPS else 0


def niveles_bitrate(mbps: int, forma: str = "") -> tuple:
    """La tabla de niveles de la oferta con los Mbps pedidos.

    forma (variable RYSES_IPHONE_NIVELES, para pruebas):
    - "" / "reemplazar": solo el nivel de 6 Mbps pasa a llevar la cifra pedida (oferta con la forma de Apple).
    - "todos": todos los niveles con tope pasan a la cifra pedida.
    - "sin6": se quita el nivel de 6 Mbps y se agrega uno con la cifra pedida."""
    objetivo = mbps * 1_000_000
    base = _oferta._DEFAULT_VIDEO_BITRATE_TIERS
    if forma == "todos":
        return tuple((t, objetivo if t == 0 else b, c) for t, b, c in base)
    if forma == "sin6":
        return tuple(x for x in base if not (x[0] == 0 and x[1] == BITRATE_ESTANDAR)) + ((0, objetivo, 131072),)
    return tuple((t, objetivo if t == 0 and b == BITRATE_ESTANDAR else b, c) for t, b, c in base)


def tamano_pedido() -> Optional[tuple[int, int]]:
    """Tamaño de la transmisión pedido (RYSES_IPHONE_TAM = "anchoxalto", en vertical). None = el del iPhone."""
    valor = os.environ.get("RYSES_IPHONE_TAM", "").strip().lower()
    try:
        ancho, alto = (int(v) for v in valor.split("x"))
    except ValueError:
        return None
    if not (240 <= ancho <= 4096 and 240 <= alto <= 4096):
        return None
    return ancho & ~1, alto & ~1


def blob_video(session_id: int, *, tamano: Optional[tuple[int, int]] = None, allow_rtcp_fb: bool = False,
               tiles_per_frame: int = 1, ltrp_enabled: bool = False, fec_enabled: bool = True,
               rtx_enabled: bool = False, hevc_payload_type: int = 123, avc_payload_type: int = 100,
               hevc_features: str = _oferta._DEFAULT_HEVC_FEATURES, avc_features: str = _oferta._DEFAULT_AVC_FEATURES,
               decoder_name: str = _oferta.DEFAULT_DECODER_NAME, timestamp: int = _oferta._CAPTURED_VIDEO_TIMESTAMP,
               bitrate_tiers: tuple = _oferta._DEFAULT_VIDEO_BITRATE_TIERS) -> bytes:
    """Igual que media_stream_offer.build_media_blob_video, más customVideoWidth/Height (f4/f5) si se pide tamaño."""
    o = _oferta
    ajustes = (
        o._tag(1, 0)
        + o._varint_padded(session_id, 5)
        + o._f_varint(2, 1 if allow_rtcp_fb else 0)
        + o._f_bytes(3, o._codec_bank(hevc_payload_type, hevc_features, 1, res_pair_count=4))
        + o._f_bytes(3, o._codec_bank(avc_payload_type, avc_features, 14, res_pair_count=2))
        + (o._f_varint(4, tamano[0]) + o._f_varint(5, tamano[1]) if tamano else b"")
        + (o._f_varint(6, tiles_per_frame) if tiles_per_frame != 1 else b"")
        + o._f_varint(7, 1 if ltrp_enabled else 0)
        + o._f_varint(8, 63)
        + (o._f_varint(10, 1) if fec_enabled else b"")
        + (o._f_varint(11, 1) if rtx_enabled else b"")
        + o._f_varint(12, 1)
    )
    return o._build_top_level(settings_field=5, settings_body=ajustes, decoder_name=decoder_name,
                              timestamp=timestamp, bitrate_tiers=bitrate_tiers)


def rtcp_tmmbr(nuestro: int, suyo: int, bps: int, sobrecarga: int = 40) -> bytes:
    """RTCP TMMBR (RFC 5104, PT=205 FMT=3): pide al iPhone un bitrate máximo de ``bps``."""
    exponente, mantisa = 0, max(0, int(bps))
    while mantisa >= (1 << 17):
        mantisa >>= 1
        exponente += 1
    fci = struct.pack(">II", suyo, (exponente << 26) | (mantisa << 9) | (sobrecarga & 0x1FF))
    return struct.pack(">BBHII", 0x83, 205, 4, nuestro, 0) + fci


@contextlib.contextmanager
def oferta_con_calidad(mbps: int, tamano: Optional[tuple[int, int]] = None):
    """Mientras dura, la oferta de video lleva los Mbps pedidos y, si se pide, el tamaño de la transmisión."""
    if not mbps and not tamano:
        yield
        return
    niveles = niveles_bitrate(mbps, os.environ.get("RYSES_IPHONE_NIVELES", "").strip().lower()) if mbps else _oferta._DEFAULT_VIDEO_BITRATE_TIERS
    original = _oferta.build_media_blob_video
    _oferta.build_media_blob_video = functools.partial(blob_video, tamano=tamano, bitrate_tiers=niveles)
    try:
        yield
    finally:
        _oferta.build_media_blob_video = original


class Bits:
    def __init__(self, datos: bytes) -> None:
        self.datos = datos
        self.pos = 0

    def bit(self, pos: int) -> int:
        return (self.datos[pos >> 3] >> (7 - (pos & 7))) & 1

    def u(self, n: int) -> int:
        v = 0
        for _ in range(n):
            v = (v << 1) | self.bit(self.pos)
            self.pos += 1
        return v

    def ue(self) -> int:
        ceros = 0
        while self.u(1) == 0:
            ceros += 1
            if ceros > 31:
                raise ValueError("ue invalido")
        return (1 << ceros) - 1 + self.u(ceros)


class Escritor:
    def __init__(self) -> None:
        self.bits: list[int] = []

    def u(self, v: int, n: int) -> None:
        for i in range(n - 1, -1, -1):
            self.bits.append((v >> i) & 1)

    def ue(self, v: int) -> None:
        n = (v + 1).bit_length()
        self.u(0, n - 1)
        self.u(v + 1, n)

    def datos(self) -> bytes:
        bits = self.bits + [0] * (-len(self.bits) % 8)
        return bytes(int("".join(map(str, bits[i : i + 8])), 2) for i in range(0, len(bits), 8))


def a_rbsp(datos: bytes) -> bytes:
    salida = bytearray()
    ceros = 0
    for b in datos:
        if ceros >= 2 and b == 3:
            ceros = 0
            continue
        salida.append(b)
        ceros = ceros + 1 if b == 0 else 0
    return bytes(salida)


def a_ebsp(datos: bytes) -> bytes:
    salida = bytearray()
    ceros = 0
    for b in datos:
        if ceros >= 2 and b <= 3:
            salida.append(3)
            ceros = 0
        salida.append(b)
        ceros = ceros + 1 if b == 0 else 0
    return bytes(salida)


def tam_activo(nal: bytes, ancho: int, alto: int, contenido: tuple[int, int] = (0, 0)) -> Optional[tuple[int, int]]:
    if len(nal) < COLA_MINIMO or ancho <= 0 or alto <= 0:
        return None
    cola = a_rbsp(nal[-COLA_LECTURA:])
    if len(cola) < 9 or cola[-1] not in COLA_BANDERAS:
        return None
    x, y, w, h = struct.unpack(">HHHH", cola[-9:-1])
    if x or y or w > ancho or h > alto or w * 4 < ancho or h * 4 < alto:
        return None
    corto, largo = sorted(contenido) if all(contenido) else sorted((ancho, alto))
    forma = min(w, h) / max(w, h)
    if abs(forma - corto / largo) > COLA_TOLERANCIA * corto / largo:
        return None
    return w, h


def recortar_sps(nal: bytes, ancho: int, alto: int, activo: Optional[tuple[int, int]] = None) -> tuple[bytes, int, int]:
    rbsp = a_rbsp(nal[2:])
    lector = Bits(rbsp)
    lector.u(4)
    subcapas = lector.u(3)
    lector.u(1)
    lector.u(88)
    lector.u(8)
    presentes = [(lector.u(1), lector.u(1)) for _ in range(subcapas)]
    if subcapas > 0:
        for _ in range(subcapas, 8):
            lector.u(2)
    for perfil, nivel in presentes:
        if perfil:
            lector.u(88)
        if nivel:
            lector.u(8)
    lector.ue()
    croma = lector.ue()
    if croma == 3:
        lector.u(1)
    w = lector.ue()
    h = lector.ue()
    fin_tam = lector.pos
    if lector.u(1):
        izq, der, arr, aba = lector.ue(), lector.ue(), lector.ue(), lector.ue()
        sub_w = 2 if croma in (1, 2) else 1
        sub_h = 2 if croma == 1 else 1
        return nal, w - (izq + der) * sub_w, h - (arr + aba) * sub_h
    resto = lector.pos
    sub_w = 2 if croma in (1, 2) else 1
    sub_h = 2 if croma == 1 else 1
    if activo is not None:
        ancho, alto = min(w, activo[0]), min(h, activo[1])
    elif ancho > 0 and alto > 0:
        escala = min(1.0, w / ancho)
        ancho, alto = min(w, round(ancho * escala)), min(h, round(alto * escala))
    der = max(0, (w - ancho) // sub_w) if ancho > 0 else 0
    aba = max(0, (h - alto) // sub_h) if alto > 0 else 0
    if der == 0 and aba == 0:
        return nal, w, h
    ultimo = len(rbsp) * 8 - 1
    while ultimo > resto and lector.bit(ultimo) == 0:
        ultimo -= 1
    escritor = Escritor()
    escritor.bits = [lector.bit(i) for i in range(fin_tam)]
    escritor.u(1, 1)
    escritor.ue(0)
    escritor.ue(der)
    escritor.ue(0)
    escritor.ue(aba)
    lector.pos = resto
    while lector.pos < ultimo:
        escritor.bits.append(lector.bit(lector.pos))
        lector.pos += 1
    escritor.u(1, 1)
    return nal[:2] + a_ebsp(escritor.datos()), w - der * sub_w, h - aba * sub_h


def anexo_b(nals: list[bytes]) -> bytes:
    return b"".join(b"\x00\x00\x00\x01" + n for n in nals)


def soporta_video(version: str) -> bool:
    try:
        return Version(version) >= IOS_VIDEO
    except Exception:
        return False


class Emisor:
    def __init__(self, escritor: asyncio.StreamWriter, contenido: tuple[int, int], grados: int) -> None:
        self.escritor = escritor
        self.contenido = contenido
        self.grados = grados
        self.tam: Optional[tuple[int, int]] = None
        self.codificado: Optional[tuple[int, int]] = None
        self.activo: Optional[tuple[int, int]] = None
        self.config_enviada: Optional[bytes] = None
        self.inicio_ts: Optional[int] = None
        self.ts_ext = 0
        self.ultimo_pts: Optional[int] = None
        self.ultima_llegada = 0.0
        self.cuadros = 0
        self.bytes = 0
        self.descartados = 0

    def _sesion(self) -> bytes:
        assert self.tam is not None
        giro = GIROS.get(self.grados, 0)
        return bytes([0x80, 0x4C, giro, 0]) + struct.pack(">II", *self.tam)

    def girar(self, grados: int) -> None:
        if grados == self.grados:
            return
        self.grados = grados
        if self.tam is not None:
            self.escritor.write(self._sesion())

    def saturado(self) -> bool:
        transporte = self.escritor.transport
        return transporte is not None and transporte.get_write_buffer_size() > TOPE_BUFFER

    def _pts(self, ts: int) -> int:
        if self.inicio_ts is None:
            self.inicio_ts = ts
            self.ts_ext = ts
        else:
            delta = (ts - (self.ts_ext & 0xFFFFFFFF)) & 0xFFFFFFFF
            if delta >= 0x80000000:
                delta -= 0x100000000
            self.ts_ext += delta
        ahora = time.monotonic()
        pts = max(0, (self.ts_ext - self.inicio_ts) * 1_000_000 // 90_000)
        if self.ultimo_pts is not None and pts <= self.ultimo_pts:
            pts = self.ultimo_pts + max(1, int((ahora - self.ultima_llegada) * 1_000_000))
        self.ultimo_pts = pts
        self.ultima_llegada = ahora
        return pts

    def enviar(self, au: list[bytes], ts: int, clave: bool) -> bool:
        vps = sps = pps = None
        resto = []
        for nal in au:
            tipo = (nal[0] >> 1) & 0x3F
            if tipo == NAL_VPS:
                vps = nal
            elif tipo == NAL_SPS:
                sps = nal
            elif tipo == NAL_PPS:
                pps = nal
            elif tipo != NAL_AUD:
                resto.append(nal)
        activo = None
        if resto and (sps is not None or self.codificado is not None):
            with contextlib.suppress(Exception):
                if sps is not None:
                    self.codificado = recortar_sps(sps, 0, 0)[1:]
                activo = tam_activo(resto[-1], *self.codificado, self.contenido)
                if activo == self.codificado:
                    activo = None
        if sps is not None:
            try:
                sps, w, h = recortar_sps(sps, *self.contenido, activo)
            except Exception:
                log.warning("no se pudo ajustar el tamaño del video", exc_info=True)
                w, h = self.contenido
            self.activo = activo
            primera = self.tam is None
            if (w, h) != self.tam:
                self.tam = (w, h)
                if primera:
                    self.escritor.write(CODEC_H265)
                    log.info("video %dx%d (pantalla %dx%d)", w, h, *self.contenido)
                else:
                    log.info("el video cambio a %dx%d (codificado %s, activo %s)", w, h, self.codificado, activo)
                self.escritor.write(self._sesion())
        elif activo is not None and activo != self.activo:
            self.activo = activo
            log.info("el tamaño activo cambio a %dx%d sin cuadro clave (se muestra %s)", *activo, self.tam)
        if self.tam is None:
            self.descartados += 1
            return False
        if vps and sps and pps:
            config = anexo_b([vps, sps, pps])
            if config != self.config_enviada:
                self.escritor.write(struct.pack(">QI", BANDERA_CONFIG, len(config)) + config)
                self.config_enviada = config
        if not resto:
            return True
        datos = anexo_b(resto)
        banderas = self._pts(ts) | (BANDERA_CLAVE if clave else 0)
        self.escritor.write(struct.pack(">QI", banderas, len(datos)) + datos)
        self.cuadros += 1
        self.bytes += len(datos)
        return True



class EmisorAudio:
    def __init__(self, escritor: asyncio.StreamWriter) -> None:
        self.escritor = escritor
        self.inicio_ts: Optional[int] = None
        self.ts_ext = 0
        self.ultimo_pts = -1
        self.paquetes = 0
        self.descartados = 0
        escritor.write(CODEC_AAC + struct.pack(">QI", BANDERA_CONFIG, len(ASC_AUDIO)) + ASC_AUDIO)

    def enviar(self, carga: bytes, ts: int) -> None:
        if self.inicio_ts is None:
            self.inicio_ts = ts
            self.ts_ext = ts
        else:
            delta = (ts - (self.ts_ext & 0xFFFFFFFF)) & 0xFFFFFFFF
            if delta >= 0x80000000:
                delta -= 0x100000000
            self.ts_ext += delta
        pts = max(self.ultimo_pts + 1, (self.ts_ext - self.inicio_ts) * 1_000_000 // RELOJ_AUDIO)
        self.ultimo_pts = pts
        transporte = self.escritor.transport
        if transporte is not None and transporte.get_write_buffer_size() > TOPE_BUFFER:
            self.descartados += 1
            return
        self.escritor.write(struct.pack(">QI", pts, len(carga)) + carga)
        self.paquetes += 1


class Receptor:
    def __init__(self) -> None:
        self.emisor: Optional[Emisor] = None
        self.gop: list[tuple[list[bytes], int, bool]] = []
        self.gop_bytes = 0
        self.mayor_seq = 0
        self.ultimo_dato = time.monotonic()
        self.necesita_clave = True
        self.ultimo_pli = 0.0
        self.plis = 0
        self.perdidas = 0
        self.paquetes = 0
        self.cuadros = 0
        self.bytes = 0
        self.parametros: dict[int, bytes] = {}

    def _con_parametros(self, au: list[bytes]) -> list[bytes]:
        if len(self.parametros) < 3 or any(((nal[0] >> 1) & 0x3F) == NAL_SPS for nal in au):
            return au
        return [self.parametros[NAL_VPS], self.parametros[NAL_SPS], self.parametros[NAL_PPS]] + au

    def _guardar(self, au: list[bytes], ts: int, clave: bool, corrupta: bool) -> None:
        if corrupta:
            self.gop = []
            self.gop_bytes = 0
        elif clave:
            completa = self._con_parametros(au)
            self.gop = [(completa, ts, True)]
            self.gop_bytes = sum(len(nal) for nal in completa)
        elif self.gop:
            self.gop.append((au, ts, False))
            self.gop_bytes += sum(len(nal) for nal in au)
            if len(self.gop) > TOPE_GOP_CUADROS or self.gop_bytes > TOPE_GOP_BYTES:
                self.gop = []
                self.gop_bytes = 0

    def conectar(self, emisor: Optional[Emisor]) -> None:
        self.emisor = emisor
        self.necesita_clave = True
        self.ultimo_pli = 0.0
        if emisor is None or not self.gop:
            return
        enviados = 0
        for au, ts, clave in self.gop:
            if not emisor.enviar(au, ts, clave):
                break
            enviados += 1
        if enviados == len(self.gop):
            self.necesita_clave = False
        log.info("se mandaron %d de %d cuadros guardados al motor", enviados, len(self.gop))

    async def correr(self, transporte, pedir_clave) -> None:
        fu = bytearray()
        au: list[bytes] = []
        nals: list[bytes] = []
        ultima_seq: Optional[int] = None
        corrupta = False
        clave = False
        while True:
            datos = await transporte.recv()
            self.ultimo_dato = time.monotonic()
            carga = rtp_payload(datos)
            if carga is None:
                continue
            self.paquetes += 1
            self.bytes += len(carga)
            seq = int.from_bytes(datos[2:4], "big")
            self.mayor_seq = extend_sequence(self.mayor_seq, seq)
            if ultima_seq is not None and seq != ((ultima_seq + 1) & 0xFFFF):
                if ((seq - ultima_seq) & 0xFFFF) < 0x8000:
                    self.perdidas += (seq - ultima_seq - 1) & 0xFFFF
                fu.clear()
                corrupta = True
            if ultima_seq is None or ((seq - ultima_seq) & 0xFFFF) < 0x8000:
                ultima_seq = seq
            emisor = self.emisor
            nals.clear()
            depacketize_hevc(carga, fu, nals)
            for nal in nals:
                if not nal:
                    continue
                tipo = (nal[0] >> 1) & 0x3F
                if tipo in (NAL_VPS, NAL_SPS, NAL_PPS):
                    self.parametros[tipo] = nal
                if is_key_nal(tipo):
                    clave = True
                au.append(nal)
            if (datos[1] >> 7) & 1:
                if au:
                    self.cuadros += 1
                    self._guardar(au, int.from_bytes(datos[4:8], "big"), clave, corrupta)
                if au and emisor is not None:
                    ts = int.from_bytes(datos[4:8], "big")
                    if clave and emisor.tam is None:
                        au = self._con_parametros(au)
                    if corrupta or (self.necesita_clave and not clave) or (emisor.saturado() and not clave):
                        emisor.descartados += 1
                        self.necesita_clave = True
                        await self._pli(pedir_clave)
                    elif emisor.enviar(au, ts, clave):
                        if clave:
                            self.necesita_clave = False
                    else:
                        self.necesita_clave = True
                        await self._pli(pedir_clave)
                au = []
                clave = False
                corrupta = False

    async def _pli(self, pedir_clave) -> None:
        ahora = time.monotonic()
        if ahora - self.ultimo_pli < CADA_PLI:
            return
        self.ultimo_pli = ahora
        self.plis += 1
        await pedir_clave()


class Audio:
    def __init__(self, rsd, ip_iphone: str, sesion_id: uuid.UUID) -> None:
        self.rsd = rsd
        self.ip_iphone = ip_iphone
        self.sesion_id = sesion_id
        self.servicio: Optional[DisplayService] = None
        self.transporte = None
        self.tareas: list[asyncio.Task] = []
        self.emisor: Optional[EmisorAudio] = None
        self.candado = asyncio.Lock()
        self.fallo = False
        self.paquetes = 0
        self.mayor_seq = 0

    async def asegurar(self) -> bool:
        async with self.candado:
            if self.tareas and not self.tareas[0].done():
                return True
            if self.fallo:
                return False
            await self.cerrar()
            servicio = DisplayService(self.rsd)
            try:
                await servicio.__aenter__()
                self.servicio = servicio
                transporte, ip_local = open_media_receiver(servicio, (4 * 1024 * 1024, 1024 * 1024))
                self.transporte = transporte
                respuesta = await asyncio.wait_for(
                    servicio.start_audio_stream(
                        receiver_ip=ip_local,
                        receiver_port=transporte.port,
                        sender_ip=self.ip_iphone,
                        client_session_id=self.sesion_id,
                    ),
                    timeout=25.0,
                )
            except Exception:
                log.warning("el iPhone no abrio el audio", exc_info=True)
                self.fallo = True
                await self.cerrar()
                return False
            config = respuesta.get("connection", {}).get("streamConfig", {})
            puerto = int(config.get("SourcePort", 0))
            nuestro = int(config.get("RemoteSSRC", 0))
            suyo = int(config.get("LocalSSRC", 0))
            log.info(
                "audio listo: tipo %s, modo %s, puerto %s, rtcp %s",
                config.get("RxPayloadType"),
                config.get("AudioStreamMode"),
                puerto,
                "si" if puerto and nuestro and suyo else "no",
            )
            log.info(
                "lo que acepto el iPhone para el audio: %s",
                {k: (v.hex()[:64] if isinstance(v, bytes) else v) for k, v in sorted(config.items())},
            )
            self.tareas = [asyncio.create_task(self._recibir(transporte))]
            if puerto and nuestro and suyo:
                self.tareas.append(asyncio.create_task(self._rtcp(transporte, puerto, nuestro, suyo)))
            return True

    async def _recibir(self, transporte) -> None:
        while True:
            datos = await transporte.recv()
            carga = rtp_payload(datos)
            if carga is None:
                continue
            self.paquetes += 1
            self.mayor_seq = extend_sequence(self.mayor_seq, int.from_bytes(datos[2:4], "big"))
            emisor = self.emisor
            if carga and emisor is not None:
                emisor.enviar(carga, int.from_bytes(datos[4:8], "big"))

    async def _rtcp(self, transporte, puerto: int, nuestro: int, suyo: int) -> None:
        while True:
            await asyncio.sleep(CADA_RTCP)
            paquete = rtcp_receiver_report(nuestro, suyo, self.mayor_seq) + rtcp_sdes(nuestro)
            with contextlib.suppress(Exception):
                await transporte.sendto(paquete, self.ip_iphone, puerto)

    async def cerrar(self) -> None:
        tareas, self.tareas = self.tareas, []
        for tarea in tareas:
            tarea.cancel()
        for tarea in tareas:
            with contextlib.suppress(BaseException):
                await tarea
        if self.transporte is not None:
            with contextlib.suppress(Exception):
                self.transporte.close()
            self.transporte = None
        if self.servicio is not None:
            with contextlib.suppress(BaseException):
                await self.servicio.__aexit__(None, None, None)
            self.servicio = None


class Video:
    def __init__(self, rsd, display_id: int, contenido: tuple[int, int], grados: int, emitir, legado=None) -> None:
        self.rsd = rsd
        self.legado = legado
        self.display_id = display_id
        self.contenido = contenido
        self.grados = grados
        self.emitir = emitir
        self.puerto = 0
        self.puerto_mando = 0
        self.receptor = Receptor()
        self.emisor: Optional[Emisor] = None
        self.motor: Optional[asyncio.Task] = None
        self.motor_audio: Optional[asyncio.Task] = None
        self.audio: Optional[Audio] = None
        self.mandos: dict[bytes, asyncio.Task] = {}
        self.control = None
        self.mapeador = None
        self.legado_fijo = False

    @property
    def disponible(self) -> bool:
        return soporta_video(self.rsd.product_version)

    def girar(self, grados: int) -> None:
        self.grados = grados
        if self.emisor is not None:
            self.emisor.girar(grados)

    @property
    def con_legado(self) -> bool:
        return self.legado is not None and self.legado.activo

    def resumen(self) -> str:
        if self.legado is not None:
            return self.legado.resumen()
        e = self.emisor
        return (
            f"motor={'si' if e else 'no'} paquetes={self.receptor.paquetes} "
            f"cuadros={e.cuadros if e else 0} kb={(e.bytes // 1024) if e else 0} "
            f"descartados={e.descartados if e else 0} perdidos={self.receptor.perdidas} pli={self.receptor.plis}"
        )

    @contextlib.asynccontextmanager
    async def sesion(self):
        self.legado_fijo = self.con_legado
        if self.legado is not None and not self.legado_fijo:
            raise ConnectionError("Se cerró Legacy antes de abrir el control")
        if not self.disponible or self.legado_fijo:
            if self.legado_fijo:
                log.info("iOS %s: toques con video legacy", self.rsd.product_version)
            else:
                log.info("iOS %s: toques sin transmision", self.rsd.product_version)
            servidor = await asyncio.start_server(self._atender, "127.0.0.1", 0)
            self.puerto_mando = servidor.sockets[0].getsockname()[1]
            log.info("%s en 127.0.0.1:%d", "video legacy y control" if self.legado_fijo else "control sin video", self.puerto_mando)
            try:
                async with UniversalHIDServiceService(self.rsd) as hid:
                    yield hid
            finally:
                servidor.close()
                for conexion in (self.motor, self.motor_audio, *self.mandos.values()):
                    if conexion is None:
                        continue
                    conexion.cancel()
                    with contextlib.suppress(BaseException):
                        await conexion
                self.puerto_mando = 0
            return
        ip_iphone = self.rsd.service.address[0]
        display = DisplayService(self.rsd)
        await display.__aenter__()
        tareas: list[asyncio.Task] = []
        servidor = None
        transporte = None
        sesion_id = uuid.uuid4()
        try:
            transporte, ip_local = open_media_receiver(display, (8 * 1024 * 1024, 4 * 1024 * 1024))
            mbps = calidad_pedida()
            tamano = tamano_pedido()
            log.info(
                "calidad pedida: %s, tamaño %s, niveles %s",
                f"{mbps} Mbps" if mbps else "estándar del iPhone",
                f"{tamano[0]}x{tamano[1]}" if tamano else "del iPhone",
                os.environ.get("RYSES_IPHONE_NIVELES", "") or "reemplazar",
            )
            try:
                with oferta_con_calidad(mbps, tamano):
                    respuesta = await asyncio.wait_for(
                        display.start_video_stream(
                            receiver_ip=ip_local,
                            receiver_port=transporte.port,
                            sender_ip=ip_iphone,
                            display_id=self.display_id,
                            client_session_id=sesion_id,
                            allow_rtcp_fb=bool(mbps),
                        ),
                        timeout=10.0,
                    )
            except asyncio.TimeoutError as exc:
                raise RuntimeError("El iPhone no abrio la transmision; reinicialo y vuelve a conectarlo") from exc
            config = respuesta.get("connection", {}).get("streamConfig", {})
            puerto_iphone = int(config.get("SourcePort", 0))
            nuestro = int(config.get("RemoteSSRC", 0))
            suyo = int(config.get("LocalSSRC", 0))
            log.info(
                "transmision lista: %sx%s, puerto %s, rtcp %s",
                config.get("CustomWidth"),
                config.get("CustomHeight"),
                puerto_iphone,
                "si" if puerto_iphone and nuestro and suyo else "no",
            )
            log.info(
                "lo que acepto el iPhone: %s",
                {k: (v.hex()[:64] if isinstance(v, bytes) else v) for k, v in sorted(config.items())},
            )

            async def pedir_clave() -> None:
                if puerto_iphone and nuestro and suyo:
                    with contextlib.suppress(Exception):
                        await transporte.sendto(rtcp_pli(nuestro, suyo), ip_iphone, puerto_iphone)

            async def rtcp() -> None:
                while True:
                    await asyncio.sleep(CADA_RTCP)
                    if puerto_iphone and nuestro and suyo:
                        paquete = rtcp_receiver_report(nuestro, suyo, self.receptor.mayor_seq) + rtcp_sdes(nuestro)
                        if mbps:
                            paquete += rtcp_tmmbr(nuestro, suyo, mbps * 1_000_000)
                        with contextlib.suppress(Exception):
                            await transporte.sendto(paquete, ip_iphone, puerto_iphone)

            self._pedir_clave = pedir_clave
            await asyncio.sleep(TOUCH_AUTH_SETTLE_SECONDS)
            tareas.append(asyncio.create_task(self.receptor.correr(transporte, pedir_clave)))
            tareas.append(asyncio.create_task(rtcp()))
            if self.disponible:
                self.audio = Audio(self.rsd, ip_iphone, sesion_id)
                servidor = await asyncio.start_server(self._atender, "127.0.0.1", 0)
                self.puerto = servidor.sockets[0].getsockname()[1]
                log.info("video en 127.0.0.1:%d", self.puerto)
            async with UniversalHIDServiceService(self.rsd) as hid:
                yield hid
        finally:
            for conexion in (self.motor, self.motor_audio, *self.mandos.values()):
                if conexion is not None:
                    conexion.cancel()
                    with contextlib.suppress(BaseException):
                        await conexion
            if servidor is not None:
                servidor.close()
            for tarea in tareas:
                tarea.cancel()
            for tarea in tareas:
                with contextlib.suppress(BaseException):
                    await tarea
            if self.audio is not None:
                for tarea in self.audio.tareas:
                    tarea.cancel()
            with contextlib.suppress(Exception):
                await display.stop_media_stream(stop_all=True)
            if self.audio is not None:
                await self.audio.cerrar()
                self.audio = None
            if transporte is not None:
                with contextlib.suppress(Exception):
                    transporte.close()
            with contextlib.suppress(BaseException):
                await display.__aexit__(None, None, None)

    def vigilar(self) -> Optional[str]:
        if self.legado is not None and self.legado.callado():
            return "el iPhone dejo de mandar video legacy"
        if self.emisor is not None and time.monotonic() - self.receptor.ultimo_dato > SILENCIO_REINICIO:
            return "el iPhone dejo de mandar video"
        return None

    async def _atender(self, lector: asyncio.StreamReader, escritor: asyncio.StreamWriter) -> None:
        try:
            canal = await asyncio.wait_for(lector.readexactly(1), 5.0)
        except (asyncio.TimeoutError, asyncio.IncompleteReadError, ConnectionError):
            escritor.close()
            return
        sock = escritor.get_extra_info("socket")
        if sock is not None:
            with contextlib.suppress(OSError):
                sock.setsockopt(socket.IPPROTO_TCP, socket.TCP_NODELAY, 1)
        if canal in (CANAL_CONTROL, CANAL_MAPEADOR):
            await self._atender_mando(canal, lector, escritor)
        elif self.legado_fijo and canal == CANAL_VIDEO:
            await self._atender_video_legado(lector, escritor)
        elif self.legado_fijo and canal == CANAL_AUDIO:
            await self._atender_audio_legado(lector, escritor)
        elif not self.disponible:
            escritor.close()
        elif canal == CANAL_VIDEO:
            await self._atender_video(lector, escritor)
        elif canal == CANAL_AUDIO:
            await self._atender_audio(lector, escritor)
        else:
            escritor.close()

    async def _atender_mando(self, canal: bytes, lector: asyncio.StreamReader, escritor: asyncio.StreamWriter) -> None:
        mapeador = canal == CANAL_MAPEADOR
        atender = self.mapeador if mapeador else self.control
        activo = self.mandos.get(canal)
        if atender is None or (activo is not None and not activo.done()):
            escritor.close()
            return
        self.mandos[canal] = asyncio.current_task()
        quien = "el mapeador" if mapeador else "el motor"
        log.info("%s abrio el control", quien)
        try:
            if mapeador:
                escritor.write(SALUDO_MAPEADOR)
                await escritor.drain()
            await atender(lector)
        except (ConnectionError, asyncio.IncompleteReadError, asyncio.CancelledError):
            pass
        except ValueError as exc:
            log.warning("control de %s: %s", quien, exc)
        finally:
            log.info("%s cerro el control", quien)
            escritor.close()

    async def _atender_audio(self, lector: asyncio.StreamReader, escritor: asyncio.StreamWriter) -> None:
        audio = self.audio
        if audio is None or (self.motor_audio is not None and not self.motor_audio.done()):
            escritor.close()
            return
        self.motor_audio = asyncio.current_task()
        try:
            if not await audio.asegurar():
                escritor.write(CODEC_APAGADO)
                with contextlib.suppress(Exception):
                    await escritor.drain()
                log.info("el motor pidio el audio, pero el iPhone no lo abrio")
                return
            emisor = EmisorAudio(escritor)
            audio.emisor = emisor
            log.info("el motor se conecto al audio")
            try:
                while True:
                    if not await lector.read(4096):
                        break
            finally:
                if audio.emisor is emisor:
                    audio.emisor = None
                log.info(
                    "el motor cerro el audio (recibidos=%d enviados=%d descartados=%d)",
                    audio.paquetes,
                    emisor.paquetes,
                    emisor.descartados,
                )
        except (ConnectionError, asyncio.IncompleteReadError, asyncio.CancelledError):
            pass
        finally:
            escritor.close()

    async def _atender_video(self, lector: asyncio.StreamReader, escritor: asyncio.StreamWriter) -> None:
        if self.motor is not None and not self.motor.done():
            escritor.close()
            return
        self.motor = asyncio.current_task()
        self.emisor = Emisor(escritor, self.contenido, self.grados)
        self.receptor.conectar(self.emisor)
        log.info("el motor se conecto al video")
        try:
            await self._pedir_clave()
            while True:
                if not await lector.read(4096):
                    break
        except (ConnectionError, asyncio.IncompleteReadError, asyncio.CancelledError):
            pass
        finally:
            log.info("el motor cerro el video (%s)", self.resumen())
            self.receptor.conectar(None)
            self.emisor = None
            escritor.close()

    async def _atender_audio_legado(self, lector: asyncio.StreamReader, escritor: asyncio.StreamWriter) -> None:
        from video_legado import EmisorPCM

        if self.motor_audio is not None and not self.motor_audio.done():
            escritor.close()
            return
        self.motor_audio = asyncio.current_task()
        emisor = EmisorPCM(escritor)
        self.legado.conectar_audio(emisor)
        log.info("el motor se conecto al audio legacy")
        try:
            while await lector.read(4096):
                pass
        except (ConnectionError, asyncio.IncompleteReadError, asyncio.CancelledError):
            pass
        finally:
            log.info("el motor cerro el audio legacy (enviados=%d descartados=%d)", emisor.paquetes, emisor.descartados)
            if self.legado.emisor_audio is emisor:
                self.legado.conectar_audio(None)
            escritor.close()

    async def _atender_video_legado(self, lector: asyncio.StreamReader, escritor: asyncio.StreamWriter) -> None:
        from video_legado import EmisorH264

        if self.motor is not None and not self.motor.done():
            escritor.close()
            return
        self.motor = asyncio.current_task()
        emisor = EmisorH264(escritor)
        self.legado.conectar(emisor)
        log.info("el motor se conecto al video legacy")
        try:
            while True:
                if not await lector.read(4096):
                    break
        except (ConnectionError, asyncio.IncompleteReadError, asyncio.CancelledError):
            pass
        finally:
            log.info("el motor cerro el video legacy (%s)", self.legado.resumen())
            if self.legado.emisor is emisor:
                self.legado.conectar(None)
            escritor.close()
