#!/bin/bash
# Build TEZGAH on macOS: add-in (embed + copy interop), MCP bridge, tests, and the beta zip.
# Usage: ./build.sh            -> dist/Tezgah/ and dist/Tezgah-<version>-beta.zip
# The folder inside the zip is always "Tezgah": an update unpacks over the old one, so the registered
# RegAsm codebase path stays valid and an old DLL is never loaded by mistake.
#        SYNC=1 ./build.sh     -> first refresh macros/ from ../montaj_editor/macros
set -euo pipefail
cd "$(dirname "$0")"
DOTNET="${DOTNET:-/Volumes/DevSSD/dotnet/dotnet}"
export DOTNET_CLI_TELEMETRY_OPTOUT=1 DOTNET_NOLOGO=1
VER=$(sed -n 's:.*<Version>\(.*\)</Version>.*:\1:p' src/Tezgah/Tezgah.csproj)
NAME="Tezgah-${VER}-beta"
OUT="dist/Tezgah"

[ "${SYNC:-0}" = "1" ] && python3 tools/sync_macros.py

"$DOTNET" test src/Tezgah.Tests 2>&1 | grep -E "error|Passed!|Failed" | head -20
rm -rf "$OUT" "dist/$NAME.zip" obj/pkg
for m in embed copy; do
  "$DOTNET" build src/Tezgah/Tezgah.csproj -c Release -p:InteropMode=$m -o "obj/pkg/$m" 2>&1 | grep -E "error|warning CS|Build succeeded" | sort -u
done
"$DOTNET" build src/Tezgah.Mcp/Tezgah.Mcp.csproj -c Release -o obj/pkg/mcp 2>&1 | grep -E "error|warning CS|Build succeeded" | sort -u

mkdir -p "$OUT/paket/embed" "$OUT/paket/copy" "$OUT/macros"
cp obj/pkg/embed/Tezgah.dll "$OUT/paket/embed/"
# Dassault interop DLLs are never shipped: kur.bat copy takes them from the local SOLIDWORKS api\redist
cp obj/pkg/copy/Tezgah.dll "$OUT/paket/copy/"
for m in embed copy; do
  cp obj/pkg/mcp/Tezgah.Mcp.exe selftest/Merhaba.swb "$OUT/paket/$m/"
done
cp macros/*.swb macros/catalog.json "$OUT/macros/"
cp kur.bat kur_yedek.bat kaldir.bat "$OUT/"
python3 - "$OUT/README.txt" "$VER" <<'PY'
import sys
text = f"""TEZGAH {sys.argv[2]} beta - SOLIDWORKS manufacturing add-in

INSTALL (once)
1. Put this "Tezgah" folder in a permanent place, for example C:\\Tezgah
2. Close SOLIDWORKS.
3. Right-click kur.bat > Run as administrator.
4. Open SOLIDWORKS: the TEZGAH tab appears.

UPDATE
Close SOLIDWORKS and unzip the new zip to the same place (its "Tezgah" folder
overwrites the old one). No need to run kur.bat.
If the folder moved, run kur.bat again.

USE
- TEZGAH > Settings: all macro settings, adding macros, AI connection.
- Macro buttons run with these settings, without asking.
- TEZGAH > AI connection > "Connect Claude Code" (or Desktop / Codex): done once.

TROUBLESHOOTING
- No tab: is TEZGAH ticked in Tools > Add-Ins? If not, run kur_yedek.bat (as administrator).
- The Self-test button writes Tezgah_selftest.txt to the desktop; send this file if something goes wrong.
- To uninstall: kaldir.bat (as administrator).
"""
open(sys.argv[1], "w", newline="\r\n", encoding="utf-8").write(text)
PY
(cd dist && rm -f "$NAME.zip" && zip -qr "$NAME.zip" Tezgah)
echo "ready: $(pwd)/dist/$NAME.zip ($(du -h "dist/$NAME.zip" | cut -f1))"
