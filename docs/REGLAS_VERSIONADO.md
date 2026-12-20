# REGLAS_VERSIONADO.md — Regla obligatoria de notas de versión

Toda versión de Ryses **debe** publicarse con una nota. Sin nota, la versión no es válida.

## 1. Dónde vive la nota

`versiones.json` en la raíz del repositorio. Lo lee `Controlador.CargarNotas()` y se muestra en:

- **Inicio** → tarjeta *Versión actual* ( abre **Información** al pulsarla).
- **Información** → módulo *Línea de tiempo*, ordenado de la versión más nueva a la más antigua.

## 2. Formato (obligatorio)

```json
{
  "version": "0.1.5",
  "fecha": "2026-12-20",
  "titulo": "Frase corta de qué cambió",
  "cambios": [
    "Cambio 1 en palabras simples",
    "Cambio 2",
    "Cambio 3"
  ]
}
```

Reglas:

1. `version`: `X.Y.Z` **sin** la letra `v`. Debe coincidir con `<Version>` en `Ryses.App.csproj` y con el `tag_name` del release en GitHub (`vX.Y.Z`).
2. `fecha`: `AAAA-MM-DD`.
3. `titulo`: máximo 8 palabras.
4. `cambios`: entre 1 y 5 frases, en español, sin jerga innecesaria.
5. Se ordena por versión, no por fecha.

## 3. Números de versión y qué se muestra

Formato `MAYOR.MEDIANA.MICRO` (ej. `0.1.6`).

1. Cada cambio publicado sube la **micro**: `0.1.5` → `0.1.6`.
2. La micro llega como máximo a `9`. Después de `X.Y.9` sigue la siguiente **mediana**: `0.1.9` → `0.2.0` (nunca `0.1.10`).
3. Igual con la mediana: después de `X.9.9` sigue la siguiente **mayor**: `0.9.9` → `1.0.0`.
4. En la app (Información → Línea de tiempo) **solo se muestran versiones medianas y mayores** (`0.1.0`, `0.2.0`, `1.0.0`…). Las microversiones se juntan dentro de su mediana con la frase «Incluye 0.1.1 a 0.1.6». Lo hace `Controlador.CargarNotas()`.
5. La versión mediana instalada aparece abierta; las demás se abren al pulsarlas (sin tooltips).
6. En `versiones.json` se sigue anotando cada microversión: la app las agrupa sola.

Las versiones viejas `0.0.10` a `0.0.16` son anteriores a esta regla; quedan agrupadas dentro de `0.0.0`.

## 4. Checklist para publicar una versión

- [ ] Subir `<Version>` en `src/Ryses.App/Ryses.App.csproj`.
- [ ] Añadir la entrada a `versiones.json`.
- [ ] Crear el tag `vX.Y.Z` y el release en GitHub con el mismo título y los mismos cambios.
- [ ] Adjuntar Ryses-X.Y.Z.zip al release y comprobar su digest SHA-256.
- [ ] Añadir una fila a `docs/CAMBIOS.md` y actualizar `docs/VALIDACION.md`.
- [ ] Compilar (`dotnet publish -c Release`) y probar: la tarjeta de Inicio muestra la versión y *Buscar actualización* responde.

## 5. Diseño

La línea de tiempo usa los tokens established: Negro para el badge de versión, `OroClaro` para el número, `Vidrio.99` para la tarjeta, `Borde.Claro` para el contorno y `Txt.Sub` para el resumen. No se introducen colores nuevos.

---

**Ryses · regla de versionado · 2026-12-19**
