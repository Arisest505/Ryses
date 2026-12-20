# NOTICE — Atribuciones y cumplimiento

Este archivo complementa el `LICENSE` (GPL-3.0) del repositorio Ryses.

## 1. Motor del iPhone (GPL-3.0)

Los siguientes archivos son software libre bajo **GNU GPL v3**:

- `engine/puente_iphone.py`
- `engine/video_iphone.py`
- `engine/video_legado.py`
- `engine/video_qt.py`
- `engine/winusb_qt.py`

**Fuente completa:** los mismos cinco archivos, incluidos en este repositorio. No hay versión "minificada" ni binaria: el código fuente que se distribuye es el código ejecutable.

Texto de la licencia: `engine/LICENCIAS/GPL-3.0.txt` (también copiado en `LICENSE`).

## 2. pymobiledevice3 (GPL-3.0)

Ryses depende de **pymobiledevice3 11.72.0**, de @doronz88, bajo GPL-3.0-or-later.

- Repositorio: https://github.com/doronz88/pymobiledevice3
- El árbol completo incluye el runtime en `engine/runtime` y pymobiledevice3 en `Lib/site-packages`. El ZIP incremental 0.2.6 omite el runtime y requiere una instalación completa previa.
- También se deben revisar los componentes de `engine/LICENCIAS/PAQUETES.txt`, entre ellos ipsw-parser, opack2, pytun-pmd3 y pmd-*. Cada componente conserva su licencia.
- La publicación debe identificar la fuente correspondiente a cada componente distribuido y conservar sus avisos. El inventario local por sí solo no verifica el cumplimiento de todas las obligaciones.

### Motor de vídeo

La distribución completa contiene scrcpy modificado y bibliotecas auxiliares. Véanse `bin/scrcpy/LICENSE.txt` y `bin/scrcpy/MODIFICACIONES.txt`.

## 3. quicktime_video_hack (MIT)

`engine/video_qt.py` implementa en Python el protocolo de espejo por USB de QuickTime siguiendo a **quicktime_video_hack**, de Daniel Paulus:

- Repositorio: https://github.com/danielpaulus/quicktime_video_hack
- Commit referenciado: `d81396e2e7758d98c2a594853b64f98b54a8a871`

No se copió código Go: se tomaron el orden de los mensajes, los valores mágicos, los formatos de respuesta y los diccionarios anunciados al iPhone.

MIT License · Copyright (c) 2019 danielpaulus. El texto completo está en `engine/LICENCIAS/QuickTime-qvh-MIT.txt`.

## 4. Python y dependencias permisivas

Python 3.13.17 (PSF License, `engine/LICENCIAS/Python-LICENSE.txt`) y el resto de paquetes listados en `engine/LICENCIAS/PAQUETES.txt` conservan sus licencias originales (MIT, BSD, Apache-2.0, LGPL-3.0, MPL-2.0). Ryses no las modifica.

## 5. Código propio de Ryses

`engine/ryes.py`, `engine/ryes_bridge.py`, `consola.html`, `index.html`, `assets/` y `docs/` son creación de Ryses y se publican bajo la misma licencia GPL-3.0 del repositorio para evitar incompatibilidades de copyleft.

---

**Ryses · avisos legales · 2026-12-17**
