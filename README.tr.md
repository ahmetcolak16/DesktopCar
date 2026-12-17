# DesktopCar (Türkçe Özet)

[![Lisans: MIT](https://img.shields.io/badge/License-MIT-green.svg)](LICENSE)
[![English README](https://img.shields.io/badge/README-English-blue)](README.md)

![DesktopCar Portföy Önizlemesi](docs/images/preview-banner.png)

> **Görsel Notu:** Yukarıdaki masaüstü sahnesi, uygulamada yer alan gerçek araç görselleri, duygu baloncukları ve şarj ikonları kullanılarak sentetik bir masaüstü arka planı üzerinde oluşturulmuş bir **varlık kompozisyon mockup'ıdır**; canlı işletim sistemi ekran görüntüsü değildir.

---

## Proje Özeti

**DesktopCar**, **C#**, **.NET 10** ve **Windows Forms** kullanılarak sıfır üçüncü taraf çalışma zamanı (runtime) bağımlılığıyla geliştirilmiş deterministik bir Windows masaüstü aracı simülasyonudur. **Misket** ve **Kıvılcım** adlı iki özgün 3B render araç masaüstünde otonom biçimde dolaşır, fare hareketlerine tepki verir, açık pencere engellerinden kaçınır, yakıt/şarj döngüsünü yönetir, çoklu monitörler arasında geçiş yapar, 32×32 pixel art duygu baloncuklarıyla ruh halini gösterir ve Python ile sentezlenmiş özgün retro ses efektleri çalar.

Mimari olarak platformdan bağımsız simülasyon çekirdeği (`DesktopCar.Core`, `net10.0`) ile Windows arayüz ve Win32 katmanı (`DesktopCar.Spike`, `net10.0-windows` x64) kesin çizgilerle ayrılmıştır.

---

## Öne Çıkan Özellikler

- **Değiştirilebilir İki Özgün Araç:** Sağ tık menüsü (`Car -> Misket / Kıvılcım`) ile çalışma zamanında araç değiştirilebilir; seçim yerel ayarlarda saklanır.
- **Deterministik Davranış ve Durum Makinesi:** Sabit `16 ms` zaman adımlı, kural tabanlı davranış sistemi (makine öğrenmesi içermez): 3 davranış modu (`Calm`, `Playful`, `Shy`), 5 kişilik profili (`Aloof`, `Balanced`, `Playful`, `Clingy`, `Curious`) ve 4 seviyeli merkezi sahiplik hiyerarşisi (`Charging > UserCommand > AutomaticPanic > Autonomous`).
- **Yakıt ve Şarj Döngüsü:** Kritik yakıt (`<= %10`) durumunda hareket komutları kilitlenir, araç şarj konumuna gider ve `%95` seviyesine kadar 7 aşamalı şarj göstergesiyle şarj olur.
- **Çoklu Monitör Rota Planlaması:** `WorkAreaNavigator`, negatif koordinatlar, farklı çözünürlükler, görev çubuğu boşlukları (`<= 120 px`) ve L şeklindeki ölü bölgelerde BFS tabanlı köprü koridorları kurar.
- **Engelden Kaçınma ve Mor Kenar Düzeltmesi:** Win32 `EnumWindows` / `DwmGetWindowAttribute` ile açık pencereler algılanır; `SpriteCarPack.PrepareColorKeyPixels` ikili alfa eşiklemesiyle WinForms `TransparencyKey` mor kenar bozulmalarını önler.
- **Özgün Görsel ve Ses Varlıkları:** 96 araç görseli (48 Misket + 48 Kıvılcım), 32 özgün 32×32 pixel art duygu baloncuğu, proje sahibi tarafından elle çizilmiş 7 şarj göstergesi ve 4 özgün sentezlenmiş Retro WAV ses efekti.

---

## Derleme ve Test

Gereksinimler: Windows 10/11 (x64) ve [.NET 10 SDK](https://dotnet.microsoft.com/).

```powershell
dotnet restore DesktopCar.slnx
dotnet build DesktopCar.slnx -c Release
dotnet test DesktopCar.slnx -c Release
dotnet run --project src/DesktopCar.Spike/DesktopCar.Spike.csproj -c Release
```

### Doğrulanmış Kalite ve Performans Metrikleri

- **Otomatik Testler:** Arka arkaya 3 Release çalıştırmasında **253 / 253 başarılı** (`165` Core + `88` Spike, `0` başarısız, `0` atlanan).
- **.NET Analizörleri (`latest-recommended`):** **0 uyarı, 0 hata**.
- **Kod Kapsamı (Debug, tekilleştirilmiş):**
  - `DesktopCar.Core`: **%94,03 satır** (`3.669 / 3.902`), **%86,78 dal** (`1.425 / 1.642`)
  - `DesktopCar.Spike`: **%81,72 satır** (`1.533 / 1.876`), **%69,65 dal** (`475 / 682`)
  - Birleşik: **%90,03 satır** (`5.202 / 5.778`), **%81,76 dal** (`1.900 / 2.324`)
- **Performans (100.000 adım, Release, tohum `42`):**
  - Simüle edilen `PetForm` kare erişim deseni: Ortalama **`140,39 ms`** (`1,404 µs/kare`, P95 `2,600 µs/kare`), bellek tahsisi **`14,77 MB`** (`147,67 B/kare`, öncesine göre **-%92,13**), Gen0 GC `29,0 -> 2,0` (**-%93,10**).
  - Varlık ve ses başlangıç yüklemesi (Release x64): Soğuk `1.716,08 ms` (çalışma kümesi `45,22 MB`), sıcak ortalama **`142,21 ms`**.

---

## Gizlilik

- **Sıfır Ağ Trafiği:** Uygulama hiçbir dış sunucuya bağlanmaz, telemetri veya analitik toplamaz.
- **Fare ve Pencere Verileri:** `Cursor.Position` yalnızca anlık tepki hesapları için bellekte okunur. `EnumWindows` yalnızca görünür pencere dikdörtgenlerini ve Win32 sınıf adlarını (`GetClassNameW`) okur; pencere başlıkları (`GetWindowText`), ekran içeriği, pano veya tuş vuruşları **okunmaz**.
- **Yerel Saklama:** Ayarlar `%LOCALAPPDATA%\DesktopCar\settings.json` dosyasında, dönen günlük dosyaları (2 MB sınır, 2048 kuyruk) `%LOCALAPPDATA%\DesktopCar\logs\` klasöründe yerel olarak saklanır.

---

## Ek Dokümantasyon

- [README.md](README.md) — Kapsamlı İngilizce ana dokümantasyon
- [docs/architecture.md](docs/architecture.md) — Katmanlı mimari, Mermaid diyagramları ve bileşen tasarımı
- [docs/testing.md](docs/testing.md) — Test stratejisi, altın iz (GoldenTrace) ve kapsam metrikleri
- [docs/performance.md](docs/performance.md) — Benchmark metodolojisi ve ölçüm sınırları
- [docs/asset-generation.md](docs/asset-generation.md) — 3B araç, pixel art baloncuk ve ses sentez üretim boru hatları
- [docs/known-limitations.md](docs/known-limitations.md) — Bilinen sınırlamalar ve canlı doğrulama notları
- [ASSET_PROVENANCE.md](ASSET_PROVENANCE.md) & [THIRD_PARTY_NOTICES.md](THIRD_PARTY_NOTICES.md) — Varlık kaynak doğrulaması ve telif/lisans bildirimleri

---

## Lisans

DesktopCar kaynak kodları **MIT Lisansı** altında yayımlanmaktadır (`Copyright (c) 2026 Ahmet Çolak`) — ayrıntılar için [LICENSE](LICENSE) dosyasına bakın.

- **Medya Varlıkları:** Proje sahibinin elle çizdiği 7 şarj göstergesi ve yapay zekâ destekli üretim boru hatlarıyla oluşturulan proje medya varlıkları (Misket ve Kıvılcım 3B/render görselleri, 32×32 duygu baloncukları ve Retro WAV ses efektleri), **yalnızca proje sahibinin sahip olduğu ve lisanslamaya yetkili olduğu haklar kapsamında** MIT Lisansına dahildir. Yapay zekâ destekli çıktılar üzerinde doğrulanmamış telif sahipliği iddiasında bulunulmaz.
- **Üçüncü Taraf ve Çalışma Zamanı Bileşenleri:** Test projelerinde kullanılan NuGet paketleri ve self-contained Windows dağıtım paketinde yer alan `.NET 10` çalışma zamanı bileşenleri kendi üst lisanslarına tabidir. Ayrıntılar için [THIRD_PARTY_NOTICES.md](THIRD_PARTY_NOTICES.md) ve [ASSET_PROVENANCE.md](ASSET_PROVENANCE.md) dosyalarına bakın.
