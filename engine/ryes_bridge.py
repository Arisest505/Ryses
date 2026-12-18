#!/usr/bin/env python3
# -*- coding: utf-8 -*-
"""Puente HTTP/SSE de Ryses.

Expone el motor como un servicio local para que la consola web (`consola.html`)
reciba eventos en tiempo real y envíe comandos, sin depender de librerías
externas (solo la biblioteca estándar de Python).

Endpoints:
    GET  /              → consola.html
    GET  /estado        → estado actual del motor (JSON)
    GET  /eventos       → Server-Sent Events con cada evento del motor
    POST /comando       → texto plano: q, r, t <i> <0|1> <x> <y>, s, p, b ...
    POST /modo          → "nuevo" o "legacy"
    POST /iniciar       → arranca el motor
    POST /detener       → apaga el motor ordenadamente

Uso:
    python ryes_bridge.py --puerto 8765
"""

from __future__ import annotations

import argparse
import json
import os
import queue
import sys
import threading
from http.server import BaseHTTPRequestHandler, ThreadingHTTPServer
from urllib.parse import urlparse

# El Python embebido no garantiza el directorio del script en sys.path.
sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
from ryes import RysesEngine

RAIZ = os.path.dirname(os.path.dirname(os.path.abspath(__file__)))
SUSCRIPTORES: list = []
CANDADO = threading.Lock()
MOTOR: RysesEngine


def publicar(evento: dict) -> None:
    texto = json.dumps(evento, ensure_ascii=False)
    with CANDADO:
        destinos = list(SUSCRIPTORES)
    for cola in destinos:
        try:
            cola.put_nowait(texto)
        except queue.Full:
            pass


class Manejador(BaseHTTPRequestHandler):
    server_version = "Ryses/1.0"

    def log_message(self, fmt, *args):
        print("[http] " + (fmt % args), flush=True)

    def _json(self, datos: object, codigo: int = 200) -> None:
        cuerpo = json.dumps(datos, ensure_ascii=False).encode("utf-8")
        self.send_response(codigo)
        self.send_header("Content-Type", "application/json; charset=utf-8")
        self.send_header("Content-Length", str(len(cuerpo)))
        self.send_header("Cache-Control", "no-store")
        self.end_headers()
        self.wfile.write(cuerpo)

    def _texto(self, texto: str, codigo: int = 200, tipo: str = "text/plain; charset=utf-8") -> None:
        cuerpo = texto.encode("utf-8")
        self.send_response(codigo)
        self.send_header("Content-Type", tipo)
        self.send_header("Content-Length", str(len(cuerpo)))
        self.end_headers()
        self.wfile.write(cuerpo)

    def _cuerpo(self) -> str:
        largo = int(self.headers.get("Content-Length", "0"))
        return self.rfile.read(largo).decode("utf-8", "replace").strip() if largo else ""

    def do_GET(self):
        ruta = urlparse(self.path).path
        if ruta in ("/", "/consola.html"):
            archivo = os.path.join(RAIZ, "consola.html")
            if os.path.isfile(archivo):
                with open(archivo, "rb") as f:
                    contenido = f.read()
                self.send_response(200)
                self.send_header("Content-Type", "text/html; charset=utf-8")
                self.send_header("Content-Length", str(len(contenido)))
                self.end_headers()
                self.wfile.write(contenido)
            else:
                self._texto("consola.html no encontrado", 404)
            return

        if ruta.startswith("/assets/"):
            seguro = ruta.lstrip("/").replace("..", "")
            archivo = os.path.join(RAIZ, seguro)
            if os.path.isfile(archivo):
                with open(archivo, "rb") as f:
                    contenido = f.read()
                tipo = "text/css" if archivo.endswith(".css") else (
                    "application/javascript" if archivo.endswith(".js") else "application/octet-stream"
                )
                self.send_response(200)
                self.send_header("Content-Type", tipo + "; charset=utf-8")
                self.send_header("Content-Length", str(len(contenido)))
                self.end_headers()
                self.wfile.write(contenido)
            else:
                self._texto("No encontrado", 404)
            return

        if ruta == "/estado":
            self._json({
                **MOTOR.estado.publico(),
                "python": MOTOR.python,
                "motor": MOTOR.motor,
            })
            return

        if ruta == "/eventos":
            self.send_response(200)
            self.send_header("Content-Type", "text/event-stream; charset=utf-8")
            self.send_header("Cache-Control", "no-cache")
            self.send_header("Connection", "keep-alive")
            self.send_header("Access-Control-Allow-Origin", "*")
            self.end_headers()
            cola: queue.Queue = queue.Queue(maxsize=200)
            with CANDADO:
                SUSCRIPTORES.append(cola)
            self.wfile.write("event: estado\ndata: " + json.dumps(MOTOR.estado.publico()) + "\n\n")
            self.wfile.flush()
            try:
                while True:
                    try:
                        texto = cola.get(timeout=15)
                    except queue.Empty:
                        self.wfile.write(": keep-alive\n\n")
                        self.wfile.flush()
                        continue
                    self.wfile.write("data: " + texto + "\n\n")
                    self.wfile.flush()
            except (BrokenPipeError, ConnectionResetError):
                pass
            finally:
                with CANDADO:
                    if cola in SUSCRIPTORES:
                        SUSCRIPTORES.remove(cola)
            return

        self._texto("No encontrado", 404)

    def do_POST(self):
        global MOTOR
        ruta = urlparse(self.path).path
        cuerpo = self._cuerpo()

        if ruta == "/comando":
            ok = MOTOR.comando(cuerpo)
            self._json({"ok": ok, "comando": cuerpo})
            return
        if ruta == "/modo":
            if cuerpo not in ("nuevo", "legacy"):
                self._json({"ok": False, "error": "modo debe ser nuevo o legacy"}, 400)
                return
            MOTOR.set_modo(cuerpo)
            self._json({"ok": True, "modo": cuerpo})
            return
        if ruta == "/iniciar":
            MOTOR.iniciar()
            self._json({"ok": True, "fase": MOTOR.estado.fase})
            return
        if ruta == "/detener":
            MOTOR.detener()
            self._json({"ok": True, "fase": MOTOR.estado.fase})
            return
        if ruta == "/udid":
            MOTOR.estado.udid = cuerpo
            self._json({"ok": True, "udid": cuerpo})
            return

        self._texto("No encontrado", 404)


def main() -> None:
    global MOTOR
    parser = argparse.ArgumentParser(description="Puente HTTP de Ryses")
    parser.add_argument("--puerto", type=int, default=8765)
    parser.add_argument("--modo", choices=("nuevo", "legacy"), default="nuevo")
    parser.add_argument("--python", default=None)
    args = parser.parse_args()

    MOTOR = RysesEngine(modo=args.modo, python=args.python, on_evento=publicar)
    publicar({"e": "bridge", "puerto": args.puerto, "modo": args.modo})
    MOTOR.iniciar()

    servidor = ThreadingHTTPServer(("127.0.0.1", args.puerto), Manejador)
    print("Ryses Bridge en http://127.0.0.1:%d" % args.puerto, flush=True)
    try:
        servidor.serve_forever()
    except KeyboardInterrupt:
        pass
    finally:
        MOTOR.detener()
        servidor.server_close()


if __name__ == "__main__":
    main()
