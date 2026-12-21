# TEZGAH

**A manufacturing workbench inside SOLIDWORKS.** One ribbon tab for sheet metal, profiles, drawings and assemblies. AI assistants such as Claude and Codex can also connect to SOLIDWORKS through it.

> **Beta.** Not yet run on a real SOLIDWORKS install; this is the first test release. Back up important files before running a macro. Most macros have a "Dry run" option.

## What it does

- Adds a **TEZGAH** tab to SOLIDWORKS (parts, assemblies, drawings).
- **21 manufacturing macros**, one click each:

| Group | Macros |
|---|---|
| Properties | Assign material, Batch properties (Material, Weight, procurement type detected from geometry, Quantity) |
| Sheet / Profile | Sheet metal DWG (laser), Sheet metal DXF, Split profiles, Split parts by keyword, Flat bar DWG, Weld tabs and slots |
| Drawings | Auto drawings, Add dimensions, Drawing check (Excel) |
| Export | Batch PDF (drawings), Batch STEP (parts, assemblies, all components of the open assembly) |
| Assembly | Auto explode (real disassembly order), Exploded drawing (BOM + balloons), Export images and BOM, Assembly photos |
| Design tools | Stock size, Link dimensions, Name dimensions, Model check |

- **Central settings window** (TEZGAH > Settings) holds every setting of every macro. 14 macros then run with these settings and ask no questions; results come back in one message. Empty folder and assembly fields are taken from the document open in SOLIDWORKS. The 7 newer macros (Sheet metal DXF, Design tools, Drawing check, Assembly photos) still open their own window.
- **Add your own macros** (Settings > Add / remove macros). Any `.swp` / `.swb` becomes a ribbon button in its own group, with a generated icon.
- **AI connection (MCP).** Claude Code, Claude Desktop, Codex and other MCP clients can use SOLIDWORKS on this PC:
  - read document info, the assembly tree with quantities, properties, material, mass and bounding box;
  - write properties, save, export STEP/PDF/STL;
  - run TEZGAH macros with your settings, with one-off overrides;
  - run their own VBA code (full SOLIDWORKS API).
  - **Connect once.** "Connect Claude Code" also writes the client's "always allow" rule, so the AI does not ask for permission on every action. The session key renews itself on every start.
- **Self-test** reports the state of the install.

The macros' own messages and reports are still in Turkish.

## Install

1. On the [Releases](../../releases) page download `Tezgah-x.y.z-beta.zip` under **Assets**. "Source code (zip)" is not the install package and has no `paket` folder.
2. Unzip it to a permanent place such as `C:\`. Every release contains the same `Tezgah` folder (`C:\Tezgah`).
3. Close SOLIDWORKS.
4. Right-click `kur.bat` > **Run as administrator**. RegAsm's `RA0000` warning is normal.
5. Start SOLIDWORKS; the **TEZGAH** tab appears. Press **Self-test** first.

**Update:** close SOLIDWORKS and unzip the new release to the same place; the `Tezgah` folder is overwritten. No need to run `kur.bat` again unless the folder moved.

**Uninstall:** `kaldir.bat` (as administrator).

Requirements: Windows 10/11 x64, SOLIDWORKS 64-bit (supported versions not tested yet), .NET Framework 4.8 (built into Windows).

## Connecting an AI

On the TEZGAH > **AI connection** page:

- **Connect Claude Code** runs `claude mcp add --scope user tezgah ...` and adds the `mcp__tezgah` allow rule to `~/.claude/settings.json`.
- **Connect Claude Desktop** writes the server into `claude_desktop_config.json`. Claude Desktop asks once per tool: choose "Always allow" the first time each tool is used.
- **Connect Codex** writes `[mcp_servers.tezgah]` with `default_tools_approval_mode = "approve"` into `~/.codex/config.toml` (per the Codex docs; older Codex versions may not know this key and will ask once).
- **Copy lines** for other MCP clients. The bridge is `paket\embed\Tezgah.Mcp.exe`, a stdio server without arguments.

The first version of every config file it changes is kept as `*.tezgah-yedek`.

Security: with "don't ask for permission" on, the AI runs every tool without approval, including `run_vba` (arbitrary VBA code) and `save_document`; turn it off on the AI page if you do not want that. The add-in only accepts connections from `127.0.0.1` (this PC) with the session key. Every tool that changes files is logged. The connection can be switched off in Settings.

| Tool | What it does |
|---|---|
| `sw_status` | SOLIDWORKS version, active document |
| `list_open_documents` | Open documents |
| `get_document_info` | Configurations, properties, material, mass, bounding box |
| `get_assembly_tree` | Component tree and quantities |
| `get_selection` | Selected objects |
| `list_macros` | Macros and their current settings |
| `open_document` | Opens a file (read-only by default) |
| `set_custom_property` | Writes a property (does not save) |
| `save_document` | Saves |
| `export_document` | STEP / PDF / STL / ... copy |
| `run_macro` | Runs a TEZGAH macro with its settings, without a window |
| `run_vba` | Runs VBA code and returns the output |

## Files

| What | Where |
|---|---|
| Settings | `%APPDATA%\Tezgah\ayarlar.json` |
| Added macros | `%APPDATA%\Tezgah\kullanici_makrolari.json` |
| Log | `%LOCALAPPDATA%\Tezgah\logs\` |
| AI connection info | `%LOCALAPPDATA%\Tezgah\ai.json` |

## Development

Builds on macOS (SOLIDWORKS is only needed to run it):

```bash
./build.sh            # tests + add-in (embed, copy) + MCP bridge + dist/Tezgah-<version>-beta.zip
SYNC=1 ./build.sh     # first refresh the macros from ../montaj_editor/macros
```

- `src/Tezgah/`: the add-in (C#, .NET Framework 4.8, x64, COM).
- `src/Tezgah.Mcp/`: MCP bridge (stdio JSON-RPC, TCP to the add-in).
- `src/Shared/`: JSON, tool list, MCP protocol (compiled into both projects as source, no extra DLL).
- `src/Tezgah.Tests/`: tests without SOLIDWORKS (xUnit, .NET 8).
- `macros/`: ready `.swb` macros and `catalog.json` (settings definitions). Their sources live in a separate repo; `tools/sync_macros.py` copies them, adds the English text from `tools/catalog_en.yaml` and refuses files with work paths or project names.

Interop modes: `kur.bat` = embedded interop (recommended); `kur_yedek.bat` = interop DLLs next to the add-in (fallback; the DLLs are copied from SOLIDWORKS' own `api\redist` folder at install time, the package ships no Dassault files).

---

SOLIDWORKS is a registered trademark of Dassault Systèmes. TEZGAH is an independent add-in.
