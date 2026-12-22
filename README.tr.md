<div align="center">

# Pulse

**Dil:** [English](README.md) | Türkçe

**Windows 11 için Akıcı, Apple iOS Dynamic Island & Medya Kontrol Merkezi**

[![NET 9](https://img.shields.io/badge/.NET-9.0-512BD4?style=for-the-badge&logo=dotnet)](https://dotnet.microsoft.com/)
[![WinUI 3](https://img.shields.io/badge/WinUI-3.0-0078D4?style=for-the-badge&logo=windows11)](https://learn.microsoft.com/en-us/windows/apps/winui/winui3/)
[![Windows App SDK](https://img.shields.io/badge/WindowsAppSDK-2.5.1-0078D4?style=for-the-badge)](https://github.com/microsoft/windowsappsdk)
[![Tests](https://img.shields.io/badge/Tests-439%20Passing-30D158?style=for-the-badge)](tests/Pulse.Tests)
[![License](https://img.shields.io/badge/License-MIT-green?style=for-the-badge)](LICENSE)

*Pulse, Windows 11'e GPU hızlandırmalı Liquid Glass Dynamic Island deneyimi getirir — yerel sistem medya kontrolü, senkronize şarkı sözleri, albüm kapağına duyarlı buzlu cam efekti, otomatik Rahatsız Etmeyin destekli monokrom Pomodoro odak sayacı, tek tık Global Mikrofon Susturma sunan Sistem & Denetim paneli, NotchDrop tarzı pencereler arası Dosya Rafı (otomatik ekran görüntüsü yakalama, sabitleme, Hızlı Not, Quick Look ve çevrimdışı Windows OCR), isteğe bağlı **Git & GitHub Çalışma Alanı**, canlı sistem bildirimleri ve saat/tarih/hava durumu gösteren akıllı boşta şeridini tek bir yerel uygulamada birleştirir.*

---

<p>
  <img src="docs/images/island-expanded-media.jpg" width="520" alt="Pulse genişletilmiş medya kontrol paneli: Spotify oynatma, albüm kapağı, sarma çubuğu ve senkron şarkı sözleri" />
</p>
<p><em><strong>Genişletilmiş Medya Paneli:</strong> Albüm kapağına uyarlanan cam tonlaması, etkileşimli sürükle-bırak sarma çubuğu, <code>lrclib</code> üzerinden canlı senkronize şarkı sözleri, ±15 sn atlama/oynatma kontrolleri ve ses çıkış aygıtı değiştirici.</em></p>

<br />

<p>
  <img src="docs/images/island-idle.jpg" width="480" alt="Pulse boşta görünüm şeridi: canlı saat, tarih ve Liquid Glass efektli İstanbul hava durumu" />
</p>
<p><em><strong>Akıllı Boşta Şerit &amp; Liquid Glass:</strong> Medya çalınmadığında masaüstü arka planına uyarlanan buzlu cam kapsül içinde canlı saat, tarih ve Open-Meteo yerel hava durumu.</em></p>

<br />

<p>
  <img src="docs/images/island-split.jpg" width="480" alt="Pulse çift kapsül (Split Island): kompakt medya kapsülü ve aktif Dosya Rafı rozeti" />
</p>
<p><em><strong>Çift Kapsül (Split Island):</strong> Kompakt medya kapsülü ve ayrık Dosya Rafı / Odak Sayacı kapsülü yan yana, GPU kırpmalı akıcı köşelerle çalışır.</em></p>

<br />

<p>
  <img src="docs/images/island-expanded-system.jpg" width="480" alt="Pulse Sistem ve Denetim paneli: WASAPI ses kaydırıcısı, şarj göstergesi ve ses çıkış seçici" />
</p>
<p><em><strong>Sistem &amp; Denetim Paneli:</strong> Monokrom WASAPI ses düzeyi kaydırıcısı, tek tık Global Mikrofon Susturma, anlamsal pil/şarj göstergesi, aktif ses çıkış aygıtı seçici (<code>Kulaklık / Hoparlör</code>) ve canlı kulaklık durumu.</em></p>

<br />

<p>
  <img src="docs/images/island-expanded-shelf.jpg" width="480" alt="Pulse Dosya Rafı (Drop Shelf) paneli: sabitlenen öğeler, hepsini sürükle ve ZIP paketleme" />
</p>
<p><em><strong>Dosya Rafı (Drop Shelf):</strong> Dosyaları, ekran görüntülerini veya metin parçalarını doğrudan adaya sürükleyip bırakın — ya da <code>Win+Shift+S</code> ekran görüntüleri otomatik rafa düşsün. Sabitleme, Hızlı Not, Quick Look önizleme, çevrimdışı Windows OCR, <code>Hepsini Sürükle</code> ve tek tık ZIP paketleme içerir.</em></p>

<br />

<p>
  <img src="docs/images/island-expanded-dev.jpg" width="480" alt="Pulse Git ve GitHub Geliştirici Çalışma Alanı paneli: aktif branch, commit SHA, CI durumu ve Pull Request listesi" />
</p>
<p><em><strong>Geliştirici Çalışma Alanı (Git &amp; GitHub):</strong> İsteğe bağlı 5. panelde canlı branch ve değişiklik sayısı, tek tıkla kopyalanan Commit SHA, GitHub Actions CI durumu, güvenli <code>Fetch</code> / <code>Pull (ff-only)</code>, doğrudan <code>+ PR Aç</code> ve 2 adımlı <code>Merge → Onayla?</code> koruması.</em></p>

---

</div>

## Temel Özellikler

- **Sıfır Reflow GPU Composition Motoru**: `Microsoft.UI.Composition` sönümlü yay fiziği ile pürüzsüz durum geçişleri (Boşta, Kompakt, Hover, Genişlemiş, Split) ve farklı DPI ölçeklerinde keskin kenarlı `SetWindowRgn` yüzey kırpması.
- **Liquid Glass Buzlu Cam Motoru**: Adanın arkasındaki masaüstünü örnekleyip bulanıklaştıran (`LiquidGlassEngine` + `DesktopFrostService`), %0–100 saydamlık ve albüm kapağı tonlaması sunan cam yüzeyi.
- **Anında Çoklu Dil Desteği (Türkçe & İngilizce)**: Windows diline göre otomatik seçim (`Otomatik`: Türkçe Windows'ta Türkçe, diğer sistemlerde İngilizce) ve Ayarlar üzerinden yeniden başlatma olmadan Ada, Ayarlar, Tepsi menüsü, bildirimler ve tarih/hava biçiminde canlı dil değişimi.
- **Canlı Tema Geçişi (Koyu / Açık / Sistem)**: Uygulamayı kapatmadan Ada ve Ayarlar penceresinde anında tema değişimi.
- **Akıllı Boşta Şerit**: Medya çalmazken saat, tarih ve Open-Meteo yerel hava durumu (otomatik `ipwho.is` veya elle seçilen şehir).
- **Yerel Medya Oturumu Kontrolü (GSMTC)**: Spotify, Apple Music, YouTube, tarayıcılar ve VLC için dinamik kapak önbelleği, sürüklenebilir sarma çubuğu, ±15 sn atlama, `lrclib` senkronize şarkı sözleri ve ses çıkışı değiştirme.
- **Odak Sayacı (Pomodoro)**: 25/50 dk çalışma, 5/15 dk mola ve 1–180 dk özel süre seçenekleri, odak sırasında otomatik Rahatsız Etmeyin ve bitiş sesi.
- **Sistem & Denetim + Drop Shelf**: WASAPI ses/mikrofon kontrolü, pil/şarj takibi, pencereler arası sürükle-bırak dosya rafı, Quick Look, çevrimdışı `Windows.Media.Ocr` ve tek tık ZIP arşivleme.
- **Gerçek Sistem Bildirimleri & Tam Ekran Uyumu**: WhatsApp/Discord/Windows toast bildirimleri, Bluetooth cihaz uyarıları, indirme ve ekran görüntüsü kapsülleri; tam ekran oyunlarda otomatik gizlenme ve arka plan yoklamalarının duraklatılması.
- **Geliştirici Çalışma Alanı (Git & GitHub)**: Sıfır CPU yüküyle `.git` izleme, ETag önbellekli GitHub Actions CI & Pull Request takibi, Windows Credential Manager ile şifreli PAT saklama.
- **Birim Testli Mimari**: Platformdan ayrıştırılmış `Pulse.Core` mantığı, dil anahtarı eşitliği testleri ve **439 otomatik xUnit testi**.

---

## Kurulum (Son Kullanıcı)

.NET 9 SDK, Visual Studio veya ayrı bir Windows App SDK kurulumu gerekmez. Pulse, **%100 bağımsız (self-contained) tek dosya** olarak dağıtılır.

1. [GitHub Releases](https://github.com/sandrotonal/pulse/releases) sayfasına gidin.
2. En son sürümdeki **`Pulse.exe`** dosyasını indirin.
3. Kalıcı bir klasöre taşıyın (ör. `%LOCALAPPDATA%\Programs\Pulse\`) ve çalıştırın.
4. İlk açılışta Windows SmartScreen uyarısı çıkarsa **Daha fazla bilgi → Yine de çalıştır** seçeneğini kullanın.

---

## Kaynaktan Derleme (Geliştiriciler)

**Gereksinimler:** Windows 10/11 (Build 19041+, önerilen Windows 11 26100+) ve [.NET 9.0 SDK](https://dotnet.microsoft.com/download/dotnet/9.0).

```powershell
git clone https://github.com/sandrotonal/pulse.git
cd pulse

# Release derleme
dotnet build Pulse.sln -c Release

# Otomatik birim testleri (439 test)
dotnet test tests\Pulse.Tests\Pulse.Tests.csproj -c Release --no-build

# Geliştirme modunda çalıştır
dotnet run --project src/Pulse/Pulse.csproj

# Tek dosya self-contained yayın
dotnet publish src/Pulse/Pulse.csproj -c Release -r win-x64 -o ./publish
```

---

## Kontroller & Kısayollar

- **Fare Tekerleği**: Genişlemiş kart sayfaları arasında geçiş (Medya, Odak, Sistem & Denetim, Raf, Git & GitHub).
- **Kısayollar**: `Win+Alt+I` adayı gizler/gösterir; `Win+Shift+F` odak sayacını başlatır/duraklatır.
- **Albüm Kapağına Tıklama**: Çalan medya uygulamasını öne getirir.
- **Sağ Tık / Sistem Tepsisi**: Genişlet/Daralt, Ayarlar, Odak kısayolları, Rahatsız Etmeyin, Gizle/Çıkış.

---

## Lisans

MIT Lisansı ile dağıtılmaktadır. Ayrıntılar için `LICENSE` dosyasına bakın.
