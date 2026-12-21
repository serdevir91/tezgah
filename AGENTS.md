# TEZGAH (SOLIDWORKS add-in)

C# .NET Framework 4.8 x64 SOLIDWORKS add-in + MCP bridge. Built on macOS; SOLIDWORKS runs only on the user's work PC (Windows), so every SW behaviour is untested until the user sends `Tezgah_selftest.txt` or a log.

- Build/test/package: `./build.sh` (.NET 8 SDK at `/Volumes/DevSSD/dotnet/dotnet`). Output `dist/Tezgah-<ver>-beta.zip`; release with `gh release create v<ver>-beta --prerelease dist/*.zip`.
- Bump `<Version>`/`<FileVersion>` in `src/Tezgah/Tezgah.csproj` and `src/Tezgah.Mcp/Tezgah.Mcp.csproj` for each release. Keep `AssemblyVersion` 1.0.0.0 (RegAsm /codebase records it).
- Macros: source of truth is `~/Code/montaj_editor/macros/src/*.vba` (build.py -> .swb, catalog.yaml; `'#NOAUTO` macros -> `macros/extra/`). English text, groups and the extra list: `tools/catalog_en.yaml`. Never edit `macros/*.swb` here; run `SYNC=1 ./build.sh` before every release (plain ./build.sh keeps the old catalog.json; sync stops on work paths / project names).
- Macro contract: auto mode via `%TEMP%\MontajEditor_is.txt` (UTF-16 KEY=value, MACRO/EXPIRES/RESULT), see montaj_editor `macros/src/auto.vba`.
- SW API calls only on the SW main thread (AI requests marshal through `AiServer` Control.BeginInvoke). No third-party DLLs inside sldworks.exe (own JSON in `src/Shared/Json.cs`).
- Public repo: no third-party binaries (Dassault interop DLLs come from the local SOLIDWORKS install at kur.bat time), no work files, no personal data. Clean-room: never copy other vendors' add-in text, icons or names.
- Release notes: `CHANGELOG.md`.
