#!/usr/bin/env python3
# -*- coding: utf-8 -*-
"""Ryses Engine — orquestador del puente iPhone.

Envuelve `puente_iphone.py` (GPL-3.0) con las tres garantías que faltaban:

1. Circuit breaker: tras N desconexiones, fuerza el modo "nuevo" y deja de
   reenviar la transferencia 0x52 que provoca la reenumeración USB.
2. Backoff exponencial: 1, 2, 4, 8, 16, 30 s (antes era 1,5 s fijo).
3. Apagado ordenado: envía `q`, espera al proceso y solo luego hace terminate.

Uso:
    python ryes.py --modo nuevo
    python ryes.py --modo legacy --udid 00008130-...

Este archivo es código propio de Ryses; el motor que invoca es GPL-3.0.
"""

from __future__ import annotations

import argparse
import json
import os
import queue
import shutil
import subprocess
import sys
import threading
import time
from dataclasses import dataclass, field
from typing import Callable, Optional

AQUI = os.path.dirname(os.path.abspath(__file__))
MOTOR = os.path.join(AQUI, "puente_iphone.py")

RUNTIMES = [
    os.path.join(AQUI, "runtime", "python.exe"),
    r"C:\Users\logan\AppData\Local\Programs\LyXel\bin\iphone\python\python.exe",
]

BACKOFF = [1.0, 2.0, 4.0, 8.0, 16.0, 30.0]
UMBRAL_CIRCUIT = 2          # desconexiones antes de forzar modo nuevo
VENTANA_CIRCUIT = 90.0      # segundos para contar desconexiones


def encontrar_python(explicito: Optional[str] = None) -> str:
    if explicito:
        return explicito
    entorno = os.environ.get("RYSES_PYTHON")
    if entorno:
        return entorno
    for ruta in RUNTIMES:
        if os.path.isfile(ruta):
            return ruta
    for nombre in ("python", "python3"):
        encontrado = shutil.which(nombre)
        if encontrado:
            return encontrado
    raise RuntimeError(
        "No se encontró Python. Instala Python 3.13 con requirements.txt "
        "o define RYSES_PYTHON / --python."
    )


@dataclass
class Estado:
    fase: str = "detenido"
    modo: str = "nuevo"
    udid: str = ""
    modelo: str = ""
    ios: str = ""
    ancho: int = 0
    alto: int = 0
    puerto_video: int = 0
    puerto_mando: int = 0
    desconexiones: int = 0
    reinicios: int = 0
    circuito_abierto: bool = False
    ultimo_error: str = ""
    eventos: list = field(default_factory=list)

    def publico(self) -> dict:
        return {
            "fase": self.fase,
            "modo": self.modo,
            "udid": self.udid,
            "modelo": self.modelo,
            "ios": self.ios,
            "ancho": self.ancho,
            "alto": self.alto,
            "puerto_video": self.puerto_video,
            "puerto_mando": self.puerto_mando,
            "desconexiones": self.desconexiones,
            "reinicios": self.reinicios,
            "circuito_abierto": self.circuito_abierto,
            "ultimo_error": self.ultimo_error,
        }


class RysesEngine:
    """Gestiona el ciclo de vida del puente y aplica el circuit breaker."""

    def __init__(
        self,
        modo: str = "nuevo",
        udid: str = "",
        python: Optional[str] = None,
        motor: str = MOTOR,
        on_evento: Optional[Callable[[dict], None]] = None,
        umbral: int = UMBRAL_CIRCUIT,
    ) -> None:
        self.estado = Estado(modo=modo, udid=udid)
        self.python = encontrar_python(python)
        self.motor = motor
        self.on_evento = on_evento
        self.umbral = umbral
        self.proceso: Optional[subprocess.Popen] = None
        self.cola: queue.Queue = queue.Queue()
        self._salir = threading.Event()
        self._hilo: Optional[threading.Thread] = None
        self._marcas_desconexion: list = []
        self._bloqueo = threading.Lock()

    # ------------------------------------------------------------- eventos
    def _emitir(self, evento: dict) -> None:
        evento = dict(evento)
        evento.setdefault("origen", "ryes")
        self.estado.eventos.append(evento)
        if len(self.estado.eventos) > 200:
            self.estado.eventos.pop(0)
        self.cola.put(evento)
        if self.on_evento:
            try:
                self.on_evento(evento)
            except Exception:
                pass

    def _procesar(self, datos: dict) -> None:
        tipo = datos.get("e")
        if tipo == "hola":
            self.estado.fase = "iniciando"
        elif tipo == "paso":
            self.estado.fase = "esperando"
            self.estado.ultimo_error = datos.get("codigo", "") if datos.get("estado") == "falta" else ""
        elif tipo == "listo":
            self.estado.fase = "conectado"
            self.estado.modelo = datos.get("modelo", self.estado.modelo)
            self.estado.ios = datos.get("ios", self.estado.ios)
            self.estado.ancho = datos.get("ancho", self.estado.ancho)
            self.estado.alto = datos.get("alto", self.estado.alto)
            self.estado.udid = datos.get("serie", self.estado.udid) or self.estado.udid
            self._marcas_desconexion.clear()
            self.estado.circuito_abierto = False
        elif tipo == "video":
            self.estado.puerto_video = datos.get("puerto", self.estado.puerto_video)
            self.estado.ancho = datos.get("ancho", self.estado.ancho)
            self.estado.alto = datos.get("alto", self.estado.alto)
        elif tipo == "mando":
            self.estado.puerto_mando = datos.get("puerto", self.estado.puerto_mando)
        elif tipo in ("error", "desconectado"):
            codigo = datos.get("codigo", tipo)
            self.estado.ultimo_error = codigo
            self.estado.fase = "reconectando"
            ahora = time.time()
            self._marcas_desconexion = [
                m for m in self._marcas_desconexion if ahora - m < VENTANA_CIRCUIT
            ]
            self._marcas_desconexion.append(ahora)
            self.estado.desconexiones = len(self._marcas_desconexion)
            if self.estado.desconexiones >= self.umbral and self.estado.modo != "nuevo":
                self.estado.circuito_abierto = True
                self._emitir({
                    "e": "circuit-breaker",
                    "detalle": "Legacy falló repetidamente; se fuerza modo nuevo",
                })
                self.set_modo("nuevo", reiniciar=True)

    # ------------------------------------------------------------- lector
    def _leer(self, proceso: subprocess.Popen) -> None:
        assert proceso.stdout is not None
        for linea in iter(proceso.stdout.readline, ""):
            if self._salir.is_set():
                break
            linea = linea.strip()
            if not linea:
                continue
            try:
                datos = json.loads(linea)
            except json.JSONDecodeError:
                self._emitir({"e": "raw", "texto": linea[:500]})
                continue
            self._procesar(datos)
            self._emitir(datos)

    # ------------------------------------------------------------- ciclo
    def iniciar(self) -> None:
        with self._bloqueo:
            if self.proceso and self.proceso.poll() is None:
                return
            self._salir.clear()
            entorno = os.environ.copy()
            entorno["LYXEL_IPHONE_VIDEO"] = self.estado.modo
            entorno["PYTHONUNBUFFERED"] = "1"
            entorno["PYTHONIOENCODING"] = "utf-8"
            args = [self.python, "-I", "-X", "utf8", self.motor]
            if self.estado.udid:
                args.append("--udid")
                args.append(self.estado.udid)
            self._emitir({
                "e": "engine-start",
                "modo": self.estado.modo,
                "python": self.python,
            })
            self.proceso = subprocess.Popen(
                args,
                stdin=subprocess.PIPE,
                stdout=subprocess.PIPE,
                stderr=subprocess.PIPE,
                env=entorno,
                text=True,
                encoding="utf-8",
                errors="replace",
                bufsize=1,
                cwd=AQUI,
            )
            self._hilo = threading.Thread(
                target=self._leer, args=(self.proceso,), daemon=True
            )
            self._hilo.start()
            self.estado.fase = "iniciando"

    def detener(self) -> None:
        with self._bloqueo:
            proc = self.proceso
            if not proc:
                self.estado.fase = "detenido"
                return
            if proc.poll() is None and proc.stdin:
                try:
                    proc.stdin.write("q\n")
                    proc.stdin.flush()
                except Exception:
                    pass
            try:
                proc.wait(timeout=4)
            except subprocess.TimeoutExpired:
                proc.terminate()
                try:
                    proc.wait(timeout=2)
                except subprocess.TimeoutExpired:
                    proc.kill()
            self.proceso = None
            self.estado.fase = "detenido"
            self._emitir({"e": "engine-stop"})

    def comando(self, texto: str) -> bool:
        proc = self.proceso
        if not proc or proc.poll() is not None or not proc.stdin:
            return False
        texto = texto.strip()
        if not texto or "\n" in texto:
            return False
        try:
            proc.stdin.write(texto + "\n")
            proc.stdin.flush()
            return True
        except Exception:
            return False

    def set_modo(self, modo: str, reiniciar: bool = True) -> None:
        if modo not in ("nuevo", "legacy"):
            return
        cambio = modo != self.estado.modo
        self.estado.modo = modo
        self._emitir({"e": "modo", "modo": modo})
        if cambio and reiniciar:
            self.detener()
            time.sleep(0.5)
            self.iniciar()

    def reconectar(self) -> None:
        self.comando("r")

    def esperar_evento(self, timeout: float = 1.0) -> Optional[dict]:
        try:
            return self.cola.get(timeout=timeout)
        except queue.Empty:
            return None

    def ejecutar(self) -> None:
        """Bucle CLI con backoff. Se detiene con Ctrl+C."""
        intento = 0
        self.iniciar()
        try:
            while not self._salir.is_set():
                if self.proceso is None or self.proceso.poll() is not None:
                    espera = BACKOFF[min(intento, len(BACKOFF) - 1)]
                    intento += 1
                    self._emitir({"e": "backoff", "segundos": espera})
                    time.sleep(espera)
                    self.iniciar()
                evento = self.esperar_evento(0.4)
                if evento and evento.get("e") in ("listo", "fin"):
                    intento = 0
        except KeyboardInterrupt:
            self._salir.set()
        finally:
            self.detener()


def main() -> None:
    parser = argparse.ArgumentParser(description="Ryses Engine")
    parser.add_argument("--modo", choices=("nuevo", "legacy"), default="nuevo")
    parser.add_argument("--udid", default="")
    parser.add_argument("--python", default=None)
    parser.add_argument("--motor", default=MOTOR)
    args = parser.parse_args()

    def mostrar(evento: dict) -> None:
        print(json.dumps(evento, ensure_ascii=False), flush=True)

    engine = RysesEngine(
        modo=args.modo,
        udid=args.udid,
        python=args.python,
        motor=args.motor,
        on_evento=mostrar,
    )
    engine.ejecutar()


if __name__ == "__main__":
    main()
