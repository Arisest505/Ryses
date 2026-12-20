import asyncio
import ctypes

import io
import os
import sys
import unittest
from pathlib import Path
from types import SimpleNamespace
from unittest.mock import AsyncMock, Mock, patch

sys.path.insert(0, str(Path(__file__).resolve().parents[1] / "engine"))
import puente_iphone as motor
import winusb_qt
import video_qt
import video_legado


class Pruebas(unittest.IsolatedAsyncioTestCase):
    async def test_dispositivo(self):
        equipo = SimpleNamespace(serial="simulado", connection_type="USB")
        with patch.object(motor.usbmux, "list_devices", AsyncMock(return_value=[equipo])), patch.object(motor, "emitir"):
            self.assertEqual(await motor.buscar_iphone(motor.Pasos()), "simulado")

    async def test_varios(self):
        equipo = SimpleNamespace(serial="simulado", connection_type="USB")
        with patch.object(motor.usbmux, "list_devices", AsyncMock(return_value=[equipo] * 2)), patch.object(motor, "emitir"), patch.object(motor, "modo_pedido", return_value="legacy"):
            with self.assertRaises(motor.Paso):
                await motor.buscar_iphone(motor.Pasos())

    async def test_sin_reinicio(self):
        with patch.object(winusb_qt, "iphone_en_windows", return_value=True), patch.object(winusb_qt, "pedir_reinicio") as reset:
            self.assertTrue(await motor.revisar_iphone_perdido())
            reset.assert_not_called()

    async def test_cierre(self):
        async def conectar(*args):
            await asyncio.sleep(30)
        for orden in ("q\n", ""):
            with patch.object(sys, "stdin", io.StringIO(orden)), patch.object(motor, "conectar", conectar), patch.object(motor, "modo_pedido", return_value="legacy"), patch.object(motor, "Legado") as clase, patch.object(motor, "emitir") as emitir:
                await asyncio.wait_for(motor.principal(), 2)
                clase.return_value.cerrar.assert_called_once_with()
                emitir.assert_called_with("fin")

    def test_activacion_por_fotos(self):
        fotos = Mock(clase=6, subclase=1, numero=0)
        fotos.control.return_value = b"\x00"
        nueva = Mock()
        with patch.object(winusb_qt, "_buscar_qt", side_effect=[None, nueva]), patch.object(winusb_qt, "interfaces", return_value=[fotos]), patch.object(winusb_qt.time, "sleep"):
            self.assertEqual(winusb_qt.activar("simulado"), (nueva, True))
            fotos.control.assert_called_once_with(0xC0, 0x52, 0, 2, 1)
            fotos.cerrar.assert_called_once()

    def test_cierre_por_fotos(self):
        fotos = Mock(clase=6, numero=0)
        fotos.control.return_value = b"\x00"
        qt = Mock(clase=255, numero=2)
        with patch.object(winusb_qt, "interfaces", return_value=[qt, fotos]), patch.object(winusb_qt, "rutas_unicas", return_value=[]):
            self.assertTrue(winusb_qt.desactivar("simulado", 0))
            fotos.control.assert_called_once_with(0xC0, 0x52, 0, 0, 1)
            qt.control.assert_not_called()
            fotos.cerrar.assert_called_once()
            qt.cerrar.assert_called_once()

    def test_usb(self):
        i = Mock()
        with patch.object(winusb_qt, "interfaces", return_value=[i]), patch.object(winusb_qt, "rutas_unicas", return_value=[]):
            self.assertTrue(winusb_qt.desactivar("simulado", 0))
            self.assertEqual(i.control.call_args.args[1:], (0x52, 0, 0))
            i.cerrar.assert_called_once()

    def test_cerrar_una_vez(self):
        legado = video_legado.Legado()
        legado._usado = True
        legado.udid = "simulado"
        legado.sesion = sesion = Mock()
        with patch.object(winusb_qt, "desactivar", return_value=True) as apagar:
            legado.cerrar()
            legado.cerrar()
            sesion.detener.assert_called_once()
            apagar.assert_called_once_with("simulado", 3.0)

    def test_tiempos(self):
        for v, resultado in (("0",0),("40",0.04),("x",0.05),("-5",0.05),("999",0.05)):
            with patch.dict(os.environ, TEST_MS=v):
                self.assertEqual(motor.demora("TEST_MS",50), resultado)

    async def test_sin_imagen_no_abre_control(self):
        legado = video_legado.Legado()
        legado.sesion = Mock(bytes_usb=0)
        legado.sesion.vivo.return_value = True
        self.assertFalse(await motor.esperar_imagen(legado, 0))
        self.assertIn("sin datos", legado.diagnostico())
        legado.sesion.bytes_usb = 16
        legado.sesion.ping = True
        self.assertIn("H.264", legado.diagnostico())
        with patch.object(motor, "buscar_iphone", AsyncMock(return_value="simulado")), patch.object(motor, "iniciar_legacy", AsyncMock(return_value=False)), patch.object(motor, "confiar", AsyncMock()) as confiar:
            await motor.conectar(SimpleNamespace(salir=False), motor.Pasos(), legado)
            confiar.assert_not_awaited()

    async def test_idr_y_entrega_tardia(self):
        legado = video_legado.Legado()
        legado.sesion = Mock()
        legado.sesion.vivo.return_value = True
        def cuadro(n, clave, ancho=720):
            return video_qt.Cuadro(b"\x00\x00\x00\x01\x65", n / 60, 1, clave, ancho, 1280, n)
        legado._al_cuadro(cuadro(0, False))
        legado._al_cuadro(cuadro(1, True, 0))
        self.assertFalse(legado.primero.is_set())
        legado._al_cuadro(cuadro(2, True))
        legado._al_cuadro(cuadro(3, False))
        self.assertTrue(await motor.esperar_imagen(legado, 0))
        escritor = Mock()
        escritor.transport.get_write_buffer_size.return_value = 0
        emisor = video_legado.EmisorH264(escritor)
        legado.conectar(emisor)
        self.assertEqual(emisor.cuadros, 2)
        self.assertEqual(escritor.write.call_args_list[0].args[0], b"h264")
        legado._al_cuadro(cuadro(4, False))
        legado.conectar(None)
        await asyncio.sleep(0)
        self.assertEqual(emisor.cuadros, 2)

    def test_negociacion_usb(self):
        interfaz = Mock(numero=2, tubos=[(0x86, 2, 512), (5, 2, 512)])
        interfaz.bulk.return_value = 0x86, 5
        sesion = winusb_qt.SesionWinUSB(interfaz)
        fragmentos = [video_qt.paquete_ping()[:5], video_qt.paquete_ping()[5:]]
        def leer(tubo, buf, tam):
            if not fragmentos:
                sesion._parar.set()
                return None
            b = fragmentos.pop(0)
            ctypes.memmove(buf, b, len(b))
            return len(b)
        interfaz.leer.side_effect = leer
        sesion.abrir()
        sesion._hilo.join(1)
        interfaz.abortar.assert_not_called()
        interfaz.reiniciar.assert_not_called()
        self.assertEqual(interfaz.leer.call_args_list[0].args[2], 512)
        self.assertEqual(sesion.bytes_usb, 16)
        self.assertTrue(sesion.ping)
        interfaz.escribir.assert_called_once_with(5, video_qt.paquete_ping())
        sesion.detener()
        interfaz.cerrar.assert_called_once()

    def test_sin_paquetes_no_envia_cierre(self):
        interfaz = Mock()
        sesion = winusb_qt.SesionWinUSB(interfaz)
        sesion._salida = 5
        with patch.object(sesion, "vivo", return_value=True):
            sesion.detener(0)
        interfaz.escribir.assert_not_called()
        interfaz.cerrar.assert_called_once()

    async def test_error_31_sin_reconexion_automatica(self):
        legado = video_legado.Legado()
        entrada = SimpleNamespace(salir=False, esperar=AsyncMock(side_effect=["", "r"]))
        with patch.object(legado, "preparar", return_value=False), patch.object(legado, "diagnostico", return_value="lectura USB: error 31"), patch.object(legado, "liberar_para_reintento") as liberar, patch.object(motor, "emitir") as emitir:
            self.assertFalse(await motor.iniciar_legacy(legado, "simulado", entrada, motor.Pasos()))
            self.assertEqual(emitir.call_args.args[0], "video_estado")
            self.assertEqual(entrada.esperar.call_args.args[0], 60)
            self.assertEqual(liberar.call_count, 1)
            self.assertFalse(legado.intento_consumido)

    def test_silencio_sin_escrituras(self):
        interfaz = Mock(numero=2, tubos=[(0x86, 2, 512), (5, 2, 512)])
        interfaz.bulk.return_value = 0x86, 5
        sesion = winusb_qt.SesionWinUSB(interfaz)
        def silencio(*args):
            if interfaz.leer.call_count >= 4:
                sesion._parar.set()
            return None
        interfaz.leer.side_effect = silencio
        sesion.abrir()
        sesion._hilo.join(1)
        sesion.detener()
        interfaz.escribir.assert_not_called()
        self.assertFalse(sesion.ping)

    def test_hid(self):
        self.assertEqual([motor.a_hid(v) for v in [-1,0,1,2]], [0,0,65535,65535])


if __name__ == "__main__":
    unittest.main(verbosity=2)
