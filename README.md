# TEZGAH

**SOLIDWORKS içinde imalat tezgahı.** Sac, profil, teknik resim ve montaj işlerini tek sekmeden yapan bir SOLIDWORKS eklentisi. Claude, Codex gibi yapay zekalar da bu eklentiyle SOLIDWORKS'e bağlanıp çalışabilir.

> **Beta.** Henüz gerçek SOLIDWORKS üzerinde çalıştırılmadı; ilk deneme sürümüdür. Önemli dosyalarda çalıştırmadan önce yedek alın; makroların çoğunda "Deneme modu" vardır.

## Ne yapar

- SOLIDWORKS'te **TEZGAH** sekmesi açar (parça, montaj, resim).
- **13 imalat makrosu** tek tıkla çalışır:

| Grup | Makrolar |
|---|---|
| Özellik | Malzeme ata, Toplu özellik (Malzeme, Ağırlık, TeminŞekli, Adet) |
| Sac / Profil | Sac DWG (lazer açınımları), Profil ayır, Lama ayır, Lama DWG, Kaynak çentiği (tırnak-yuva) |
| Teknik Resim | Otomatik teknik resim, Ölçü ekle, Toplu PDF |
| Montaj | Otomatik patlatma (söküm sırasıyla), Patlatma resmi (BOM + balon), Görsel aktar |

- **Merkezi ayar penceresi** (TEZGAH > Ayarlar). Her makronun bütün ayarları tek pencerede. Düğmeye basınca makro bu ayarlarla, soru sormadan çalışır; sonuç mesajları tek pencerede gelir. Boş bırakılan klasör ve montaj alanları SOLIDWORKS'te açık olan belgeden alınır.
- **Kendi makronu ekle** (Ayarlar > Makro ekle / çıkar). Herhangi bir `.swp` / `.swb` makro şeride kendi grubunda düğme olur. İkonu kendiliğinden çizilir.
- **Yapay zeka bağlantısı (MCP).** Claude Code, Claude Desktop, Codex ve diğer MCP istemcileri bu bilgisayardaki SOLIDWORKS'ü kullanır:
  - Belge bilgisi, montaj ağacı ve adetler, özellikler, malzeme, kütle, sınır kutusu okur.
  - Özellik yazar, kaydeder, STEP/PDF/STL dışa aktarır.
  - TEZGAH makrolarını kullanıcının ayarlarıyla çalıştırır, ayarı tek seferlik değiştirebilir.
  - Kendi yazdığı VBA kodunu çalıştırır (tam SOLIDWORKS API'si).
  - **Bağlantı bir kez kurulur.** "Claude Code'a bağla" düğmesi istemcinin "her zaman izin ver" kuralını da yazar, yapay zeka her işlemde izin sormaz. Oturum anahtarı her açılışta kendiliğinden yenilenir.
- **Öz-test** düğmesi kurulumun durumunu raporlar.

## Kurulum

1. [Releases](../../releases) sayfasında **Assets** altındaki `Tezgah-x.y.z-beta.zip` dosyasını indirin. "Source code (zip)" kurulum paketi değildir, içinde `paket` klasörü yoktur.
2. Zip'i `C:\` gibi kalıcı bir yere açın; içinden her sürümde aynı adlı `Tezgah` klasörü çıkar (`C:\Tezgah`).
3. SOLIDWORKS'ü kapatın.
4. `kur.bat` dosyasına sağ tık, **Yönetici olarak çalıştır**. RegAsm'ın `RA0000` uyarısı normaldir.
5. SOLIDWORKS'ü açın, **TEZGAH** sekmesi gelir.

**Güncelleme:** SOLIDWORKS'ü kapatın, yeni zip'i aynı yere açın; `Tezgah` klasörü eskisinin üzerine yazılır. `kur.bat` yeniden gerekmez (klasör değiştiyse gerekir).

**Kaldırma:** `kaldir.bat` (yönetici).

Gereksinimler: Windows 10/11 x64, SOLIDWORKS (64 bit; hangi sürümlerde çalıştığı henüz denenmedi), .NET Framework 4.8 (Windows'ta hazır gelir).

## Yapay zekayı bağlamak

TEZGAH > **AI bağlantısı** sayfasında:

- **Claude Code'a bağla**: `claude mcp add --scope user tezgah ...` çalıştırır ve `~/.claude/settings.json` içine `mcp__tezgah` izin kuralını ekler.
- **Claude Desktop'a bağla**: `claude_desktop_config.json` içine sunucuyu yazar. Claude Desktop izni araç başına sorar: her aracın ilk kullanımında bir kez "Her zaman izin ver" seçin (en çok araç sayısı kadar, sonra sormaz).
- **Codex'e bağla**: `~/.codex/config.toml` içine `[mcp_servers.tezgah]` ve `default_tools_approval_mode = "approve"` yazar (Codex belgelerine göre; eski Codex sürümlerinde bu anahtar olmayabilir, o zaman Codex bir kez sorar).
- **Satırları kopyala**: diğer MCP istemcileri için. Köprü `paket\embed\Tezgah.Mcp.exe`, stdio sunucudur, argüman almaz.

Değiştirilen her yapılandırma dosyasının ilk hali `*.tezgah-yedek` olarak saklanır.

Güvenlik: "izin sormasın" açıkken yapay zeka `run_vba` (rastgele VBA kodu) ve `save_document` dahil tüm araçları onaysız çalıştırır; bunu istemiyorsanız AI sayfasında kapatın. Eklenti yalnız `127.0.0.1` (bu bilgisayar) üzerinden ve oturum anahtarıyla bağlantı kabul eder. Dosya değiştiren her araç kayıt dosyasına yazılır. Bağlantı Ayarlar'dan kapatılabilir.

| Araç | Ne yapar |
|---|---|
| `sw_status` | SOLIDWORKS sürümü, etkin belge |
| `list_open_documents` | Açık belgeler |
| `get_document_info` | Konfigürasyon, özellik, malzeme, kütle, sınır kutusu |
| `get_assembly_tree` | Bileşen ağacı ve adetler |
| `get_selection` | Seçili nesneler |
| `list_macros` | Makrolar ve şu anki ayar değerleri |
| `open_document` | Dosya açar (varsayılan salt okunur) |
| `set_custom_property` | Özellik yazar (kaydetmez) |
| `save_document` | Kaydeder |
| `export_document` | STEP / PDF / STL / ... kopya |
| `run_macro` | TEZGAH makrosunu ayarlarla, penceresiz çalıştırır |
| `run_vba` | VBA kodu çalıştırır, çıktıyı döner |

## Dosyalar

| Ne | Nerede |
|---|---|
| Ayarlar | `%APPDATA%\Tezgah\ayarlar.json` |
| Eklenen makrolar | `%APPDATA%\Tezgah\kullanici_makrolari.json` |
| Kayıt (log) | `%LOCALAPPDATA%\Tezgah\logs\` |
| Yapay zeka bağlantı bilgisi | `%LOCALAPPDATA%\Tezgah\ai.json` |

## Geliştirme

macOS'ta derlenir (SOLIDWORKS gerekmez, yalnız çalıştırmak için gerekir):

```bash
./build.sh            # testler + eklenti (embed, copy) + MCP köprüsü + dist/Tezgah-<sürüm>-beta.zip
SYNC=1 ./build.sh     # önce makroları ../montaj_editor/macros'tan yeniler
```

- `src/Tezgah/`: eklenti (C#, .NET Framework 4.8, x64, COM).
- `src/Tezgah.Mcp/`: MCP köprüsü (stdio JSON-RPC, TCP ile eklentiye).
- `src/Shared/`: JSON, araç listesi, MCP protokolü (iki projeye kaynak olarak girer, ek DLL yok).
- `src/Tezgah.Tests/`: SOLIDWORKS'süz testler (xUnit, .NET 8).
- `macros/`: hazır `.swb` makrolar ve `catalog.json` (ayar tanımları). Kaynakları ayrı depoda tutulur, `tools/sync_macros.py` ile kopyalanır.

Interop kipleri: `kur.bat` = gömülü interop (önerilen); `kur_yedek.bat` = interop DLL'leri eklentinin yanında (yedek; DLL'ler kurulumda SOLIDWORKS'ün `api\redist` klasöründen kopyalanır, pakette Dassault dosyası yoktur).

---

SOLIDWORKS, Dassault Systèmes'in tescilli markasıdır. TEZGAH bağımsız bir eklentidir.
