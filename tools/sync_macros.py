"""Copy the built .swb macros and their catalog from montaj_editor into tezgah/macros.

Source of truth stays ~/Code/montaj_editor/macros (src/*.vba -> build.py -> *.swb, catalog.yaml).
This writes macros/*.swb and macros/catalog.json (the add-in reads JSON, no YAML parser inside SOLIDWORKS).
Run: python3 tools/sync_macros.py [path/to/montaj_editor/macros]
"""
import json
import shutil
import sys
from pathlib import Path

import yaml

ROOT = Path(__file__).resolve().parent.parent
SRC = Path(sys.argv[1]) if len(sys.argv) > 1 else ROOT.parent / "montaj_editor" / "macros"
OUT = ROOT / "macros"


def main() -> None:
    cat = yaml.safe_load((SRC / "catalog.yaml").read_text(encoding="utf-8"))
    macros = sorted(cat["macros"], key=lambda m: m.get("order", 999))
    OUT.mkdir(exist_ok=True)
    for old in OUT.glob("*.swb"):
        old.unlink()
    for m in macros:
        shutil.copy2(SRC / m["file"], OUT / m["file"])
        for p in m.get("params", []):
            # YAML turns defaults like "1" or 15 into str/int; the add-in wants strings
            if "default" in p:
                p["default"] = str(p["default"])
            if "choices" in p:
                p["choices"] = [[str(c[0]), str(c[1])] for c in p["choices"]]
    (OUT / "catalog.json").write_text(json.dumps({"macros": macros}, ensure_ascii=False, indent=1), encoding="utf-8")
    print(f"{len(macros)} makro -> {OUT}")


if __name__ == "__main__":
    main()
