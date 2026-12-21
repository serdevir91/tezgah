"""Copy the built .swb macros and their catalog from montaj_editor into tezgah/macros.

Source of truth stays ~/Code/montaj_editor/macros (src/*.vba -> build.py -> *.swb and extra/*.swb, catalog.yaml).
tools/catalog_en.yaml adds the English display text, ribbon groups and the own-window macros (extra/).
This writes macros/*.swb and macros/catalog.json (the add-in reads JSON, no YAML parser inside SOLIDWORKS).
The repo is public: every copied file and the catalog are scanned for work paths and project names first.
Run: python3 tools/sync_macros.py [path/to/montaj_editor/macros]
"""
import json
import re
import shutil
import sys
from pathlib import Path

import yaml

ROOT = Path(__file__).resolve().parent.parent
SRC = Path(sys.argv[1]) if len(sys.argv) > 1 else ROOT.parent / "montaj_editor" / "macros"
OUT = ROOT / "macros"
EN = ROOT / "tools" / "catalog_en.yaml"

# Never publish: work user folder, desktop paths, company vault, project numbers (T01_..., T35...).
LEAK = re.compile(r"soner\.erdevir|C:\\Users\\|robolego|\bT\d{2}[_ -]\d{4}|\bT\d{2}E?\d*[- ]Montaj|\bkule(ye)?\b|KuleyeMontaj", re.I)


def leak_check(name: str, text: str) -> None:
    hits = sorted({m.group(0) for m in LEAK.finditer(text)})
    if hits:
        sys.exit(f"STOP: {name} contains private text {hits}; clean it in montaj_editor first")


def english(m: dict, en: dict) -> dict:
    e = en.get(m["file"])
    if e is None:
        sys.exit(f"STOP: {m['file']} has no English entry in tools/catalog_en.yaml")
    m = dict(m, title=e["title"], description=e.get("description", ""), group=e["group"])
    ep = e.get("params", {})
    params = []
    for p in m.get("params", []):
        p = dict(p)
        t = ep.get(p["key"])
        if t is None:
            sys.exit(f"STOP: {m['file']} param {p['key']} has no English label")
        p["label"] = t["label"]
        if "help" in t or "help" in p:
            p["help"] = t.get("help", "")
        if "default" in p:  # YAML turns defaults like "1" or 15 into str/int; the add-in wants strings
            p["default"] = str(p["default"])
        if "choices" in p:
            names = {str(k): v for k, v in t.get("choices", {}).items()}
            p["choices"] = [[str(c[0]), names.get(str(c[0]), str(c[1]))] for c in p["choices"]]
        params.append(p)
    m["params"] = params
    return m


def main() -> None:
    cat = yaml.safe_load((SRC / "catalog.yaml").read_text(encoding="utf-8"))
    en = yaml.safe_load(EN.read_text(encoding="utf-8"))
    macros = [english(m, en["macros"]) for m in sorted(cat["macros"], key=lambda m: m.get("order", 999))]
    files = {m["file"]: SRC / m["file"] for m in macros}
    for x in en.get("extra", []):
        macros.append({"file": x["file"], "title": x["title"], "description": x.get("description", ""),
                       "group": x["group"], "params": []})
        files[x["file"]] = SRC / "extra" / x["file"]
    for name, path in files.items():
        leak_check(name, path.read_text(encoding="ascii", errors="replace"))
    text = json.dumps({"macros": macros}, ensure_ascii=False, indent=1)
    leak_check("catalog.json", text)
    OUT.mkdir(exist_ok=True)
    for old in OUT.glob("*.swb"):
        old.unlink()
    for name, path in files.items():
        shutil.copy2(path, OUT / name)
    (OUT / "catalog.json").write_text(text, encoding="utf-8")
    print(f"{len(macros)} macros -> {OUT}")


if __name__ == "__main__":
    main()
