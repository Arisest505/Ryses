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

## 3. Comparación automática

La línea de tiempo es una línea vertical con un punto por versión. Solo la **versión instalada** aparece abierta con sus cambios en viñetas; las anteriores muestran únicamente el número y se despliegan al pulsarlo, sin tooltips. Así se evita scroll innecesario. Cada punto es un `NotaVersion` con `EsActual` y `Expandido`.

## 4. Checklist para publicar una versión

- [ ] Subir `<Version>` en `src/Ryses.App/Ryses.App.csproj`.
- [ ] Añadir la entrada a `versiones.json`.
- [ ] Crear el tag `vX.Y.Z` y el release en GitHub con el mismo título y los mismos cambios.
- [ ] Adjuntar el instalador `.exe` al release (lo usa `Actualizador`).
- [ ] Añadir una fila a `docs/CAMBIOS.md` y a `AUDIT.md` §5.
- [ ] Compilar (`dotnet publish -c Release`) y probar: la tarjeta de Inicio muestra la versión y *Buscar actualización* responde.

## 5. Diseño

La línea de tiempo usa los tokens established: Negro para el badge de versión, `OroClaro` para el número, `Vidrio.99` para la tarjeta, `Borde.Claro` para el contorno y `Txt.Sub` para el resumen. No se introducen colores nuevos.

---

**Ryses · regla de versionado · 2026-12-19**
