import os
import ctypes
import logging
import threading
import time
import uuid
from ctypes import wintypes as w
from typing import Callable, Iterator, Optional

import video_qt

log = logging.getLogger("puente.qt.winusb")

# Identificadores de interfaz que pone el ayudante de Ryses (RysesDriver.exe) y los que dejaban
# preparaciones anteriores de esta PC; se buscan todos.
GUID_FOTOS = "{52595345-2D46-4F54-8A0E-727973654650}"
GUID_QT = "{52595345-2D51-5454-8A0E-727973657351}"
GUID_FOTOS_ANTES = "{4C59584C-2D51-5454-8A0E-6C7978656C51}"
GUID_QT_ANTES = "{4C59584C-2D51-5454-8A0E-6C7978656C52}"
GUIDS_QT = (GUID_QT, GUID_QT_ANTES)
GUIDS_FOTOS = (GUID_FOTOS, GUID_FOTOS_ANTES)
GUIDS = GUIDS_QT + GUIDS_FOTOS
TAREA_PREPARAR = r"Ryses\PrepararLegacy"
TAREA_REINICIO = r"Ryses\ReiniciarIphone"
ESPERA_PREPARAR = 30.0

GENERIC_RW = 0xC0000000
COMPARTIR_RW = 3
ABRIR_EXISTENTE = 3
BANDERAS_ARCHIVO = 0x40000080
MANEJO_INVALIDO = w.HANDLE(-1).value

TIPO_BULK = 2
POLITICA_TIEMPO = 0x03
POLITICA_RAW = 0x07
POLITICA_AUTO_STALL = 0x02

ERROR_TIEMPO = 121
ERROR_ABORTADO = 995
PROPIEDAD_COMPATIBLES = 0x03
PROPIEDAD_SERVICIO = 0x05
ID_QT = "USB\\CLASS_FF&SUBCLASS_2A"
ID_FOTOS = "USB\\CLASS_06"
ESPERA_INTERFAZ = 6.0
ESPERA_REGRESO = 30.0
ESPERA_QT = 25.0


class Guid(ctypes.Structure):
    _fields_ = [("d1", w.DWORD), ("d2", w.WORD), ("d3", w.WORD), ("d4", ctypes.c_ubyte * 8)]

    @classmethod
    def de_texto(cls, texto: str) -> "Guid":
        return cls.from_buffer_copy(uuid.UUID(texto).bytes_le)


class Setup(ctypes.Structure):
    _pack_ = 1
    _fields_ = [
        ("tipo", ctypes.c_ubyte),
        ("pedido", ctypes.c_ubyte),
        ("valor", ctypes.c_ushort),
        ("indice", ctypes.c_ushort),
        ("largo", ctypes.c_ushort),
    ]


class DescriptorInterfaz(ctypes.Structure):
    _pack_ = 1
    _fields_ = [
        ("bLength", ctypes.c_ubyte),
        ("bDescriptorType", ctypes.c_ubyte),
        ("bInterfaceNumber", ctypes.c_ubyte),
        ("bAlternateSetting", ctypes.c_ubyte),
        ("bNumEndpoints", ctypes.c_ubyte),
        ("bInterfaceClass", ctypes.c_ubyte),
        ("bInterfaceSubClass", ctypes.c_ubyte),
        ("bInterfaceProtocol", ctypes.c_ubyte),
        ("iInterface", ctypes.c_ubyte),
    ]


class InfoTubo(ctypes.Structure):
    _fields_ = [
        ("tipo", ctypes.c_int),
        ("id", ctypes.c_ubyte),
        ("paquete", ctypes.c_ushort),
        ("intervalo", ctypes.c_ubyte),
    ]


_k32 = None
_wu = None
_cm = None


def _apis():
    global _k32, _wu, _cm
    if _wu is not None:
        return _k32, _wu, _cm
    k32 = ctypes.WinDLL("kernel32", use_last_error=True)
    wu = ctypes.WinDLL("winusb", use_last_error=True)
    cm = ctypes.WinDLL("cfgmgr32", use_last_error=True)
    k32.CreateFileW.restype = w.HANDLE
    k32.CreateFileW.argtypes = [w.LPCWSTR, w.DWORD, w.DWORD, ctypes.c_void_p, w.DWORD, w.DWORD, w.HANDLE]
    k32.CloseHandle.argtypes = [w.HANDLE]
    p = ctypes.c_void_p
    pul = ctypes.POINTER(w.ULONG)
    wu.WinUsb_Initialize.argtypes = [w.HANDLE, ctypes.POINTER(p)]
    wu.WinUsb_Free.argtypes = [p]
    wu.WinUsb_QueryInterfaceSettings.argtypes = [p, ctypes.c_ubyte, ctypes.POINTER(DescriptorInterfaz)]
    wu.WinUsb_QueryPipe.argtypes = [p, ctypes.c_ubyte, ctypes.c_ubyte, ctypes.POINTER(InfoTubo)]
    wu.WinUsb_ControlTransfer.argtypes = [p, Setup, p, w.ULONG, pul, p]
    wu.WinUsb_ReadPipe.argtypes = [p, ctypes.c_ubyte, p, w.ULONG, pul, p]
    wu.WinUsb_WritePipe.argtypes = [p, ctypes.c_ubyte, p, w.ULONG, pul, p]
    wu.WinUsb_ResetPipe.argtypes = [p, ctypes.c_ubyte]
    wu.WinUsb_AbortPipe.argtypes = [p, ctypes.c_ubyte]
    wu.WinUsb_FlushPipe.argtypes = [p, ctypes.c_ubyte]
    wu.WinUsb_SetPipePolicy.argtypes = [p, ctypes.c_ubyte, w.ULONG, w.ULONG, p]
    cm.CM_Get_Device_Interface_List_SizeW.argtypes = [pul, ctypes.POINTER(Guid), w.LPCWSTR, w.ULONG]
    cm.CM_Get_Device_Interface_ListW.argtypes = [ctypes.POINTER(Guid), w.LPCWSTR, p, w.ULONG, w.ULONG]
    pdn = ctypes.POINTER(w.DWORD)
    cm.CM_Locate_DevNodeW.argtypes = [pdn, w.LPCWSTR, w.ULONG]
    cm.CM_Get_Parent.argtypes = [pdn, w.DWORD, w.ULONG]
    cm.CM_Get_Child.argtypes = [pdn, w.DWORD, w.ULONG]
    cm.CM_Get_Sibling.argtypes = [pdn, w.DWORD, w.ULONG]
    cm.CM_Get_Device_IDW.argtypes = [w.DWORD, p, w.ULONG, w.ULONG]
    cm.CM_Get_DevNode_Registry_PropertyW.argtypes = [w.DWORD, w.ULONG, pul, p, pul, w.ULONG]
    cm.CM_Get_Device_ID_List_SizeW.argtypes = [pul, w.LPCWSTR, w.ULONG]
    cm.CM_Get_Device_ID_ListW.argtypes = [w.LPCWSTR, p, w.ULONG, w.ULONG]
    _k32, _wu, _cm = k32, wu, cm
    return k32, wu, cm


def _falla(nombre: str) -> video_qt.ErrorQT:
    codigo = ctypes.get_last_error()
    error = video_qt.ErrorQT(f"{nombre}: error {codigo} ({ctypes.FormatError(codigo).strip()})", "qt_winusb")
    error.winerror = codigo
    return error


def rutas(guid: str) -> list:
    _, _, cm = _apis()
    g = Guid.de_texto(guid)
    largo = w.ULONG()
    if cm.CM_Get_Device_Interface_List_SizeW(ctypes.byref(largo), ctypes.byref(g), None, 0) != 0 or largo.value <= 1:
        return []
    buf = ctypes.create_unicode_buffer(largo.value)
    if cm.CM_Get_Device_Interface_ListW(ctypes.byref(g), None, buf, largo.value, 0) != 0:
        return []
    return [r for r in ctypes.wstring_at(buf, largo.value).split("\x00") if r]


def es_apple(ruta: str) -> bool:
    return "VID_05AC" in ruta.upper()


def normalizar(udid: str) -> str:
    return udid.replace("-", "").strip().upper()


def _instancia(ruta: str) -> Optional[str]:
    partes = ruta.split("#")
    if len(partes) < 4:
        return None
    return "\\".join((partes[0].rsplit("\\", 1)[-1], partes[1], partes[2]))


def _nodo(instancia: str) -> Optional[int]:
    _, _, cm = _apis()
    nodo = w.DWORD()
    if cm.CM_Locate_DevNodeW(ctypes.byref(nodo), instancia, 0) != 0:
        return None
    return nodo.value


def _id_nodo(nodo: int) -> Optional[str]:
    _, _, cm = _apis()
    buf = ctypes.create_unicode_buffer(512)
    if cm.CM_Get_Device_IDW(nodo, buf, 512, 0) != 0:
        return None
    return buf.value


def _padre(ruta: str) -> Optional[int]:
    _, _, cm = _apis()
    instancia = _instancia(ruta)
    nodo = _nodo(instancia) if instancia else None
    if nodo is None:
        return None
    padre = w.DWORD()
    if cm.CM_Get_Parent(ctypes.byref(padre), nodo, 0) != 0:
        return None
    return padre.value


def serie(ruta: str) -> Optional[str]:
    padre = _padre(ruta)
    texto = _id_nodo(padre) if padre is not None else None
    return texto.rsplit("\\", 1)[-1].upper() if texto else None


def del_iphone(ruta: str, udid: str = "") -> bool:
    if not es_apple(ruta):
        return False
    return not udid or (serie(ruta) or "").startswith(normalizar(udid))


def _propiedad(nodo: int, clave: int) -> list:
    _, _, cm = _apis()
    tipo = w.ULONG()
    largo = w.ULONG(2048)
    buf = ctypes.create_string_buffer(largo.value)
    if cm.CM_Get_DevNode_Registry_PropertyW(nodo, clave, ctypes.byref(tipo), buf, ctypes.byref(largo), 0) != 0:
        return []
    texto = buf.raw[: largo.value].decode("utf-16-le", "replace")
    return [x for x in texto.split("\x00") if x]


def _hijos(padre: int) -> Iterator[int]:
    _, _, cm = _apis()
    hijo = w.DWORD()
    if cm.CM_Get_Child(ctypes.byref(hijo), padre, 0) != 0:
        return
    while True:
        yield hijo.value
        siguiente = w.DWORD()
        if cm.CM_Get_Sibling(ctypes.byref(siguiente), hijo.value, 0) != 0:
            return
        hijo = siguiente


def rutas_unicas(guids=GUIDS) -> list:
    """Rutas de las interfaces con alguno de los identificadores, una sola vez por interfaz."""
    vistas, salida = set(), []
    for g in guids:
        for r in rutas(g):
            clave = r.lower().rsplit("#", 1)[0]
            if clave not in vistas:
                vistas.add(clave)
                salida.append(r)
    return salida


def iphone_en_windows() -> bool:
    """Windows tiene conectado un iPhone por USB (el dispositivo compuesto de Apple)."""
    try:
        return any(
            i.upper().startswith("USB\\VID_05AC&PID_12") and "&MI_" not in i.upper() for i in _ids_usb()
        )
    except Exception:
        return False


def _correr_tarea(nombre: str) -> bool:
    import subprocess

    try:
        r = subprocess.run(
            [os.path.join(os.environ["SystemRoot"], "System32", "schtasks.exe"), "/Run", "/TN", nombre],
            capture_output=True, text=True, timeout=15, creationflags=0x08000000,
        )
    except Exception as exc:
        log.warning("no se pudo iniciar la tarea %s: %s", nombre, exc)
        return False
    if r.returncode != 0:
        log.warning("la tarea %s no corrio (%s): %s", nombre, r.returncode, (r.stdout + r.stderr).strip()[:200])
        return False
    return True


def pedir_reinicio() -> bool:
    """Reinicia la conexión USB del iPhone (como reconectar el cable) con la tarea «Ryses\\ReiniciarIphone»."""
    if _correr_tarea(TAREA_REINICIO):
        log.info("reinicio del USB del iPhone pedido a Windows")
        return True
    return False


def pedir_preparacion() -> bool:
    """Pide a Windows que corra la tarea «Ryses\\PrepararLegacy» (autorizada una vez desde Ryses),
    que pone WinUSB en las interfaces del iPhone. No muestra avisos."""
    import subprocess

    try:
        r = subprocess.run(
            [os.path.join(os.environ["SystemRoot"], "System32", "schtasks.exe"), "/Run", "/TN", TAREA_PREPARAR],
            capture_output=True, text=True, timeout=15, creationflags=0x08000000,
        )
    except Exception as exc:
        log.warning("no se pudo iniciar la preparacion de Legacy: %s", exc)
        return False
    if r.returncode != 0:
        log.warning("la tarea de preparacion de Legacy no corrio (%s): %s", r.returncode, (r.stdout + r.stderr).strip()[:200])
        return False
    log.info("preparacion de Legacy pedida a Windows")
    return True


def driver_listo(udid: str = "") -> bool:
    return any(del_iphone(r, udid) for r in rutas_unicas())


def _ids_usb() -> list:
    _, _, cm = _apis()
    banderas = 0x1 | 0x100
    for _ in range(3):
        largo = w.ULONG()
        if cm.CM_Get_Device_ID_List_SizeW(ctypes.byref(largo), "USB", banderas) != 0 or largo.value <= 1:
            return []
        buf = ctypes.create_unicode_buffer(largo.value)
        resultado = cm.CM_Get_Device_ID_ListW("USB", buf, largo.value, banderas)
        if resultado == 0x1A:
            continue
        if resultado != 0:
            return []
        return [x for x in ctypes.wstring_at(buf, largo.value).split("\x00") if x]
    return []


def estado_fotos(udid: str = "") -> str:
    if driver_listo(udid):
        return "listo"
    serie_buscada = normalizar(udid)
    for ident in _ids_usb():
        texto = ident.upper()
        if not texto.startswith("USB\\VID_05AC&PID_") or "&MI_" in texto:
            continue
        if serie_buscada and not texto.rsplit("\\", 1)[-1].startswith(serie_buscada):
            continue
        nodo = _nodo(ident)
        if nodo is None:
            continue
        for hijo in _hijos(nodo):
            compatibles = [c.upper() for c in _propiedad(hijo, PROPIEDAD_COMPATIBLES)]
            if any(c.startswith(ID_FOTOS) for c in compatibles):
                servicio = (_propiedad(hijo, PROPIEDAD_SERVICIO) or [""])[0].upper()
                return "esperando" if servicio in ("WINUSB", "") else "sin_driver"
    return "esperando"


def qt_sin_driver(udid: str = "") -> Optional[str]:
    padres = {p for r in rutas_unicas(GUIDS_FOTOS) if del_iphone(r, udid) for p in [_padre(r)] if p is not None}
    for padre in padres:
        for hijo in _hijos(padre):
            compatibles = [c.upper() for c in _propiedad(hijo, PROPIEDAD_COMPATIBLES)]
            if not any(c.startswith(ID_QT) for c in compatibles):
                continue
            servicio = (_propiedad(hijo, PROPIEDAD_SERVICIO) or [""])[0]
            if servicio.upper() != "WINUSB":
                return _id_nodo(hijo) or "?"
    return None


class Interfaz:
    def __init__(self, ruta: str):
        k32, wu, _ = _apis()
        self.ruta = ruta
        self._archivo = k32.CreateFileW(ruta, GENERIC_RW, COMPARTIR_RW, None, ABRIR_EXISTENTE, BANDERAS_ARCHIVO, None)
        if self._archivo in (None, MANEJO_INVALIDO):
            raise _falla("abrir la interfaz")
        self._h = ctypes.c_void_p()
        if not wu.WinUsb_Initialize(self._archivo, ctypes.byref(self._h)):
            error = _falla("WinUsb_Initialize")
            k32.CloseHandle(self._archivo)
            raise error
        self.descriptor = DescriptorInterfaz()
        if not wu.WinUsb_QueryInterfaceSettings(self._h, 0, ctypes.byref(self.descriptor)):
            error = _falla("WinUsb_QueryInterfaceSettings")
            self.cerrar()
            raise error
        self.tubos = []
        for i in range(self.descriptor.bNumEndpoints):
            info = InfoTubo()
            if wu.WinUsb_QueryPipe(self._h, 0, i, ctypes.byref(info)):
                self.tubos.append((info.id, info.tipo, info.paquete))

    @property
    def clase(self) -> int:
        return self.descriptor.bInterfaceClass

    @property
    def subclase(self) -> int:
        return self.descriptor.bInterfaceSubClass

    @property
    def numero(self) -> int:
        return self.descriptor.bInterfaceNumber

    def bulk(self) -> tuple:
        entrada = next((t[0] for t in self.tubos if t[1] == TIPO_BULK and t[0] & 0x80), None)
        salida = next((t[0] for t in self.tubos if t[1] == TIPO_BULK and not t[0] & 0x80), None)
        return entrada, salida

    def control(self, tipo: int, pedido: int, valor: int, indice: int, largo: int = 0) -> bytes:
        _, wu, _ = _apis()
        buf = ctypes.create_string_buffer(max(largo, 1))
        hecho = w.ULONG()
        if not wu.WinUsb_ControlTransfer(self._h, Setup(tipo, pedido, valor, indice, largo), buf if largo else None, largo, ctypes.byref(hecho), None):
            raise _falla(f"control {pedido:#04x}")
        return buf.raw[: hecho.value]

    def politica(self, tubo: int, clave: int, valor: int, tam: int = 4) -> None:
        _, wu, _ = _apis()
        dato = (ctypes.c_ulong if tam == 4 else ctypes.c_ubyte)(valor)
        if not wu.WinUsb_SetPipePolicy(self._h, tubo, clave, tam, ctypes.byref(dato)):
            raise _falla(f"política {clave:#x} del tubo {tubo:#04x}")

    def reiniciar(self, tubo: int) -> None:
        _, wu, _ = _apis()
        if not wu.WinUsb_ResetPipe(self._h, tubo):
            log.debug("reset del tubo %02x: %s", tubo, ctypes.get_last_error())

    def abortar(self, tubo: int) -> None:
        _, wu, _ = _apis()
        if self._h:
            wu.WinUsb_AbortPipe(self._h, tubo)

    def leer(self, tubo: int, buf, tam: int) -> Optional[int]:
        _, wu, _ = _apis()
        hecho = w.ULONG()
        if wu.WinUsb_ReadPipe(self._h, tubo, buf, tam, ctypes.byref(hecho), None):
            return hecho.value
        codigo = ctypes.get_last_error()
        if codigo == ERROR_TIEMPO:
            return None
        error = video_qt.ErrorQT(f"lectura USB: error {codigo} ({ctypes.FormatError(codigo).strip()})", "qt_winusb")
        error.winerror = codigo
        raise error

    def escribir(self, tubo: int, datos: bytes) -> None:
        _, wu, _ = _apis()
        hecho = w.ULONG()
        if not wu.WinUsb_WritePipe(self._h, tubo, datos, len(datos), ctypes.byref(hecho), None):
            raise _falla("escritura USB")
        if hecho.value != len(datos):
            raise video_qt.ErrorQT(f"escritura USB incompleta: {hecho.value} de {len(datos)}", "qt_winusb")

    def cerrar(self) -> None:
        k32, wu, _ = _apis()
        if self._h:
            wu.WinUsb_Free(self._h)
            self._h = ctypes.c_void_p()
        if self._archivo not in (None, MANEJO_INVALIDO):
            k32.CloseHandle(self._archivo)
            self._archivo = None

    def __enter__(self):
        return self

    def __exit__(self, *_):
        self.cerrar()


def interfaces(udid: str = "") -> list:
    salida = []
    denegado = None
    for ruta in rutas_unicas():
            if not del_iphone(ruta, udid):
                continue
            try:
                salida.append(Interfaz(ruta))
            except video_qt.ErrorQT as error:
                if getattr(error, "winerror", None) == 5:
                    denegado = error
                log.debug("Interfaz USB no disponible: %s", error.detalle)
    if not salida and denegado is not None:
        raise denegado
    return salida


def describir(udid: str = "") -> list:
    lineas = []
    for ruta in rutas_unicas():
            if not del_iphone(ruta, udid):
                continue
            parte = ruta.split("#")[1] if "#" in ruta else ruta
            try:
                with Interfaz(ruta) as i:
                    marca = " (QuickTime)" if (i.clase, i.subclase) == (video_qt.CLASE_VENDEDOR, video_qt.SUBCLASE_QT) else ""
                    tubos = ", ".join(f"{t[0]:02x}/{'bulk' if t[1] == TIPO_BULK else t[1]}/{t[2]}" for t in i.tubos)
                    lineas.append(f"{parte} interfaz {i.numero}: clase {i.clase:02x} subclase {i.subclase:02x} [{tubos}]{marca}")
            except video_qt.ErrorQT as error:
                lineas.append(f"{parte}: {error.detalle}")
    return lineas or ["no hay ninguna interfaz del iPhone con WinUSB"]


def _buscar_qt(udid: str = "") -> Optional[Interfaz]:
    encontrada = None
    for i in interfaces(udid):
        if encontrada is None and (i.clase, i.subclase) == (video_qt.CLASE_VENDEDOR, video_qt.SUBCLASE_QT):
            encontrada = i
        else:
            i.cerrar()
    return encontrada


def solicitar_modo(interfaz: Interfaz, modo: int, confirmar: bool) -> None:
    # Solicitar únicamente los estados que admite el flujo de Ryses.
    if modo not in (0, 2):
        raise ValueError("Modo USB no admitido")
    if confirmar:
        respuesta = interfaz.control(0xC0, video_qt.PEDIDO_QT, 0, modo, 1)
        if respuesta != b"\x00":
            raise video_qt.ErrorQT("Respuesta de cambio de modo inesperada", "qt_modo")
        log.info("QuickTime: modo %d confirmado por interfaz %d", modo, interfaz.numero)
    else:
        interfaz.control(video_qt.TIPO_PEDIDO_QT, video_qt.PEDIDO_QT, 0, modo)
        log.info("QuickTime: modo %d solicitado por interfaz %d", modo, interfaz.numero)


def activar(udid: str = "", espera: float = ESPERA_QT) -> tuple:
    # La presencia del descriptor no acredita que llegue vídeo. El dueño de
    # la sesión valida la primera imagen y limita las recuperaciones.
    qt = _buscar_qt(udid)
    if qt is not None:
        return qt, False
    otras = interfaces(udid)
    limite = time.monotonic() + ESPERA_INTERFAZ
    if not otras and pedir_preparacion():
        limite = time.monotonic() + ESPERA_PREPARAR
    while not otras and time.monotonic() < limite:
        time.sleep(0.25)
        qt = _buscar_qt(udid)
        if qt is not None:
            return qt, False
        otras = interfaces(udid)
    if not otras:
        raise video_qt.ErrorQT("no hay ninguna interfaz del iPhone con WinUSB para mandar el pedido 0x52", "mi00_absent_ask_replug")
    # Se manda desde la interfaz de fotos (clase 06) si está disponible; si solo queda la de
    # QuickTime, se usa esa misma. El pedido 0x52/wIndex=2 fuerza la reenumeración a QuickTime.
    objetivo = next(
        (i for i in otras if (i.clase, i.subclase) != (video_qt.CLASE_VENDEDOR, video_qt.SUBCLASE_QT)),
        otras[0] if otras else None,
    )
    if objetivo is None:
        raise video_qt.ErrorQT("no hay interfaz para mandar el pedido 0x52", "mi00_absent_ask_replug")
    try:
        solicitar_modo(objetivo, 2, confirmar=True)
    except video_qt.ErrorQT as error:
        log.warning("el pedido 0x52 dio error: %s", error.detalle)
    finally:
        for i in otras:
            i.cerrar()
    limite = time.monotonic() + espera
    preparado = False
    while time.monotonic() < limite:
        time.sleep(0.25)
        qt = _buscar_qt(udid)
        if qt is not None:
            return qt, True
        # Windows le puso a QuickTime otro driver (p. ej. el de red de Apple): se pide WinUSB una vez
        if not preparado and qt_sin_driver(udid):
            preparado = True
            if pedir_preparacion():
                limite = max(limite, time.monotonic() + ESPERA_PREPARAR)
    sin_driver = qt_sin_driver(udid)
    if sin_driver:
        raise video_qt.ErrorQT(f"la interfaz de QuickTime no tiene WinUSB: {sin_driver}", "qt_sin_driver")
    raise video_qt.ErrorQT(
        "el iPhone no mostró la interfaz de QuickTime con WinUSB después del pedido 0x52: " + " | ".join(describir(udid)),
        "qt_interface_missing",
    )


def desactivar(udid: str = "", espera: float = 5.0) -> bool:
    abiertas = interfaces(udid)
    try:
        # Priorizar fotos. La de vídeo puede figurar abierta sin aceptar tráfico.
        for i in sorted(abiertas, key=lambda item: item.clase != 6):
            try:
                solicitar_modo(i, 0, confirmar=i.clase == 6)
                break
            except video_qt.ErrorQT as error:
                log.debug("desactivar desde la interfaz %d: %s", i.numero, error.detalle)
    finally:
        for i in abiertas:
            i.cerrar()
    limite = time.monotonic() + espera
    while True:
        if not any(del_iphone(r, udid) for r in rutas_unicas(GUIDS_QT)):
            log.info("QuickTime: interfaz liberada")
            return True
        if time.monotonic() >= limite:
            return False
        time.sleep(0.25)


class SesionWinUSB(video_qt.Sesion):
    def __init__(
        self,
        interfaz: Interfaz,
        al_cuadro: Optional[Callable[[video_qt.Cuadro], None]] = None,
        al_audio: Optional[Callable[[video_qt.Muestra], None]] = None,
        ancho: int = 1920,
        alto: int = 1200,
        volcado=None,
        raw: bool = False,
    ):
        super().__init__(interfaz, al_cuadro, al_audio, ancho, alto, volcado)
        self.qt = interfaz
        self.raw = raw
        self.bytes_usb = 0
        self.paquetes_usb = 0
        self.ping = False
        self._buf = ctypes.create_string_buffer(video_qt.TAM_LECTURA)

    def abrir(self) -> None:
        entrada, salida = self.qt.bulk()
        if entrada is None or salida is None:
            raise video_qt.ErrorQT("la interfaz de QuickTime no trae los dos endpoints bulk")
        self._entrada, self._salida = entrada, salida
        self._interfaz = self.qt.numero
        self._primer_bloque = next(t[2] for t in self.qt.tubos if t[0] == entrada) or 512
        # Es una apertura nueva. No abortar/resetear los canales antes del
        # primer PING del dispositivo. El cierre cancela su propia lectura.
        self.qt.politica(salida, POLITICA_TIEMPO, video_qt.ESCRITURA_MS)
        self.qt.politica(entrada, POLITICA_TIEMPO, 1000)
        self.qt.politica(entrada, POLITICA_AUTO_STALL, 1, 1)
        if self.raw:
            self.qt.politica(entrada, POLITICA_RAW, 1, 1)
        log.info("QuickTime listo por WinUSB: interfaz %d, entrada %02x, salida %02x", self._interfaz, entrada, salida)
        self._hilo = threading.Thread(target=self._leer, name="qt-lector", daemon=True)
        self._hilo.start()

    def _escribir(self, datos: bytes) -> None:
        with self._candado:
            self.qt.escribir(self._salida, datos)

    def _leer(self) -> None:
        try:
            while not self._parar.is_set():
                try:
                    # Para negociar, leer un paquete máximo del endpoint. Pasar
                    # al búfer grande en cuanto el separador entregue datos.
                    tam = video_qt.TAM_LECTURA if self.paquetes_usb else self._primer_bloque
                    n = self.qt.leer(self._entrada, self._buf, tam)
                except video_qt.ErrorQT as error:
                    if not self._parar.is_set() and getattr(error, "winerror", 0) != ERROR_ABORTADO:
                        self.error = error
                        log.warning("%s", error.detalle)
                    break
                if not n:
                    continue
                if not self.bytes_usb:
                    log.info("QuickTime: primera lectura USB (%d bytes)", n)
                self.bytes_usb += n
                trozo = ctypes.string_at(self._buf, n)
                if self.volcado is not None:
                    self.volcado.write(trozo)
                for paquete in self._separador.agregar(trozo):
                    self.paquetes_usb += 1
                    if paquete[:4] == b"gnip":
                        self.ping = True
                        log.info("QuickTime: PING recibido")
                    self.procesador.recibir(paquete)
                if self.procesador.debe_detener:
                    break
        except Exception as error:
            self.error = error
            log.exception("el lector de QuickTime se detuvo")
        finally:
            self._encolar(None)

    def detener(self, espera: float = 3.0) -> None:
        if self._salida is not None and self.vivo() and self.paquetes_usb:
            try:
                for paquete in self.procesador.paquetes_cierre():
                    self._escribir(paquete)
                for cuantas in (1, 2):
                    if not self.procesador.esperar_liberacion(cuantas, espera):
                        log.warning("el iPhone no confirmó el cierre (%d de 2)", cuantas - 1)
                        break
                else:
                    self._escribir(video_qt.paquete_asyn(video_qt.HPD0, video_qt.REF_VACIA))
            except video_qt.ErrorQT as error:
                log.warning("cierre de QuickTime: %s", error.detalle)
        self._parar.set()
        if self._hilo is not None:
            limite = time.monotonic() + 2.0
            while self._hilo.is_alive() and time.monotonic() < limite:
                if self._entrada is not None:
                    self.qt.abortar(self._entrada)
                self._hilo.join(0.05)
        if self._hilo is not None and self._hilo.is_alive():
            log.warning("el lector de QuickTime no terminó; la interfaz queda abierta hasta salir")
        else:
            self.qt.cerrar()
        self._interfaz = None
