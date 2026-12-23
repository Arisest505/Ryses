#!/usr/bin/env bash
# Arma Ryses-<versión>.zip para actualizar desde la app (Información → Instalar).
# Lleva los archivos del repositorio que usa la app instalada, sin src/, engine/runtime/ ni bin/
# (esas carpetas grandes no cambian entre versiones; cuando cambien, se añaden aquí).
set -euo pipefail
cd "$(dirname "$0")/.."
version=$(sed -n 's:.*<Version>\(.*\)</Version>.*:\1:p' src/Ryses.App/Ryses.App.csproj)
salida=${1:-/tmp/Ryses-$version.zip}
rm -f "$salida"
git ls-files | grep -Ev '^(src/|engine/runtime/|bin/|scripts/|\.gitignore)' | zip -q -X "$salida" -@
echo "$salida"
unzip -l "$salida" | tail -1
