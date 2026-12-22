<div align="center">

# Pulse

**Dil:** [English](README.md) | Türkçe

**Windows 11 için modern ve akıcı Dynamic Island**

Medya kontrolleri, senkronize şarkı sözleri, Pomodoro odak sayacı, dosya rafı ve sistem kontrolleri tek bir yerel masaüstü aracında.

<p>
  <a href="https://github.com/sandrotonal/pulse/releases/latest"><strong>⬇ Windows için İndir</strong></a>
  &nbsp;·&nbsp;
  <a href="#canli-onizleme">Önizleme</a>
  &nbsp;·&nbsp;
  <a href="https://github.com/sandrotonal/pulse/issues/new">Hata bildir</a>
</p>

<sub>Windows 10/11 &nbsp;·&nbsp; x64 &nbsp;·&nbsp; Taşınabilir (kurulum gerektirmez) &nbsp;·&nbsp; Canlı EN / TR &nbsp;·&nbsp; 439 Test &nbsp;·&nbsp; MIT</sub>

<br />

<p id="canli-onizleme">
  <img src="docs/images/pulse-demo.webp" width="760" alt="Pulse Dynamic Island demo: Medya, boşta şerit, Split Island, Sistem ve Denetim, Dosya Rafı ve Git & GitHub paneli" />
</p>

[![Son Sürüm](https://img.shields.io/github/v/release/sandrotonal/pulse?style=flat-square&color=30D158&label=Sürüm)](https://github.com/sandrotonal/pulse/releases/latest)
[![İndirmeler](https://img.shields.io/github/downloads/sandrotonal/pulse/total?style=flat-square&color=0078D4)](https://github.com/sandrotonal/pulse/releases)
[![NET 9](https://img.shields.io/badge/.NET-9.0-512BD4?style=flat-square&logo=dotnet)](https://dotnet.microsoft.com/)
[![WinUI 3](https://img.shields.io/badge/WinUI-3.0-0078D4?style=flat-square&logo=windows11)](https://learn.microsoft.com/en-us/windows/apps/winui/winui3/)
[![Testler](https://img.shields.io/badge/Tests-439%20Passing-30D158?style=flat-square)](tests/Pulse.Tests)
[![Lisans](https://img.shields.io/badge/License-MIT-green?style=flat-square)](LICENSE)

</div>

---

## Neden Pulse?

- **Gerçekten Yerel & Akıcı** — Electron veya WebView olmadan C# / .NET 9, WinUI 3 ve `Microsoft.UI.Composition` yay fiziğiyle çalışır.
- **Taşınabilir & Gizli** — Ekstra kurulum gerektirmeyen tek `Pulse.exe`; hesap yok, medya ve OCR işlemleri tamamen cihazında.
- **Testli & İki Dilli** — 439 otomatik xUnit testi, yeniden başlatmadan **Türkçe & İngilizce** geçişi ve tam ekran oyun uyumu.

---

## Özellikler

### Medya
- Yerel Windows GSMTC ile Spotify, Apple Music, YouTube, tarayıcılar ve VLC kontrolü.
- `lrclib` canlı senkronize şarkı sözleri, etkileşimli sarma çubuğu, ±15 sn atlama, albüm kapağı cam tonlaması ve ses çıkışı seçici.

### Odak
- `25/50 dk` çalışma, `5/15 dk` mola ve `1–180 dk` özel süre seçenekli monokrom Pomodoro sayacı.
- İsteğe bağlı **Odakta Otomatik Rahatsız Etmeyin** ve bitiş uyarı sesi.

### Masaüstü Araçları
- WASAPI ses kaydırıcısı, tek tık **Global Mikrofon Susturma**, canlı pil/şarj göstergesi, kulaklık durumu ve boşta şerit (saat, tarih, Open-Meteo hava durumu).
- Windows toast bildirimleri (WhatsApp, Discord, tarayıcılar), Bluetooth, indirme ve ekran görüntüsü kapsülleri.

### Dosya Rafı (Drop Shelf)
- Dosya, görsel veya metinleri adaya sürükleyip bırakın — ya da `Win+Shift+S` ekran görüntüleri otomatik rafa düşsün.
- Sabitleme, Hızlı Not, Quick Look önizleme, çevrimdışı `Windows.Media.Ocr` metin kopyalama, `Hepsini Sürükle` ve tek tık ZIP paketleme.

### Geliştirici Araçları *(İsteğe bağlı)*
- Sıfır CPU `.git` izleme + ETag önbellekli GitHub REST API paneli (5. sayfa).
- Branch/değişiklik sayısı, tek tık Commit SHA kopyalama, Actions CI durumu, güvenli `Fetch` / `Pull (ff-only)`, `+ PR Aç` ve Windows Credential Manager PAT ile 2 adımlı `Merge → Onayla?`.

---

## Ekran Görüntüleri

<table>
  <tr>
    <td align="center" width="50%">
      <img src="docs/images/island-expanded-media.jpg" alt="Genişletilmiş Medya Paneli" /><br />
      <sub><strong>Medya Paneli</strong> — kapak tonlaması, sarma çubuğu &amp; sözler</sub>
    </td>
    <td align="center" width="50%">
      <img src="docs/images/island-idle.jpg" alt="Akıllı Boşta Şerit" /><br />
      <sub><strong>Akıllı Boşta Şerit</strong> — saat, tarih &amp; hava durumu</sub>
    </td>
  </tr>
  <tr>
    <td align="center">
      <img src="docs/images/island-split.jpg" alt="Split Island" /><br />
      <sub><strong>Split Island</strong> — medya + Dosya Rafı / Odak yan yana</sub>
    </td>
    <td align="center">
      <img src="docs/images/island-expanded-system.jpg" alt="Sistem ve Denetim" /><br />
      <sub><strong>Sistem &amp; Denetim</strong> — ses, mikrofon, pil &amp; çıkış</sub>
    </td>
  </tr>
  <tr>
    <td align="center">
      <img src="docs/images/island-expanded-shelf.jpg" alt="Dosya Rafı" /><br />
      <sub><strong>Dosya Rafı</strong> — sabitleme, Quick Look, OCR &amp; ZIP</sub>
    </td>
    <td align="center">
      <img src="docs/images/island-expanded-dev.jpg" alt="Git ve GitHub Çalışma Alanı" /><br />
      <sub><strong>Geliştirici Paneli</strong> — branch, SHA, Actions CI &amp; PR</sub>
    </td>
  </tr>
</table>

---

## Hızlı Kurulum

### Seçenek 1: Taşınabilir İndirme (Önerilen)
İki dosya da **%100 bağımsızdır** (.NET 9 ve Windows App SDK çalışma zamanlarını içinde taşır — ek kurulum gerekmez):
- **Daha küçük indirme (`~93 MB`):** [`Pulse-win-x64.zip`](https://github.com/sandrotonal/pulse/releases/latest/download/Pulse-win-x64.zip) dosyasını indirip klasöre çıkarın ve `Pulse.exe`'yi çalıştırın.
- **En basit tek dosya (`~239 MB`):** [`Pulse.exe`](https://github.com/sandrotonal/pulse/releases/latest/download/Pulse.exe) dosyasını doğrudan indirip çalıştırın — zip açmanız gerekmez.

Uygulamayı kalıcı bir klasöre (ör. `%LOCALAPPDATA%\Programs\Pulse\`) taşıyıp çalıştırın. Dil değiştirmek için Ayarlar sağ üstündeki **`TR | EN`** küre düğmesini veya **Sistem → Dil / Language** ayarını kullanın.

### Seçenek 2: Scoop Manifest
```powershell
scoop install https://raw.githubusercontent.com/sandrotonal/pulse/main/packaging/scoop/pulse.json
```

### Kontroller & Kısayollar
| Eylem | Sonuç |
| :--- | :--- |
| **Kapsüle Tıkla** | Paneli aç / kapat |
| **Fare Tekerleği** | Sayfalar arası geçiş (Medya, Odak, Sistem, Raf, Geliştirici) |
| **`Win + Alt + I`** | Adayı gizle / göster |
| **`Win + Shift + F`** | Odak sayacını başlat / duraklat |
| **Albüm Kapağına Tıkla** | Çalan medya uygulamasını öne getir |
| **Tepsi / Sağ Tık** | Ayarlar, DND, Başlangıç, Gizle / Çıkış |

---

## Bilinen Kısıtlar

- **Windows SmartScreen Uyarısı:** Pulse imzasız açık kaynak bir topluluk derlemesidir. İlk çalıştırmada **Daha fazla bilgi → Yine de çalıştır** seçin. Her sürüm sayfasında SHA-256 doğrulama özetleri paylaşılır.
- **Özel (Exclusive) Tam Ekran Oyunlar:** Kenarlıksız tam ekranda ve çoğu oyunda otomatik gizleme sorunsuz çalışır; bazı özel D3D overlay modları Windows DWM sınırlarına tabidir.
- **Eski Windows 10 Sürümleri:** `10.0.17763.0+` hedeflenir; en iyi Liquid Glass ve başlık çubuğu görünümü **Windows 11** üzerindedir.
- **Tek Dosya Boyutu:** Self-contained paket .NET 9 ve Windows App SDK çalışma zamanlarını içerdiği için `~239 MB` `.exe` (`~93 MB` `.zip`).

---

## Kaynaktan Derleme

Gereksinimler: **Windows 10/11 (x64)** ve **[.NET 9.0 SDK](https://dotnet.microsoft.com/download/dotnet/9.0)**.

```powershell
git clone https://github.com/sandrotonal/pulse.git
cd pulse

dotnet build Pulse.sln -c Release
dotnet test tests\Pulse.Tests\Pulse.Tests.csproj -c Release --no-build
dotnet run --project src/Pulse/Pulse.csproj

dotnet publish src/Pulse/Pulse.csproj -c Release -r win-x64 -o ./publish
```

---

## Geliştirici & Bağlantılar

[Ömer Özbay](https://gucluyumhe.dev) ([@sandrotonal](https://github.com/sandrotonal)) tarafından geliştirilmiştir.

- **Proje Vitrini:** [gucluyumhe.dev/projects/13](https://gucluyumhe.dev/projects/13)
- **Teknik Yazı (Medium):** [Building Pulse: Bringing a Liquid Glass Dynamic Island to Windows with GPU Composition Springs](https://medium.com/dispatch-magazine/building-pulse-bringing-a-liquid-glass-dynamic-island-to-windows-with-gpu-composition-spring-c251b15c9f72)

## Lisans

MIT Lisansı ile dağıtılmaktadır. Ayrıntılar için `LICENSE` dosyasına bakın.
