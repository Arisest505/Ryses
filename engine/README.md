# Motor Ryses

Contiene el puente iPhone (GPL-3.0) más el orquestador propio de Ryses.

```
engine/
├─ puente_iphone.py      motor original (GPL-3.0)
├─ video_iphone.py       transporte RTP/HEVC/AAC (GPL-3.0)
├─ video_qt.py           protocolo QuickTime qvh (GPL-3.0; qvh MIT)
├─ video_legado.py       modo Legacy (GPL-3.0)
├─ winusb_qt.py          WinUSB vía ctypes (GPL-3.0)
├─ ryes.py               ORQUESTADOR PROPIO (circuit breaker + backoff)
├─ ryes_bridge.py        puente HTTP/SSE para la consola web
├─ requirements.txt      dependencias con versiones fijadas
└─ LICENCIAS/            textos legales completos
```

## Arranque rápido

```powershell
cd C:\Users\logan\Documents\Ryses\engine
python ryes.py --modo nuevo
```

Para la consola web:

```powershell
python ryes_bridge.py --puerto 8765
```

Abre `http://127.0.0.1:8765`.

## Python

`ryes.py` detecta automáticamente, en este orden:

1. `RYSES_PYTHON` (variable de entorno).
2. `--python <ruta>`.
3. `engine/runtime/python.exe` (si copias el runtime embebido).
4. `C:\Users\logan\AppData\Local\Programs\LyXel\bin\iphone\python\python.exe`.
5. `python` / `python3` del PATH.

Con un Python limpio, instala antes:

```powershell
py -3.13 -m venv .venv
.\.venv\Scripts\python -m pip install -r requirements.txt
$env:RYSES_PYTHON = ".\.venv\Scripts\python.exe"
```

## Qué corrige el orquestador

El bug documentado en `../docs/ORIGEN.md` era:

- `puente_iphone.py` reintentaba cada 1,5–3 s sin backoff.
- El modo Legacy reenviaba `0x52` y reenumeraba el USB.
- Eso bloqueaba `WUDFRd` (evento 10116) y causaba el ciclo conectar/desconectar.

`ryes.py` añade:

| Salvaguarda | Valor |
|---|---|
| Circuit breaker | 2 desconexiones en 90 s → fuerza modo `nuevo` |
| Backoff | 1, 2, 4, 8, 16, 30 s |
| Apagado | envía `q`, espera 4 s, `terminate`, `kill` como último recurso |
| Un solo dueño | el proceso del motor se crea una sola vez por instancia |

## Endpoints del puente

| Método | Ruta | Uso |
|---|---|---|
| GET | `/` | Consola web |
| GET | `/estado` | Estado JSON del motor |
| GET | `/eventos` | SSE, un evento por línea |
| POST | `/comando` | `q`, `r`, `t i 0/1 x y`, `s`, `p`, `b ...` |
| POST | `/modo` | `nuevo` o `legacy` |
| POST | `/iniciar` / `/detener` | Ciclo de vida |

## Licencia

Este directorio contiene código **GPL-3.0**. Ver `LICENCIAS/` y el `LICENSE` del repositorio.
