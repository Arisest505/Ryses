import asyncio
import io
import json
import logging
import os
import sys
import threading
import time
import types
from datetime import datetime
from pathlib import Path
from typing import Optional
from urllib.parse import urlsplit

import requests
from developer_disk_image import repo as repo_ddi
from developer_disk_image.exceptions import DeveloperDiskImageException
from packaging.version import Version

from pymobiledevice3 import usbmux
from pymobiledevice3.exceptions import (
    AlreadyMountedError,
    ConnectionFailedError,
    ConnectionFailedToUsbmuxdError,
    ConnectionTerminatedError,
    DeveloperDiskImageServiceError,
    PairingDialogResponsePendingError,
    PasswordRequiredError,
    UserDeniedPairingError,
)
from pymobiledevice3.lockdown import create_using_usbmux
from pymobiledevice3.remote.core_device import display_service
from pymobiledevice3.remote.core_device.device_info import DeviceInfoService, display_rotation, select_display
from pymobiledevice3.remote.core_device.hid_service import (
    HID_BUTTON_STATE_DOWN,
    HID_BUTTON_STATE_UP,
    IndigoHIDService,
    TouchscreenContact,
)
from pymobiledevice3.remote.userspace_tunnel import UserspaceRsdTunnel
from pymobiledevice3.restore import tss as tss_apple
from pymobiledevice3.services.amfi import AmfiService
from pymobiledevice3.services.dvt.instruments.dvt_provider import DvtProvider
from pymobiledevice3.services.dvt.instruments.screenshot import Screenshot
from pymobiledevice3.services.cryptexd import fetch_cryptex_ddi
from pymobiledevice3.services.mobile_image_mounter import (
    CRYPTEX_IMAGE_MIN_VERSION,
    PersonalizedImageMounter,
    auto_mount,
    fetch_personalized_ddi,
)

sys.path.insert(0, str(Path(__file__).resolve().parent))
from video_iphone import Video, leer_mensajes
from video_legado import ESPERA_REENUMERAR, Legado, modo_pedido

VERSION = "0.9.8"
IOS_MINIMO = Version("17.4")
ESPERA_PASOS = 1.5
ESPERA_ERROR = 3.0
ESPERA_TUNEL = 10.0
ESPERA_IOS_NUEVO = 30.0
CADA_ORIENTACION = 1.0
CADA_RESUMEN = 10.0
MAX_DEDOS = 5
def demora(nombre: str, defecto: int) -> float:
    try:
        valor = int(os.getenv(nombre, str(defecto)))
    except ValueError:
        valor = defecto
    return (valor if 0 <= valor <= 200 else defecto) / 1000


REUSO_DEDO = demora("RYSES_REUSO_MS", 50)
TOQUE_CORTO = demora("RYSES_TOQUE_MS", 30)
AVISO_DEDOS_CADA = 10.0
BOTONES = {"inicio": (0x0C, 0x40), "vol_mas": (0x0C, 0xE9), "vol_menos": (0x0C, 0xEA)}
DURACION_BOTON = 0.06
PLAZO_BOTON = 5.0
MAX_BOTONES = 12
ORIGEN_MOTOR = "motor"
ORIGEN_MAPEADOR = "mapeador"
REINTENTOS_CONTROL = 5
REINTENTOS_DDI = 3
LIMITE_HTTP = (15, 60)
TIEMPO_MONTAJE_DDI = 180.0
AVISO_DESCARGA = 1.0
TEXTO_SIN_INTERNET = "La PC necesita internet para preparar el control del iPhone; revisa la conexión y vuelve a intentar"
ERRORES_RED = (requests.RequestException, DeveloperDiskImageException)
ERRORES_CONEXION = (
    ConnectionTerminatedError,
    ConnectionResetError,
    ConnectionAbortedError,
    BrokenPipeError,
    asyncio.IncompleteReadError,
    TimeoutError,
)

from importlib.metadata import version as version_paquete
if version_paquete("pymobiledevice3") == "11.72.0" and callable(getattr(display_service, "require_video_stream_support", None)):
    display_service.require_video_stream_support = lambda rsd: None
else:
    logging.getLogger("puente").warning("DisplayService sin adaptación para esta versión")

log = logging.getLogger("puente")
_udids: set[str] = set()


def con_limite(metodo):
    def llamar(url, *args, **kwargs):
        kwargs.setdefault("timeout", LIMITE_HTTP)
        nombre = f"{urlsplit(url).hostname}/{url.rsplit('/', 1)[-1]}"
        inicio = time.monotonic()
        try:
            respuesta = metodo(url, *args, **kwargs)
        except requests.RequestException as exc:
            log.warning("%s: %s tras %.1f s", nombre, type(exc).__name__, time.monotonic() - inicio)
            raise
        log.info("%s: %d, %d bytes en %.1f s", nombre, respuesta.status_code, len(respuesta.content), time.monotonic() - inicio)
        return respuesta

    return llamar


repo_ddi.requests = types.SimpleNamespace(get=con_limite(requests.get))
tss_apple.requests = types.SimpleNamespace(post=con_limite(requests.post))


class SinSerial(logging.Filter):
    def filter(self, record: logging.LogRecord) -> bool:
        if _udids:
            texto = record.getMessage()
            for udid in _udids:
                texto = texto.replace(udid, oculto(udid))
            record.msg = texto
            record.args = ()
        return True


def oculto(udid: str) -> str:
    return f"...{udid[-4:]}" if udid else "?"


# Los registros del puente viven junto al proyecto: C:\Users\logan\Documents\Ryses\registros\iphone
# RYSES_DATOS permite cambiar la carpeta sin editar el código.
CARPETA_REGISTROS = Path(os.environ.get(
    "RYSES_DATOS", str(Path.home() / "Documents" / "Ryses")
)) / "registros" / "iphone"


_archivo_registro: Optional[logging.Handler] = None


def preparar_registro() -> None:
    errores = logging.StreamHandler(sys.stderr)
    errores.setLevel(logging.WARNING)
    errores.setFormatter(logging.Formatter("%(levelname)s %(name)s: %(message)s"))
    errores.addFilter(SinSerial())
    raiz = logging.getLogger()
    raiz.addHandler(errores)
    raiz.setLevel(logging.WARNING)
    poner_registro(os.environ.get("RYSES_REGISTROS", "0") == "1")


def poner_registro(activo: bool) -> None:
    global _archivo_registro
    raiz = logging.getLogger()
    if not activo:
        if _archivo_registro is not None:
            raiz.removeHandler(_archivo_registro)
            _archivo_registro.close()
            _archivo_registro = None
        log.setLevel(logging.WARNING)
        return
    if _archivo_registro is not None:
        return
    base = CARPETA_REGISTROS
    base.mkdir(parents=True, exist_ok=True)
    viejos = sorted(base.glob("puente_*.log"))
    for viejo in viejos[:-9]:
        try:
            viejo.unlink()
        except OSError:
            pass
    archivo = base / f"puente_{datetime.now():%Y%m%d_%H%M%S}.log"
    manejador = logging.FileHandler(archivo, encoding="utf-8")
    manejador.setFormatter(logging.Formatter("%(asctime)s %(levelname)s %(name)s: %(message)s"))
    manejador.addFilter(SinSerial())
    raiz.addHandler(manejador)
    _archivo_registro = manejador
    log.setLevel(logging.INFO)
    log.info("puente %s, python %s, registro %s", VERSION, sys.version.split()[0], archivo.name)


def emitir_callado(evento: str, **datos) -> None:
    """Como emitir, pero sin pasar por el registro (para medidas de cada segundo)."""
    sys.stdout.write(json.dumps({"e": evento, **datos}, ensure_ascii=False) + "\n")
    sys.stdout.flush()


class MedidorFps:
    """Cuenta los cuadros y los bytes que el iPhone manda de verdad (antes de decodificar) y los avisa cada segundo.

    Además deja en el registro, cada 10 s, la calidad real recibida (Mbps, FPS y paquetes perdidos)."""

    CADA_REGISTRO = 10.0

    def __init__(self, video) -> None:
        self.video = video
        self.t = time.monotonic()
        self.cuadros, self.perdidas, self.bytes = self._leer()
        self.t_registro = self.t
        self.base_registro = (self.cuadros, self.perdidas, self.bytes)

    def _leer(self) -> tuple:
        legado = self.video.legado
        if legado is not None and self.video.legado_fijo:
            emisor = legado.emisor
            return legado.cuadros, legado.atrasados, emisor.bytes if emisor is not None else 0
        r = self.video.receptor
        return r.cuadros, r.perdidas, r.bytes

    def tal_vez_emitir(self) -> None:
        ahora = time.monotonic()
        dt = ahora - self.t
        if dt < 1.0:
            return
        cuadros, perdidas, bytes_ = self._leer()
        fps = round((cuadros - self.cuadros) / dt)
        perdidos = perdidas - self.perdidas
        mbps = round((bytes_ - self.bytes) * 8 / dt / 1e6, 1)
        self.t, self.cuadros, self.perdidas, self.bytes = ahora, cuadros, perdidas, bytes_
        if cuadros:
            emitir_callado("fps_iphone", fps=fps, perdidos=perdidos, mbps=mbps)
        if ahora - self.t_registro >= self.CADA_REGISTRO:
            c0, p0, b0 = self.base_registro
            dt = ahora - self.t_registro
            log.info(
                "calidad recibida: %.1f Mbps, %.0f fps, %d perdidos en %.0f s",
                (bytes_ - b0) * 8 / dt / 1e6, (cuadros - c0) / dt, perdidas - p0, dt,
            )
            self.t_registro, self.base_registro = ahora, (cuadros, perdidas, bytes_)


def emitir(evento: str, **datos) -> None:
    datos = {"e": evento, **datos}
    sys.stdout.write(json.dumps(datos, ensure_ascii=False) + "\n")
    sys.stdout.flush()
    log.info("-> %s", datos)


class Paso(Exception):
    def __init__(self, codigo: str, estado: str, detalle: str = "", espera: float = ESPERA_PASOS) -> None:
        super().__init__(f"{codigo} {estado} {detalle}")
        self.codigo = codigo
        self.estado = estado
        self.detalle = detalle
        self.espera = espera


def requiere_ios_nuevo(exc: BaseException) -> bool:
    return getattr(exc, "code", None) == 9021 or "requires iOS 27" in str(exc)


class Pasos:
    def __init__(self) -> None:
        self.ultimo: dict[str, tuple[str, str]] = {}
        self.reintentos_control = 0
        self.reintentos_ddi = 0

    def marcar(self, codigo: str, estado: str, detalle: str = "") -> None:
        if self.ultimo.get(codigo) == (estado, detalle):
            return
        self.ultimo[codigo] = (estado, detalle)
        emitir("paso", codigo=codigo, estado=estado, detalle=detalle)

    def resolver(self, *codigos: str) -> None:
        for codigo in codigos:
            if codigo in self.ultimo and self.ultimo[codigo][0] != "ok":
                self.marcar(codigo, "ok")

    def olvidar(self) -> None:
        self.ultimo.clear()
        self.reintentos_control = 0


class Entrada:
    def __init__(self, loop: asyncio.AbstractEventLoop) -> None:
        self.cola: asyncio.Queue[str] = asyncio.Queue()
        self.loop = loop
        self.salir = False
        self._tarea = asyncio.current_task()
        threading.Thread(target=self._leer, daemon=True).start()

    def _leer(self) -> None:
        while True:
            linea = sys.stdin.readline()
            if not linea:
                break
            linea = linea.strip()
            if linea == "q":
                break
            if linea.startswith("registros "):
                poner_registro(linea[10:].strip() == "1")
                continue
            self.loop.call_soon_threadsafe(self.cola.put_nowait, linea)
        self.loop.call_soon_threadsafe(self._fin)

    def _fin(self) -> None:
        self.salir = True
        self.cola.put_nowait("q")
        self._tarea.cancel()

    async def esperar(self, segundos: float) -> str:
        limite = time.monotonic() + segundos
        while not self.salir:
            falta = limite - time.monotonic()
            if falta <= 0:
                return ""
            try:
                linea = await asyncio.wait_for(self.cola.get(), falta)
            except asyncio.TimeoutError:
                return ""
            if linea == "q":
                self.salir = True
                return "q"
            if linea == "r":
                return "r"
        return "q"


def a_panel(x: float, y: float, grados: int) -> tuple[float, float]:
    if grados == 90:
        return y, 1.0 - x
    if grados == -90:
        return 1.0 - y, x
    if grados == 180:
        return 1.0 - x, 1.0 - y
    return x, y


def a_hid(v: float) -> int:
    return max(0, min(65535, round(v * 65535)))


async def revisar_iphone_perdido() -> bool:
    import winusb_qt
    return await asyncio.to_thread(winusb_qt.iphone_en_windows)


async def buscar_iphone(pasos: Pasos, preferido: str = "") -> str:
    try:
        equipos = await usbmux.list_devices()
    except (ConnectionFailedToUsbmuxdError, ConnectionRefusedError, OSError) as exc:
        raise Paso("IOS-AMDS", "falta", "Instala Dispositivos Apple desde la Microsoft Store") from exc
    pasos.marcar("IOS-AMDS", "ok")
    usb = [d for d in equipos if d.connection_type == "USB"]
    if not usb:
        pasos.reintentos_control = 0
        if await revisar_iphone_perdido():
            raise Paso("IOS-USB", "esperando", "Windows ve el USB, pero Apple no detecta el iPhone. Desbloquéalo y vuelve a conectar el cable.")
        raise Paso("IOS-USB", "esperando", "Conecta el iPhone con un cable de datos")
    if len(usb) > 1 and modo_pedido() == "legacy":
        raise Paso("IOS-USB", "falta", "Conecta solo un iPhone para usar Legacy")
    udid = preferido if any(d.serial == preferido for d in usb) else usb[0].serial
    _udids.add(udid)
    pasos.marcar("IOS-USB", "ok")
    return udid


async def confiar(udid: str, pasos: Pasos):
    try:
        lockdown = await create_using_usbmux(serial=udid, autopair=False, connection_type="USB")
    except PasswordRequiredError as exc:
        raise Paso("IOS-LOCK", "esperando", "Desbloquea el iPhone") from exc
    except ConnectionFailedError as exc:
        raise Paso("IOS-LOCK", "esperando", "Espera a que el iPhone encienda y desbloquéalo") from exc
    if not lockdown.paired:
        pasos.marcar("IOS-TRUST", "esperando", "Desbloquea el iPhone y toca Confiar")
        try:
            await lockdown.pair(timeout=60)
        except PasswordRequiredError as exc:
            await lockdown.close()
            raise Paso("IOS-LOCK", "esperando", "Desbloquea el iPhone") from exc
        except UserDeniedPairingError as exc:
            await lockdown.close()
            raise Paso("IOS-TRUST", "falta", "Tocaste No confiar: desconecta el cable y vuelve a conectarlo") from exc
        except PairingDialogResponsePendingError as exc:
            await lockdown.close()
            raise Paso("IOS-TRUST", "esperando", "Desbloquea el iPhone y toca Confiar") from exc
        if not await lockdown.validate_pairing():
            await lockdown.close()
            raise Paso("IOS-TRUST", "esperando", "Desbloquea el iPhone y toca Confiar")
    pasos.marcar("IOS-LOCK", "ok")
    pasos.marcar("IOS-TRUST", "ok")
    return lockdown


async def revisar_telefono(lockdown, pasos: Pasos) -> dict:
    version = lockdown.product_version
    datos = {"modelo": lockdown.product_type, "ios": version}
    if Version(version) < IOS_MINIMO:
        raise Paso("IOS-VERSION", "falta", f"Tu iPhone tiene iOS {version}; se necesita 17.4 o más nuevo")
    pasos.marcar("IOS-VERSION", "ok", version)
    if not await lockdown.get_developer_mode_status():
        try:
            await AmfiService(lockdown).reveal_developer_mode_option_in_ui()
        except Exception as exc:
            if bloqueado(exc):
                log.info("opcion del Modo desarrollador: iPhone bloqueado")
            else:
                log.warning("no se pudo mostrar la opcion del Modo desarrollador", exc_info=True)
        raise Paso(
            "IOS-DEVMODE",
            "esperando",
            "Ajustes > Privacidad y seguridad > Modo desarrollador: actívalo y reinicia el iPhone",
        )
    pasos.marcar("IOS-DEVMODE", "ok")
    return datos


async def imagen_montada(lockdown) -> bool:
    try:
        async with PersonalizedImageMounter(lockdown=lockdown) as mounter:
            return await mounter.is_image_mounted(PersonalizedImageMounter.IMAGE_TYPE)
    except Exception:
        log.info("no se pudo revisar la imagen de desarrollador", exc_info=True)
        return False


async def descargar_ddi(version: Version, pasos: Pasos) -> None:
    traer = fetch_cryptex_ddi if version >= CRYPTEX_IMAGE_MIN_VERSION else fetch_personalized_ddi
    inicio = time.monotonic()
    tarea = asyncio.ensure_future(asyncio.to_thread(traer))
    try:
        listas, _ = await asyncio.wait({tarea}, timeout=AVISO_DESCARGA)
        if not listas:
            pasos.marcar("IOS-DDI", "esperando", "Descargando lo necesario para el control del iPhone")
        await tarea
    except Exception as exc:
        log.warning("descarga de la imagen de desarrollador", exc_info=True)
        if en_cadena(exc, ERRORES_RED):
            raise Paso("IOS-DDI-NET", "falta", TEXTO_SIN_INTERNET) from exc
        raise
    log.info("imagen de desarrollador en la PC en %.1f s", time.monotonic() - inicio)


def ddi_listo(pasos: Pasos) -> None:
    pasos.reintentos_ddi = 0
    pasos.marcar("IOS-DDI", "ok")
    pasos.resolver("IOS-DDI-LOCK", "IOS-DDI-NET")


async def montar_ddi(proveedor, pasos: Pasos) -> None:
    pasos.marcar("IOS-DDI", "esperando", "Preparando el control del iPhone")
    inicio = time.monotonic()
    try:
        await asyncio.wait_for(auto_mount(proveedor), TIEMPO_MONTAJE_DDI)
    except AlreadyMountedError:
        pass
    except Exception as exc:
        texto = f"{type(exc).__name__}: {exc}".lower()
        if bloqueado(exc) or "lock" in texto or "passcode" in texto:
            raise Paso("IOS-DDI-LOCK", "esperando", "Desbloquea el iPhone para preparar el control") from exc
        log.warning("montaje de la imagen de desarrollador", exc_info=True)
        if en_cadena(exc, ERRORES_RED):
            raise Paso("IOS-DDI-NET", "falta", TEXTO_SIN_INTERNET) from exc
        if en_cadena(exc, ERRORES_CONEXION):
            pasos.reintentos_ddi += 1
            if pasos.reintentos_ddi < REINTENTOS_DDI:
                raise Paso("IOS-DDI", "esperando", "Se cortó la conexión con el iPhone; volviendo a intentar") from exc
            raise Paso("IOS-DDI", "falta", "Se corta la conexión con el iPhone: prueba otro cable o puerto USB") from exc
        raise
    log.info("imagen de desarrollador lista en %.1f s", time.monotonic() - inicio)
    ddi_listo(pasos)


class ToqueEnEspera:
    def __init__(self, x: float, y: float) -> None:
        self.pos = (x, y)
        self.arriba = False


class Toques:
    def __init__(self, hid, sid: int, grados: int) -> None:
        self.hid = hid
        self.sid = sid
        self.grados = grados
        self.motor_como_se_ve = False
        self.dedos: dict[int, tuple[float, float]] = {}
        self.soltando: dict[int, tuple[float, float]] = {}
        self.punteros: dict[tuple[str, int], int] = {}
        self.liberado: dict[int, float] = {}
        self.esperando: dict[tuple[str, int], ToqueEnEspera] = {}
        self.tareas: set[asyncio.Task] = set()
        self.candado = asyncio.Lock()
        self.sucio = False
        self.rechazados = 0
        self.aviso_lleno = -AVISO_DEDOS_CADA
        self.comandos = 0
        self.reportes = 0
        self.tiempo_envio = 0.0
        self.peor_envio = 0.0

    def _contactos(self) -> list[TouchscreenContact]:
        contactos = [TouchscreenContact(i, a_hid(x), a_hid(y), True) for i, (x, y) in self.dedos.items()]
        contactos += [TouchscreenContact(i, a_hid(x), a_hid(y), False) for i, (x, y) in self.soltando.items()]
        return contactos

    async def enviar(self) -> None:
        async with self.candado:
            if not self.sucio:
                return
            contactos = self._contactos()
            self.soltando.clear()
            self.sucio = False
            if not contactos:
                return
            inicio = time.perf_counter()
            await self.hid.send_multitouch(contactos, self.sid)
            duracion = time.perf_counter() - inicio
            self.reportes += 1
            self.tiempo_envio += duracion
            self.peor_envio = max(self.peor_envio, duracion)

    async def poner(self, i: int, abajo: bool, x: float, y: float) -> bool:
        if abajo:
            if i in self.soltando:
                await self.enviar()
            nuevo = i not in self.dedos
            self.dedos[i] = (x, y)
            self.sucio = True
            return nuevo
        if i in self.dedos:
            del self.dedos[i]
            self.soltando[i] = (x, y)
            self.liberado[i] = time.monotonic()
            self.sucio = True
            return True
        return False

    async def motor(self, puntero: int, accion: int, x: int, y: int, ancho: int, alto: int) -> None:
        await self.recibir(ORIGEN_MOTOR, puntero, accion, x, y, ancho, alto)

    async def mapeador(self, puntero: int, accion: int, x: int, y: int, ancho: int, alto: int) -> None:
        await self.recibir(ORIGEN_MAPEADOR, puntero, accion, x, y, ancho, alto)

    async def recibir(self, origen: str, puntero: int, accion: int, x: int, y: int, ancho: int, alto: int) -> None:
        if ancho <= 0 or alto <= 0:
            return
        accion &= 0xFF
        px, py = min(max(x / ancho, 0.0), 1.0), min(max(y / alto, 0.0), 1.0)
        if origen == ORIGEN_MAPEADOR or self.motor_como_se_ve:
            px, py = a_panel(px, py, self.grados)
        clave = (origen, puntero)
        espera = self.esperando.get(clave)
        if espera is not None:
            self.comandos += 1
            espera.pos = (px, py)
            espera.arriba = accion in (1, 3, 6)
            return
        i = self.punteros.get(clave)
        if accion in (0, 5):
            if i is None:
                ocupados = set(self.dedos) | set(self.punteros.values())
                libres = [n for n in range(MAX_DEDOS) if n not in ocupados]
                if not libres:
                    self.sin_lugar()
                    return
                i = self.punteros[clave] = min(libres, key=lambda n: self.liberado.get(n, float("-inf")))
                falta = REUSO_DEDO - (time.monotonic() - self.liberado.get(i, float("-inf")))
                if falta > 0:
                    self.comandos += 1
                    toque = self.esperando[clave] = ToqueEnEspera(px, py)
                    tarea = asyncio.create_task(self.bajar_luego(clave, i, toque, falta))
                    self.tareas.add(tarea)
                    tarea.add_done_callback(self.tareas.discard)
                    return
            abajo = True
        elif accion == 2 and i is not None:
            abajo = True
        elif accion in (1, 3, 6) and i is not None:
            del self.punteros[clave]
            abajo = False
        else:
            return
        self.comandos += 1
        await self.poner(i, abajo, px, py)
        await self.enviar()

    async def bajar_luego(self, clave: tuple[str, int], i: int, toque: ToqueEnEspera, falta: float) -> None:
        await asyncio.sleep(falta)
        if self.esperando.get(clave) is not toque:
            return
        puesta, corto = toque.pos, toque.arriba
        await self.poner(i, True, *puesta)
        await self.enviar()
        if corto:
            await asyncio.sleep(TOQUE_CORTO)
        if self.esperando.get(clave) is not toque:
            return
        del self.esperando[clave]
        if toque.arriba:
            self.punteros.pop(clave, None)
            await self.poner(i, False, *toque.pos)
        elif toque.pos != puesta:
            await self.poner(i, True, *toque.pos)
        await self.enviar()

    def sin_lugar(self) -> None:
        self.rechazados += 1
        ahora = time.monotonic()
        if ahora - self.aviso_lleno >= AVISO_DEDOS_CADA:
            self.aviso_lleno = ahora
            emitir("dedos_llenos", maximo=MAX_DEDOS)

    async def soltar_origen(self, origen: str) -> None:
        for clave in [c for c in self.punteros if c[0] == origen]:
            i = self.punteros.pop(clave)
            self.esperando.pop(clave, None)
            if i in self.dedos:
                self.soltando[i] = self.dedos.pop(i)
                self.liberado[i] = time.monotonic()
                self.sucio = True
        await self.enviar()

    async def aplicar(self, linea: str) -> bool:
        partes = linea.split()
        if not partes:
            return False
        if partes[0] == "t" and len(partes) == 5:
            self.comandos += 1
            try:
                i, abajo, x, y = int(partes[1]), partes[2] == "1", float(partes[3]), float(partes[4])
            except ValueError:
                return False
            if not 0 <= i < MAX_DEDOS:
                return False
            x, y = a_panel(min(max(x, 0.0), 1.0), min(max(y, 0.0), 1.0), self.grados)
            return await self.poner(i, abajo, x, y)
        if partes[0] == "s":
            self.soltar_todo()
            return True
        if partes[0] == "p":
            emitir("pong", t=partes[1] if len(partes) > 1 else "")
        return False

    def soltar_todo(self) -> None:
        ahora = time.monotonic()
        for i, pos in self.dedos.items():
            self.soltando[i] = pos
            self.liberado[i] = ahora
        self.dedos.clear()
        self.punteros.clear()
        self.esperando.clear()
        self.sucio = bool(self.soltando)

    def resumen(self) -> str:
        promedio = (self.tiempo_envio / self.reportes * 1000) if self.reportes else 0.0
        texto = (
            f"comandos={self.comandos} reportes={self.reportes} "
            f"envio_prom={promedio:.2f}ms envio_peor={self.peor_envio * 1000:.2f}ms"
        )
        if self.rechazados:
            texto += f" sin_lugar={self.rechazados}"
        self.comandos = self.reportes = self.rechazados = 0
        self.tiempo_envio = self.peor_envio = 0.0
        return texto


def preparar_captura(datos: bytes, grados: int, destino: Path, completa: bool = False) -> tuple[int, int]:
    from PIL import Image

    imagen = Image.open(io.BytesIO(datos))
    imagen.load()
    if grados in (90, -90, 270) and imagen.width < imagen.height:
        imagen = imagen.transpose(Image.Transpose.ROTATE_270 if grados == 90 else Image.Transpose.ROTATE_90)
    elif grados == 180:
        imagen = imagen.transpose(Image.Transpose.ROTATE_180)
    temporal = destino.with_name(destino.name + ".tmp")
    if completa:
        imagen.convert("RGB").save(temporal, "PNG", compress_level=4)
    else:
        imagen.thumbnail((1600, 1600))
        imagen.convert("RGB").save(temporal, "JPEG", quality=82)
    os.replace(temporal, destino)
    return imagen.width, imagen.height


class Capturas:
    def __init__(self, rsd) -> None:
        self.rsd = rsd
        self.tareas: dict[str, asyncio.Task] = {}

    def pedir(self, ruta: str, grados: int) -> None:
        self._empezar("captura", ruta, grados)

    def guardar(self, ruta: str, grados: int) -> None:
        self._empezar("guardada", ruta, grados)

    def _empezar(self, evento: str, ruta: str, grados: int) -> None:
        tarea = self.tareas.get(evento)
        if tarea is None or tarea.done():
            self.tareas[evento] = asyncio.create_task(self._tomar(evento, Path(ruta), grados))

    async def _tomar(self, evento: str, destino: Path, grados: int) -> None:
        inicio = time.monotonic()
        try:
            destino.parent.mkdir(parents=True, exist_ok=True)
            async with DvtProvider(self.rsd) as dvt, Screenshot(dvt) as captura:
                datos = await asyncio.wait_for(captura.get_screenshot(), 15.0)
            ancho, alto = await asyncio.to_thread(preparar_captura, datos, grados, destino, evento == "guardada")
            log.info("%s %dx%d en %.2f s", evento, ancho, alto, time.monotonic() - inicio)
            emitir(evento, ruta=str(destino), ancho=ancho, alto=alto)
        except asyncio.CancelledError:
            raise
        except Exception as exc:
            log.warning("%s: %s", evento, exc, exc_info=True)
            emitir(evento, ruta="", ancho=0, alto=0)

    async def cerrar(self) -> None:
        for tarea in self.tareas.values():
            if not tarea.done():
                await cancelar(tarea)


class Botones:
    def __init__(self, rsd) -> None:
        self.rsd = rsd
        self.servicio: IndigoHIDService | None = None
        self.cola: asyncio.Queue[str] = asyncio.Queue(MAX_BOTONES)
        self.tarea: asyncio.Task | None = None

    def pulsar(self, nombre: str) -> None:
        if nombre not in BOTONES or self.cola.full():
            return
        self.cola.put_nowait(nombre)
        if self.tarea is None:
            self.tarea = asyncio.create_task(self._atender())

    async def _atender(self) -> None:
        while True:
            nombre = await self.cola.get()
            try:
                await asyncio.wait_for(self._mandar(*BOTONES[nombre]), PLAZO_BOTON)
                emitir("boton", nombre=nombre, bien=True)
            except Exception as exc:
                log.warning("boton %s: %s", nombre, exc, exc_info=True)
                emitir("boton", nombre=nombre, bien=False)
                await self._soltar()

    async def _mandar(self, pagina: int, codigo: int) -> None:
        if self.servicio is None:
            servicio = IndigoHIDService(self.rsd)
            await servicio.connect()
            self.servicio = servicio
        await self.servicio.send_button(pagina, codigo, HID_BUTTON_STATE_DOWN)
        await asyncio.sleep(DURACION_BOTON)
        await self.servicio.send_button(pagina, codigo, HID_BUTTON_STATE_UP)

    async def _soltar(self) -> None:
        servicio, self.servicio = self.servicio, None
        if servicio is not None:
            try:
                await servicio.close()
            except Exception:
                pass

    async def cerrar(self) -> None:
        if self.tarea is not None:
            await cancelar(self.tarea)
        await self._soltar()


async def cancelar(tarea: asyncio.Task) -> None:
    tarea.cancel()
    try:
        await tarea
    except BaseException:
        pass


async def vigilar_orientacion(info: DeviceInfoService, toques: Toques, video: Video) -> None:
    while True:
        await asyncio.sleep(CADA_ORIENTACION)
        pantalla = select_display(await info.get_display_info())
        grados = display_rotation(pantalla)
        if grados != toques.grados:
            toques.soltar_todo()
            await toques.enviar()
            toques.grados = grados
            video.girar(grados)
            emitir("orientacion", grados=grados)


async def jugar(rsd, entrada: Entrada, pasos: Pasos, datos: dict, legado: Optional[Legado] = None) -> Optional[Video]:
    async with DeviceInfoService(rsd) as info:
        pantalla = select_display(await info.get_display_info())
        tam = pantalla.get("currentMode", {}).get("size") or [0, 0]
        grados = display_rotation(pantalla)
        pasos.marcar("IOS-TOUCH", "esperando", "Conectando los toques")
        contenido = (round(tam[0]), round(tam[1])) if tam else (0, 0)
        video = Video(rsd, int(pantalla.get("displayId", 1)), contenido, grados, emitir, legado)
        try:
            sesion = video.sesion()
            hid = await sesion.__aenter__()
        except Exception as exc:
            if display_service.is_media_in_use_error(exc):
                raise Paso("IOS-MEDIA", "falta", "Cierra la app que usa la cámara o el micrófono del iPhone") from exc
            if requiere_ios_nuevo(exc):
                log.warning("el iPhone pide iOS 27 para el control: %s", exc)
                raise Paso(
                    "IOS-TOUCH", "falta", "Por ahora el control necesita iOS 27 o más nuevo", espera=ESPERA_IOS_NUEVO
                ) from exc
            raise
        try:
            sid = await hid.active_touchscreen_service_id()
            if legado is not None and (not legado.activo or legado.callado()):
                return
            pasos.marcar("IOS-TOUCH", "ok")
            pasos.resolver("IOS-MEDIA")
            pasos.reintentos_control = 0
            toques = Toques(hid, sid, grados)
            toques.motor_como_se_ve = video.legado_fijo

            async def control_motor(lector) -> None:
                try:
                    await leer_mensajes(lector, toques.motor)
                finally:
                    await toques.soltar_origen(ORIGEN_MOTOR)

            async def control_mapeador(lector) -> None:
                try:
                    await leer_mensajes(lector, toques.mapeador)
                finally:
                    await toques.soltar_origen(ORIGEN_MAPEADOR)

            video.control = control_motor
            video.mapeador = control_mapeador
            emitir(
                "listo",
                ancho=round(tam[0]) if tam else 0,
                alto=round(tam[1]) if tam else 0,
                grados=grados,
                **datos,
            )
            if video.puerto:
                emitir("video", puerto=video.puerto)
                if legado is not None and legado.codigo:
                    emitir(
                        "video_aviso",
                        codigo=legado.codigo,
                        detalle=legado.aviso or "No se pudo abrir el video Legacy",
                    )
            elif video.legado_fijo and video.puerto_mando:
                log.info("video legacy en 127.0.0.1:%d", video.puerto_mando)
                emitir("video", puerto=video.puerto_mando)
            elif legado is not None:
                emitir(
                    "video_estado",
                    estado="falta",
                    codigo=legado.codigo or "IOS-VIDEO-LEGACY",
                    detalle=legado.aviso or "No se pudo abrir el video Legacy",
                )
                if video.puerto_mando:
                    emitir("mando", puerto=video.puerto_mando)
            else:
                emitir(
                    "video_estado",
                    estado="falta",
                    codigo="IOS-VIDEO-VERSION",
                    detalle="Para ver la pantalla se necesita iOS 27 o más nuevo",
                )
                if video.puerto_mando:
                    emitir("mando", puerto=video.puerto_mando)
            vigia = asyncio.create_task(vigilar_orientacion(info, toques, video))
            capturas = Capturas(rsd)
            botones = Botones(rsd)
            proximo_resumen = time.monotonic() + CADA_RESUMEN
            medidor = MedidorFps(video)
            try:
                while True:
                    if vigia.done():
                        vigia.result()
                    try:
                        linea = await asyncio.wait_for(entrada.cola.get(), 0.5)
                    except asyncio.TimeoutError:
                        linea = None
                    lote = [] if linea is None else [linea]
                    while not entrada.cola.empty():
                        lote.append(entrada.cola.get_nowait())
                    for linea in lote:
                        if linea == "q":
                            entrada.salir = True
                            toques.soltar_todo()
                            await toques.enviar()
                            return
                        if linea == "r":
                            toques.soltar_todo()
                            await toques.enviar()
                            return
                        if linea.startswith("c "):
                            capturas.pedir(linea[2:].strip(), toques.grados)
                            continue
                        if linea.startswith("g "):
                            capturas.guardar(linea[2:].strip(), toques.grados)
                            continue
                        if linea.startswith("b "):
                            botones.pulsar(linea[2:].strip())
                            continue
                        if await toques.aplicar(linea):
                            await toques.enviar()
                    await toques.enviar()
                    if video.legado_fijo and legado.muerto():
                        log.warning("el video legacy se detuvo (%s); se requiere reconexión manual", legado.motivo() or "sin motivo")
                        toques.soltar_todo()
                        await toques.enviar()
                        return
                    medidor.tal_vez_emitir()
                    if time.monotonic() >= proximo_resumen:
                        log.info("toques: %s", toques.resumen())
                        log.info("video: %s", video.resumen())
                        aviso = video.vigilar()
                        if aviso:
                            log.warning(aviso)
                            # El modo elegido se respeta: se avisa y se sigue intentando, nunca se cambia a Main.
                            emitir("video_aviso", codigo="IOS-VIDEO-SIN-CUADROS", detalle=(
                                "Legacy sigue seleccionado pero el iPhone no envía imagen. "
                                "Desbloquéalo, comprueba el cable y pulsa Reintentar en la app."
                            ))
                        proximo_resumen = time.monotonic() + CADA_RESUMEN
            finally:
                vigia.cancel()
                try:
                    await vigia
                except BaseException:
                    pass
                await capturas.cerrar()
                await botones.cerrar()
        finally:
            try:
                await sesion.__aexit__(None, None, None)
            except Exception:
                log.warning("cierre de la sesion de toques", exc_info=True)


def en_cadena(exc: BaseException | None, tipos) -> bool:
    vistos = set()
    while exc is not None and id(exc) not in vistos:
        if isinstance(exc, tipos):
            return True
        vistos.add(id(exc))
        exc = exc.__cause__ or exc.__context__
    return False


def bloqueado(exc: BaseException | None) -> bool:
    return en_cadena(exc, PasswordRequiredError)


async def esperar_imagen(legado: Legado, segundos: float = 8.0) -> bool:
    limite = time.monotonic() + segundos
    while legado.activo and not legado.primero.is_set() and time.monotonic() < limite:
        await asyncio.sleep(0.05)
    return legado.activo and legado.primero.is_set() and not legado.callado()


async def iniciar_legacy(legado: Legado, udid: str, entrada: Entrada, pasos: Pasos) -> bool:
    if legado.intento_consumido and (not legado.activo or legado.callado()):
        await asyncio.to_thread(legado.liberar_para_reintento)
        return await esperar_reconexion(legado, entrada, "Se interrumpió la imagen de Legacy")
    legado.intento_consumido = True
    emitir("video_preparando", detalle="Esperando la primera imagen de Legacy…")
    try:
        cambio = await asyncio.to_thread(legado.preparar, udid)
        if cambio:
            await asyncio.sleep(ESPERA_REENUMERAR)
        if await esperar_imagen(legado):
            if cambio:
                await buscar_iphone(pasos, udid)
            return True
        motivo = legado.diagnostico()
    except Paso:
        raise
    except Exception as exc:
        log.warning("Error al iniciar Legacy (%s)", type(exc).__name__)
        if getattr(exc, "winerror", None) == 5:
            motivo = "Windows denegó el acceso USB. Cierra otras aplicaciones que usen el iPhone"
        else:
            motivo = "No se pudo iniciar QuickTime"
    # Cerrar antes de volver a buscar el teléfono. El cambio de configuración
    # USB puede invalidar la conexión anterior del servicio de Apple.
    log.warning("Inicio Legacy: %s", motivo)
    await asyncio.to_thread(legado.liberar_para_reintento)
    return await esperar_reconexion(legado, entrada, motivo)


async def esperar_reconexion(legado: Legado, entrada: Entrada, motivo: str) -> bool:
    detalle = ("En Conexión, pulsa Preparar esta PC." if legado.sin_driver else
               motivo + ". Desbloquea el iPhone, reconecta el cable y pulsa Reconectar.")
    emitir("video_estado", estado="falta", codigo=legado.codigo or "IOS-VIDEO-SIN-CUADROS", detalle=detalle)
    while not entrada.salir:
        if await entrada.esperar(60) == "r":
            legado.intento_consumido = False
            legado.sin_driver = False
            break
    return False


async def conectar(entrada: Entrada, pasos: Pasos, legado: Optional[Legado] = None) -> None:
    udid = await buscar_iphone(pasos, legado.udid if legado is not None else "")
    if legado is not None:
        if entrada.salir or not await iniciar_legacy(legado, udid, entrada, pasos):
            return
    lockdown = await confiar(udid, pasos)
    try:
        datos = await revisar_telefono(lockdown, pasos)
        # La app necesita la versión de iOS antes de elegir el modo de video (Legacy gratis en iOS 17-26)
        emitir("telefono", modelo=datos.get("modelo", ""), ios=datos.get("ios", ""))
        datos["serie"] = udid
        version = Version(lockdown.product_version)
        montada = await imagen_montada(lockdown)
        if not montada:
            pasos.marcar("IOS-DDI", "esperando", "Preparando el control del iPhone")
            await descargar_ddi(version, pasos)
            if version < CRYPTEX_IMAGE_MIN_VERSION:
                await montar_ddi(lockdown, pasos)
    finally:
        await lockdown.close()
    pasos.marcar("IOS-BRIDGE", "esperando", "Abriendo la conexión con el iPhone")
    try:
        tunel = UserspaceRsdTunnel(serial=udid)
        rsd = await asyncio.wait_for(tunel.aopen(), ESPERA_TUNEL)
    except asyncio.TimeoutError as exc:
        log.warning("tunel: el iPhone no respondio en %.0f s, se vuelve a intentar", ESPERA_TUNEL)
        raise Paso("IOS-BRIDGE", "esperando", "Abriendo la conexión con el iPhone") from exc
    except Exception as exc:
        if bloqueado(exc):
            log.info("tunel: iPhone bloqueado")
            raise Paso("IOS-DDI-LOCK", "esperando", "Desbloquea el iPhone") from exc
        log.warning("tunel", exc_info=True)
        raise Paso("IOS-BRIDGE", "falta", "No se pudo abrir la conexión: desconecta el cable y vuelve a conectarlo") from exc
    try:
        pasos.marcar("IOS-BRIDGE", "ok")
        if version >= CRYPTEX_IMAGE_MIN_VERSION:
            await montar_ddi(rsd, pasos)
        else:
            ddi_listo(pasos)
        try:
            await jugar(rsd, entrada, pasos, datos, legado)
        except DeveloperDiskImageServiceError as exc:
            pasos.reintentos_control += 1
            if pasos.reintentos_control < REINTENTOS_CONTROL:
                log.info("el control del iPhone todavia no arranca (%d)", pasos.reintentos_control)
                raise Paso("IOS-DDI", "esperando", "Preparando el control del iPhone") from exc
            log.warning("el control del iPhone no arranca", exc_info=True)
            raise Paso("IOS-DDI", "falta", "Reinicia el iPhone y vuelve a conectarlo") from exc
    finally:
        try:
            await tunel.aclose()
        except Exception:
            log.warning("cierre del tunel", exc_info=True)


async def principal() -> None:
    entrada = Entrada(asyncio.get_running_loop())
    pasos = Pasos()
    emitir("hola", version=VERSION)
    legado = Legado() if modo_pedido() == "legacy" else None
    if legado is not None:
        log.info("video pedido: legacy")
    try:
        while not entrada.salir:
            try:
                await conectar(entrada, pasos, legado)
                if not entrada.salir:
                    pasos.olvidar()
                    emitir("desconectado")
            except Paso as paso:
                pasos.marcar(paso.codigo, paso.estado, paso.detalle)
                if await entrada.esperar(paso.espera) == "r":
                    pasos.olvidar()
            except ConnectionTerminatedError:
                log.info("el iPhone se desconecto")
                pasos.olvidar()
                emitir("desconectado")
                await entrada.esperar(ESPERA_PASOS)
            except Exception as exc:
                log.exception("fallo")
                pasos.olvidar()
                emitir("error", codigo="IOS-REPLUG", detalle=f"{type(exc).__name__}: {exc}"[:300])
                await entrada.esperar(ESPERA_ERROR)
    except asyncio.CancelledError:
        if not entrada.salir:
            raise
    finally:
        if legado is not None:
            await asyncio.to_thread(legado.cerrar)
    emitir("fin")


def main() -> None:
    sys.stdout.reconfigure(encoding="utf-8", line_buffering=True)
    sys.stdin.reconfigure(encoding="utf-8")
    preparar_registro()
    try:
        asyncio.run(principal())
    except KeyboardInterrupt:
        pass
    finally:
        logging.shutdown()


if __name__ == "__main__":
    main()
