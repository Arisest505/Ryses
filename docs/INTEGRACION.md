# INTEGRACION.md — Motor integrado en Ryses

## 1. Qué se integró

El proyecto pasó de ser solo interfaz a incluir el **motor real**:

| Capa | Origen | Estado |
|---|---|---|
| Protocolo JSON / TCP del puente | GPL-3.0 (LyXel) | Integrado en `engine/` |
| Módulos `puente_iphone.py`, `video_*.py`, `winusb_qt.py` | GPL-3.0 | Integrados sin modificar |
| Orquestador `ryes.py` | **Propio de Ryses** | Circuit breaker + backoff + apagado limpio |
| Puente HTTP/SSE `ryes_bridge.py` | **Propio de Ryses** | Control desde la web |
| Consola `consola.html` | **Propia de Ryses** | Eventos, comandos y panel táctil |
| UI WPF `.NET` de la app original | Cerrada | **No integrada** (se sustituye por la web) |

## 2. Arquitectura resultante

```
consola.html  ──SSE──>  ryes_bridge.py  ──>  ryes.py  ──>  puente_iphone.py
     │                       │                 │                │
     └──POST /comando─────────┘                 │                ├─ pymobiledevice3
                                                │                ├─ DisplayService / HID
                                                │                └─ WinUSB / qvh
                                                └─ circuit breaker
```

## 3. Flujo de una prueba real

1. Conecta el iPhone por USB y desbloquéalo (toca **Confiar**).
2. `cd engine` → `python ryes_bridge.py --puerto 8765`.
3. Abre `http://127.0.0.1:8765`.
4. Pulsa **Iniciar motor**. La consola mostrará `hola`, `IOS-AMDS ok`, `IOS-USB ok`, `IOS-LOCK ok`, `IOS-TRUST ok`, `IOS-DEVMODE ok`, `IOS-DDI ok`, `IOS-BRIDGE ok`, `listo`.
5. El panel táctil envía `t <dedo> <0|1> <x> <y>` al dispositivo.
6. Si el modo Legacy falla dos veces en 90 s, `ryes.py` emite `circuit-breaker`, cambia a `nuevo` y reinicia con backoff.

## 4. Licencia

Al integrar código GPL-3.0, **todo el repositorio Ryses pasa a GPL-3.0** (`LICENSE`). Los textos originales están en `engine/LICENCIAS/`. Esto es un cambio respecto a la licencia inicial del proyecto y quedó registrado en `AUDIT.md`.

## 5. Funcionalidades pendientes (no incluidas en esta integración)

El motor entrega video/audio por TCP en tramas `h265`/`h264`/`aac`/`pcm`. La consola web muestra eventos y control, pero **no decodifica el video**: hace falta un reproductor con Media Source Extensions o un cliente nativo. Esto se documenta como trabajo futuro en `ARQUITECTURA.md` §7.

Tampoco se integraron: perfiles de scrcpy, editor de mapeador, optimización Android ni la pantalla virtual (dependían del ejecutable WPF cerrado).

---

**Ryses · integración del motor · 2026-12-17**
