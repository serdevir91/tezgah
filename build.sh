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
python3 - "$OUT/BENIOKU.txt" "$VER" <<'PY'
import sys
text = f"""TEZGAH {sys.argv[2]} beta - SOLIDWORKS imalat eklentisi

KURULUM (bir kez)
1. Bu "Tezgah" klasorunu kalici bir yere koyun, ornegin C:\\Tezgah
2. SOLIDWORKS'u kapatin.
3. kur.bat dosyasina sag tik > Yonetici olarak calistir.
4. SOLIDWORKS'u acin: TEZGAH sekmesi gelir.

GUNCELLEME
SOLIDWORKS'u kapatin, yeni zip'i ayni yere acin (icindeki "Tezgah" klasoru eskisinin
uzerine yazilir). kur.bat gerekmez.
Klasor degistiyse kur.bat'i yeniden calistirin.

KULLANIM
- TEZGAH > Ayarlar: tum makro ayarlari, makro ekleme, yapay zeka baglantisi.
- Makro dugmeleri bu ayarlarla, soru sormadan calisir.
- TEZGAH > AI baglantisi > "Claude Code'a bagla" (veya Desktop / Codex): bir kez yapilir.

SORUN
- Sekme yok: Araclar > Eklentiler listesinde TEZGAH isaretli mi? Degilse kur_yedek.bat (yonetici).
- Oz-test dugmesi masaustune Tezgah_oz-test.txt yazar; sorun olursa bu dosyayi gonderin.
- Kaldirmak: kaldir.bat (yonetici).
"""
open(sys.argv[1], "w", newline="\r\n", encoding="utf-8").write(text)
PY
(cd dist && rm -f "$NAME.zip" && zip -qr "$NAME.zip" Tezgah)
echo "hazir: $(pwd)/dist/$NAME.zip ($(du -h "dist/$NAME.zip" | cut -f1))"
