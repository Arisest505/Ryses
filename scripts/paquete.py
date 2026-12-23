"""Construye el ZIP incremental a partir de una publicación local limpia."""
from pathlib import Path
from zipfile import ZipFile, ZIP_DEFLATED
from xml.etree import ElementTree
import hashlib
import json
import sys

base = Path(__file__).resolve().parents[1]
v = ElementTree.parse(base / "src/Ryses.App/Ryses.App.csproj").findtext(".//Version")
notas = json.loads((base / "versiones.json").read_text("utf-8"))
if notas[-1]["version"] != v or not notas[-1]["cambios"]:
    raise SystemExit("Faltan las notas de la versión")
salida = Path(sys.argv[1]) if len(sys.argv) > 1 else base / "dist" / f"Ryses-{v}.zip"
publicar = Path(sys.argv[2]) if len(sys.argv) > 2 else base / "publicar"
if not publicar.is_dir():
    raise SystemExit("No existe la carpeta de publicación: " + str(publicar))
if salida.name != f"Ryses-{v}.zip":
    raise SystemExit("Nombre de paquete incorrecto")
salida.parent.mkdir(exist_ok=True, parents=True)
archivos = ["LICENSE", "NOTICE.md", "Ryses.bat", "versiones.json"]
archivos += ["publicar/" + app + ext for app in ("Ryses", "RysesDriver")
             for ext in (".dll", ".exe", ".runtimeconfig.json", ".deps.json")]
archivos += ["engine/" + modulo + ".py" for modulo in
             ("puente_iphone", "video_iphone", "video_legado", "video_qt", "winusb_qt")]
archivos += ["assets/img/" + img for img in ("banner.svg", "perfil-ryes.png", "ryes.ico", "ryses-app.ico",
             "ryses-app.png", "ryses-icono-512.png", "ryses-icono.svg", "zorro-ryes.png",
             "ryses-video.ico", "ryses-video.png", "ryses-video.svg")]
archivos += ["engine/LICENCIAS/" + doc for doc in ("GPL-3.0.txt", "LEEME.txt", "PAQUETES.txt", "Python-LICENSE.txt", "QuickTime-qvh-MIT.txt")]
tmp = salida.with_suffix(".zip.tmp")
with ZipFile(tmp, "w", ZIP_DEFLATED) as zipfile:
    for nombre in archivos:
        archivo = publicar / Path(nombre).name if nombre.startswith("publicar/") else base / nombre
        if archivo.resolve() != archivo.absolute() or not archivo.is_file():
            raise SystemExit("Archivo ausente o enlazado: " + nombre)
        zipfile.write(archivo, nombre)
with ZipFile(tmp) as zipfile:
    if zipfile.testzip() is not None:
        raise SystemExit("ZIP incorrecto")
tmp.replace(salida)
print(len(archivos), "archivos", hashlib.sha256(salida.read_bytes()).hexdigest(), salida.name)
