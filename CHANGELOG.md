# Changelog

## 0.3.1-beta (2026-12-21)
- New **Batch STEP** macro: parts and assemblies of a folder or the open document to STEP; optionally every component of the open assembly; up-to-date STEP files are skipped; output next to the model or in one folder. Runs with the central settings.
- New ribbon group **Export**: Batch PDF and Batch STEP.

## 0.3.0-beta (2026-12-21)
- English user interface: ribbon, settings window, messages, self-test report, AI tool descriptions, installer scripts, README. The macros' own messages are still Turkish.
- "Lama ayır" is now **Split parts by keyword**: splits out the specific parts whose name contains a keyword (e.g. bracket;attachment). The first keyword starts the file name; output folder `Ayrilan_Parcalar`; the keyword is required.
- **Batch properties** updated to the latest macro: procurement type detected from geometry (laser plate, bent sheet, profile, machined), keep manual "purchased" values, profile parts as purchased or welded, skip parts not used in the main assembly.
- 7 more macros (open their own window): Sheet metal DXF, Stock size, Link dimensions, Name dimensions, Model check, Drawing check (Excel), Assembly photos.
- New ribbon group "Design tools"; groups come from the catalog.
- Fallback install (`kur_yedek.bat`) copies the SOLIDWORKS interop DLLs from the local SOLIDWORKS install; the package ships no Dassault files.
- Clearer "package missing" message when the source-code zip or the zip itself is run.

## 0.2.0-beta (2026-12-20)
- New name: TEZGAH.
- Central settings window: all macro settings in one place; buttons run with these settings without questions, results in one message.
- Add your own .swp/.swb macros to the ribbon; icons are generated, the ribbon refreshes at once.
- AI: one-click connection to Claude Code / Claude Desktop / Codex with an "always allow" rule. `run_macro` runs with the saved settings without a window and returns the result; `list_macros` shows the settings.
- Self-test: finds the RunMacro2 module name with a test macro.

## 0.1.0 (2026-12-20)
- First skeleton: ribbon, 13 macro buttons, save events, MCP bridge.
