import asyncio
import logging
import os
import struct
import threading
import time
from typing import Optional

import video_qt
import winusb_qt

log = logging.getLogger("puente.legado")

CODEC_H264 = b"h264"
CODEC_PCM = b"\x00raw"
BANDERA_CONFIG = 1 << 62
BANDERA_CLAVE = 1 << 61
TOPE_BUFFER = 512 * 1024
TOPE_BUFFER_AUDIO = 64 * 1024
TOPE_COLA = 20
CUADRO_US = 16_667
ESPERA_REENUMERAR = 1.5
ESPERA_DESACTIVAR = 8.0
SILENCIO = 6.0
FRECUENCIA = 48000
BYTES_POR_MUESTRA = 4
MODOS = ("nuevo", "legacy")


def modo_pedido() -> str:
    valor = os.environ.get("RYSES_IPHONE_VIDEO", "").strip().lower()
    return valor if valor in MODOS else "nuevo"


def audio_compatible(asbd: Optional[tuple]) -> bool:
    if not asbd:
        return True
    frecuencia, formato, banderas, _, _, _, canales, bits = asbd[:8]
    return (
        int(frecuencia) == FRECUENCIA
        and formato == video_qt.LPCM
        and canales == 2
        and bits == 16
        and banderas & 0x4
        and not banderas & 0x3
    )


class EmisorH264:
    def __init__(self, escritor: asyncio.StreamWriter) -> None:
        self.escritor = escritor
        self.tam: Optional[tuple[int, int]] = None
        self.config: Optional[bytes] = None
        self.esperando_clave = True
        self.inicio: Optional[float] = None
        self.ultimo_pts = -1
        self.cuadros = 0
        self.bytes = 0
        self.descartados = 0

    def saturado(self) -> bool:
        transporte = self.escritor.transport
        return transporte is not None and transporte.get_write_buffer_size() > TOPE_BUFFER

    def enviar(self, cuadro: video_qt.Cuadro) -> None:
        if not cuadro.ancho or not cuadro.alto or self.saturado():
            self.esperando_clave = True
            self.descartados += 1
            return
        if self.esperando_clave and not cuadro.clave:
            self.descartados += 1
            return
        tam = (cuadro.ancho, cuadro.alto)
        if self.tam is None:
            self.escritor.write(CODEC_H264)
            log.info("video legacy %dx%d", *tam)
        if tam != self.tam:
            if self.tam is not None:
                log.info("el video legacy cambio a %dx%d", *tam)
            self.tam = tam
            self.escritor.write(bytes([0x80, 0x4C, 0, 0]) + struct.pack(">II", *tam))
        if cuadro.clave and cuadro.parametros:
            config = video_qt.anexo_b(cuadro.parametros)
            if config != self.config:
                self.escritor.write(struct.pack(">QI", BANDERA_CONFIG, len(config)) + config)
                self.config = config
        self.esperando_clave = False
        if self.inicio is None:
            self.inicio = cuadro.pts
        pts = int((cuadro.pts - self.inicio) * 1_000_000)
        if pts <= self.ultimo_pts:
            pts = self.ultimo_pts + CUADRO_US
            self.inicio = cuadro.pts - pts / 1_000_000
        self.ultimo_pts = pts
        self.escritor.write(struct.pack(">QI", pts | (BANDERA_CLAVE if cuadro.clave else 0), len(cuadro.datos)) + cuadro.datos)
        self.cuadros += 1
        self.bytes += len(cuadro.datos)


class EmisorPCM:
    def __init__(self, escritor: asyncio.StreamWriter) -> None:
        self.escritor = escritor
        self.muestras = 0
        self.paquetes = 0
        self.descartados = 0
        escritor.write(CODEC_PCM)

    def enviar(self, datos: bytes) -> None:
        pts = self.muestras * 1_000_000 // FRECUENCIA
        self.muestras += len(datos) // BYTES_POR_MUESTRA
        transporte = self.escritor.transport
        if transporte is not None and transporte.get_write_buffer_size() > TOPE_BUFFER_AUDIO:
            self.descartados += 1
            return
        self.escritor.write(struct.pack(">QI", pts, len(datos)) + datos)
        self.paquetes += 1


class Legado:
    def __init__(self) -> None:
        self.interfaz: Optional[winusb_qt.Interfaz] = None
        self.sesion: Optional[winusb_qt.SesionWinUSB] = None
        self.loop: Optional[asyncio.AbstractEventLoop] = None
        self.emisor: Optional[EmisorH264] = None
        self.emisor_audio: Optional[EmisorPCM] = None
        self.udid = ""
        self.cuadros = 0
        self.atrasados = 0
        self.audios = 0
        self.ultimo = 0.0
        self.formato_audio: Optional[tuple] = None
        self.codigo = ""
        self.aviso = ""
        self._usado = False
        self._pendientes = 0
        self._saltar = False
        self._cuenta = threading.Lock()
        self._candado = threading.Lock()
        self._terminado = threading.Event()
        self._cerrado = False
        self._audio_rechazado = False
        self.sin_driver = False
        self.primero = threading.Event()
        self._inicio_video: list[video_qt.Cuadro] = []
        self._bytes_inicio = 0
        self.intento_consumido = False

    @property
    def activo(self) -> bool:
        return self.sesion is not None and self.sesion.vivo()

    def muerto(self) -> bool:
        return not self._cerrado and self.sesion is not None and not self.sesion.vivo()

    def callado(self) -> bool:
        return self.activo and time.monotonic() - self.ultimo > SILENCIO

    def motivo(self) -> str:
        sesion = self.sesion
        if sesion is None:
            return ""
        if sesion.procesador.motivo:
            return sesion.procesador.motivo
        return str(getattr(sesion.error, "detalle", sesion.error)) if sesion.error else ""

    def preparar(self, udid: str) -> bool:
        with self._candado:
            if self._cerrado:
                return False
            if self.sin_driver:
                # Ya se vio que falta el driver: volver a mandar 0x52 solo re-conecta el USB en bucle
                self.fallar("IOS-VIDEO-DRIVER", "Falta preparar esta PC para el video Legacy")
                return False
            self.codigo = ""
            self.aviso = ""
            if self.activo and udid == self.udid and not self.callado():
                return False
            if self.sesion is not None or self.interfaz is not None or self._usado:
                self._soltar(rapido=True, espera=ESPERA_DESACTIVAR)
            self.udid = udid
            self.primero.clear()
            self.cuadros = self.audios = self.atrasados = 0
            with self._cuenta:
                self._inicio_video.clear()
                self._bytes_inicio = 0
            desde = time.monotonic()
            limite = desde + winusb_qt.ESPERA_REGRESO
            intentado = pedido = False
            while True:
                estado = winusb_qt.estado_fotos(udid)
                if estado == "listo":
                    break
                if self._cerrado:
                    return False
                if estado == "sin_driver" and not intentado:
                    # La interfaz de fotos no tiene WinUSB: se le pide a Windows (tarea autorizada una vez)
                    intentado = True
                    pedido = winusb_qt.pedir_preparacion()
                    if pedido:
                        limite = max(limite, time.monotonic() + winusb_qt.ESPERA_PREPARAR)
                        time.sleep(0.25)
                        continue
                if (estado == "sin_driver" and not pedido) or time.monotonic() >= limite:
                    log.info("interfaz de fotos: %s tras %.1f s", estado, time.monotonic() - desde)
                    self.fallar("IOS-VIDEO-DRIVER", "Falta preparar esta PC para el video Legacy")
                    return False
                time.sleep(0.25)
            if time.monotonic() - desde > 1.0:
                log.info("la interfaz de fotos tardo %.1f s en regresar", time.monotonic() - desde)
            inicio = time.perf_counter()
            self._usado = True
            interfaz = None
            try:
                interfaz, reenumerado = winusb_qt.activar(udid)
                if self._cerrado:
                    raise video_qt.ErrorQT("Ryses se cerró mientras se activaba el video", "qt_cerrado")
                sesion = winusb_qt.SesionWinUSB(interfaz, self._al_cuadro, self._al_audio)
                sesion.abrir()
            except BaseException as exc:
                if interfaz is not None:
                    interfaz.cerrar()
                self._desactivar(0.0)
                if getattr(exc, "codigo", "") == "qt_sin_driver":
                    self.fallar("IOS-VIDEO-DRIVER", "Falta preparar esta PC para el video Legacy", exc)
                    return False
                raise
            self.interfaz = interfaz
            self.sesion = sesion
            self.ultimo = time.monotonic()
            log.info("Interfaz QuickTime abierta en %.2f s%s", time.perf_counter() - inicio, "" if reenumerado else " (ya estaba encendido)")
            return reenumerado

    def fallar(self, codigo: str, aviso: str, exc: Optional[BaseException] = None) -> None:
        if codigo == "IOS-VIDEO-DRIVER":
            self.sin_driver = True
        self.codigo = codigo
        self.aviso = aviso
        log.warning("video legacy: %s (%s)%s", aviso, codigo, f": {exc}" if exc else "")

    def diagnostico(self) -> str:
        s = self.sesion
        if not s:
            return self.aviso or "No se abrió QuickTime"
        if not self.activo:
            return self.motivo() or "El lector USB se cerró"
        if not s.bytes_usb:
            return "WinUSB abierto sin datos de QuickTime"
        if not s.ping:
            return "Llegan bytes USB sin el PING de QuickTime"
        if not self.cuadros:
            return "QuickTime respondió pero no entregó vídeo H.264"
        return "Falta una imagen clave H.264 con dimensiones válidas"

    def _al_cuadro(self, cuadro: video_qt.Cuadro) -> None:
        self.cuadros += 1
        self.ultimo = time.monotonic()
        clave = cuadro.clave and cuadro.ancho > 0 and cuadro.alto > 0 and bool(cuadro.datos)
        if clave and not self.primero.is_set():
            self.primero.set()
            log.info("Legacy: primera imagen clave H.264 %dx%d", cuadro.ancho, cuadro.alto)
        with self._cuenta:
            loop = self.loop
            destino = self.emisor
            if loop is None or destino is None:
                # Conservar una secuencia decodificable y acotada mientras abre
                # scrcpy. Guardar solo la clave rompería las referencias siguientes.
                if clave:
                    self._inicio_video.clear()
                    self._bytes_inicio = 0
                if clave or self._inicio_video:
                    self._bytes_inicio += len(cuadro.datos)
                    if len(self._inicio_video) >= 90 or self._bytes_inicio > 4 * 1024 * 1024:
                        self._inicio_video.clear()
                        self._bytes_inicio = 0
                    else:
                        self._inicio_video.append(cuadro)
                return
            if self._pendientes >= TOPE_COLA or (self._saltar and not cuadro.clave):
                self._saltar = True
                self.atrasados += 1
                return
            self._saltar = False
            self._pendientes += 1
        try:
            loop.call_soon_threadsafe(self._entregar, cuadro, destino)
        except RuntimeError:
            with self._cuenta:
                self._pendientes -= 1

    def _entregar(self, cuadro: video_qt.Cuadro, destino: EmisorH264) -> None:
        with self._cuenta:
            self._pendientes -= 1
        emisor = self.emisor
        if emisor is not destino:
            return
        try:
            emisor.enviar(cuadro)
        except Exception:
            log.warning("no se pudo mandar el cuadro al motor", exc_info=True)

    def _al_audio(self, muestra: video_qt.Muestra) -> None:
        self.audios += 1
        formato = muestra.formato.audio if muestra.formato is not None else None
        if formato and formato != self.formato_audio:
            self.formato_audio = formato
            log.info("audio legacy: %.0f Hz, %d canales, %d bits, banderas %#x", formato[0], formato[6], formato[7], formato[2])
        if not audio_compatible(self.formato_audio):
            if not self._audio_rechazado:
                self._audio_rechazado = True
                log.warning("el audio del iPhone llega en un formato que el motor no reproduce: %s", self.formato_audio)
            return
        loop = self.loop
        datos = muestra.datos
        if loop is None or self.emisor_audio is None or not datos or len(datos) % BYTES_POR_MUESTRA:
            return
        try:
            loop.call_soon_threadsafe(self._entregar_audio, datos)
        except RuntimeError:
            pass

    def _entregar_audio(self, datos: bytes) -> None:
        emisor = self.emisor_audio
        if emisor is None:
            return
        try:
            emisor.enviar(datos)
        except Exception:
            log.warning("no se pudo mandar el audio al motor", exc_info=True)

    def conectar(self, emisor: Optional[EmisorH264]) -> None:
        if emisor is not None:
            self.loop = asyncio.get_running_loop()
        with self._cuenta:
            self.emisor = emisor
            inicio, self._inicio_video = self._inicio_video, []
            self._bytes_inicio = 0
        if emisor is not None:
            for cuadro in inicio:
                emisor.enviar(cuadro)

    def conectar_audio(self, emisor: Optional[EmisorPCM]) -> None:
        if emisor is not None:
            self.loop = asyncio.get_running_loop()
        self.emisor_audio = emisor

    def resumen(self) -> str:
        e = self.emisor
        a = self.emisor_audio
        sesion = self.sesion
        errores = sesion.procesador.errores if sesion else 0
        return (
            f"legacy={'si' if self.activo else 'no'} recibidos={self.cuadros} errores={errores} "
            f"enviados={e.cuadros if e else 0} kb={(e.bytes // 1024) if e else 0} descartados={e.descartados if e else 0} "
            f"atrasados={self.atrasados} audio={self.audios}/{a.paquetes if a else 0}"
        )

    def _desactivar(self, espera: float) -> None:
        if not self._usado:
            return
        try:
            if not winusb_qt.desactivar(self.udid, espera) and espera:
                log.warning("Windows aún muestra la interfaz QuickTime tras %.1f s", espera)
        except Exception:
            log.warning("desactivar QuickTime", exc_info=True)
        self._usado = False

    def _soltar(self, rapido: bool, espera: Optional[float] = None) -> None:
        sesion, interfaz = self.sesion, self.interfaz
        self.emisor = None
        self.emisor_audio = None
        if sesion is not None:
            try:
                sesion.detener(0.3 if rapido else 2.0)
            except Exception:
                log.warning("cierre de QuickTime", exc_info=True)
        elif interfaz is not None:
            interfaz.cerrar()
        self._desactivar((0.0 if rapido else 3.0) if espera is None else espera)
        self.sesion = None
        self.interfaz = None

    def liberar_para_reintento(self) -> None:
        with self._candado:
            if not self._cerrado:
                self._soltar(rapido=True, espera=ESPERA_DESACTIVAR)

    def cerrar(self, rapido: bool = False) -> None:
        self._cerrado = True
        if self._candado.acquire(timeout=0.5 if rapido else 15.0):
            try:
                if not self._terminado.is_set():
                    self._soltar(rapido)
            finally:
                self._terminado.set()
                self._candado.release()
            return
        if self._terminado.wait(1.5 if rapido else 5.0):
            return
        log.warning("cierre de emergencia de QuickTime")
        try:
            winusb_qt.desactivar(self.udid, 0.0)
        except Exception:
            pass
