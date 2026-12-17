# DesktopCar — Türkçe Dokümantasyon

[![Lisans: MIT](https://img.shields.io/badge/License-MIT-green.svg)](LICENSE)
[![English README](https://img.shields.io/badge/README-English-blue)](README.md)
[![.NET CI](https://github.com/ahmetcolak16/DesktopCar/actions/workflows/dotnet-ci.yml/badge.svg)](https://github.com/ahmetcolak16/DesktopCar/actions/workflows/dotnet-ci.yml)
[![Release](https://img.shields.io/github/v/release/ahmetcolak16/DesktopCar)](https://github.com/ahmetcolak16/DesktopCar/releases/latest)

![DesktopCar Portföy Önizlemesi](docs/images/preview-banner.png)

> **Görsel Notu:** Yukarıdaki masaüstü sahnesi, uygulamada kullanılan gerçek araç görselleri, duygu baloncukları ve şarj göstergelerinin sentetik bir masaüstü arka planı üzerinde birleştirilmesiyle oluşturulmuş bir görsel kompozisyondur. Canlı işletim sistemi ekran görüntüsü değildir.

---

## Proje Özeti

**DesktopCar**, **C#**, **.NET 10** ve **Windows Forms** kullanılarak, üçüncü taraf çalışma zamanı bağımlılığı olmadan geliştirilmiş deterministik bir Windows masaüstü araç simülasyonudur.

**Misket** ve **Kıvılcım** adlı iki özgün 3B render araç; masaüstünde otonom biçimde dolaşır, fare hareketlerine tepki verir, açık pencere engellerinden kaçınır, yakıt ve şarj döngüsünü yönetir, monitörler arasında geçiş yapar, duygu baloncuklarıyla ruh hâlini gösterir ve özgün retro ses efektleri çalar.

Mimari olarak platformdan bağımsız simülasyon çekirdeği (`DesktopCar.Core`, `net10.0`) ile Windows arayüzü ve Win32 katmanı (`DesktopCar.Spike`, `net10.0-windows` x64) birbirinden ayrılmıştır.

---

## İndirme ve Kurulum

Uygulamayı kullanmak için kaynak kodunu derlemeniz gerekmez.

**[DesktopCar'ın en güncel sürümünü indirin](https://github.com/ahmetcolak16/DesktopCar/releases/latest)**

| Dağıtım paketi | Gereksinimler |
|---|---|
| Windows x64 | .NET 10 Desktop Runtime |
| Windows x64 Standalone | Ek çalışma zamanı kurulumu gerekmez |

Her iki paket de Windows 10/11 x64 sistemleri için hazırlanmıştır.

1. Tercih ettiğiniz ZIP paketini indirin.
2. ZIP dosyasının tamamını bir klasöre çıkartın.
3. `DesktopCar.Spike.exe` dosyasını çalıştırın.
4. Araç üzerinde sağ tıklayarak uygulama ayarlarına erişin.

Bilgisayarınızda .NET 10 Desktop Runtime kurulu değilse **Standalone** paketi önerilir.

### Windows SmartScreen Bilgilendirmesi

> [!NOTE]
> DesktopCar şu anda dijital kod imzalama sertifikası olmadan dağıtılmaktadır. Windows SmartScreen, uygulama ilk kez çalıştırıldığında güvenlik uyarısı gösterebilir.

Uygulamayı yalnızca projenin resmi GitHub Releases sayfasından indirin.

İndirdiğiniz ZIP dosyasının bütünlüğünü, SHA-256 değerini GitHub Releases sayfasındaki ilgili dosyanın sağlama toplamıyla karşılaştırarak doğrulayabilirsiniz.

PowerShell üzerinden SHA-256 değerini hesaplamak için:

```powershell
Get-FileHash .\DesktopCar-Final-Windows-x64-Standalone.zip -Algorithm SHA256
```

Dosya bütünlüğünü doğruladıktan sonra uygulamaya güveniyorsanız **Ek bilgi → Yine de çalıştır** seçeneğini kullanabilirsiniz.

Windows Defender veya diğer güvenlik özelliklerini devre dışı bırakmanız gerekmez.

---

## Öne Çıkan Özellikler

- **Değiştirilebilir İki Özgün Araç:** Sağ tık menüsü (`Car → Misket / Kıvılcım`) üzerinden çalışma zamanında araç değiştirilebilir. Araç seçimi yerel ayarlarda saklanır.

- **Deterministik Davranış ve Durum Makinesi:** Sabit `16 ms` zaman adımlı, kural tabanlı davranış sistemi. Makine öğrenmesi içermez. Üç davranış modu (`Calm`, `Playful`, `Shy`), beş kişilik profili (`Aloof`, `Balanced`, `Playful`, `Clingy`, `Curious`) ve dört seviyeli merkezi komut önceliği hiyerarşisi (`Charging > UserCommand > AutomaticPanic > Autonomous`) içerir.

- **Yakıt ve Şarj Döngüsü:** Kritik yakıt seviyesinde (`≤ %10`) hareket komutları kilitlenir. Araç şarj konumuna gider ve `%95` seviyesine kadar yedi aşamalı şarj göstergesiyle şarj olur.

- **Çoklu Monitör Rota Planlaması:** `WorkAreaNavigator`, negatif koordinatlar, farklı çözünürlükler, görev çubuğu boşlukları (`≤ 120 px`) ve L şeklindeki ölü bölgelerde BFS tabanlı geçiş koridorları oluşturur.

- **Engelden Kaçınma:** Win32 `EnumWindows` ve `DwmGetWindowAttribute` fonksiyonlarıyla açık pencere engelleri algılanır.

- **Görsel Kenar Düzeltmesi:** `SpriteCarPack.PrepareColorKeyPixels`, ikili alfa eşiklemesiyle WinForms `TransparencyKey` kaynaklı mor kenar bozulmalarını önler.

- **Özgün Görsel ve Ses Varlıkları:** 96 araç görseli, 32 özgün 32×32 piksel sanat duygu baloncuğu, proje sahibi tarafından elle çizilmiş yedi şarj göstergesi ve Python ile sentezlenmiş dört özgün retro WAV ses efekti.

---

## Derleme ve Test

Kaynak kodundan derleme yapmak için aşağıdaki gereksinimler karşılanmalıdır:

- Windows 10/11 (x64)
- [.NET 10 SDK](https://dotnet.microsoft.com/)

```powershell
dotnet restore DesktopCar.slnx
dotnet build DesktopCar.slnx -c Release
dotnet test DesktopCar.slnx -c Release
dotnet run --project src/DesktopCar.Spike/DesktopCar.Spike.csproj -c Release
```

### Doğrulanmış Kalite Metrikleri

| Metrik | Sonuç |
|---|---:|
| Başarılı otomatik test | 253 / 253 |
| Core testleri | 165 / 165 |
| Spike testleri | 88 / 88 |
| Başarısız test | 0 |
| Atlanan test | 0 |
| .NET analizör uyarıları | 0 |
| Derleme hataları | 0 |
| GitHub Actions CI | Başarılı |

Otomatik test sonuçları, arka arkaya gerçekleştirilen üç yerel Release çalıştırmasına dayanmaktadır. GitHub Actions CI çalıştırması da başarıyla tamamlanmıştır.

### Kod Kapsamı

Debug yapılandırmasında elde edilen tekilleştirilmiş kapsam sonuçları:

| Bileşen | Satır kapsamı | Dal kapsamı |
|---|---:|---:|
| DesktopCar.Core | %94,03 | %86,78 |
| DesktopCar.Spike | %81,72 | %69,65 |
| **Birleşik** | **%90,03** | **%81,76** |

### Performans Metrikleri

100.000 adımlı Release benchmark çalıştırması, rastgele sayı üretim tohumu: `42`.

| Metrik | Sonuç |
|---|---:|
| Simüle edilen kare erişim süresi | 140,39 ms |
| Ortalama kare erişim süresi | 1,404 µs |
| P95 kare erişim süresi | 2,600 µs |
| Toplam bellek tahsisi | 14,77 MB |
| Kare başına bellek tahsisi | 147,67 B |
| Bellek tahsisindeki azalma | %92,13 |
| Gen0 GC azalması | %93,10 |
| Soğuk varlık ve ses yüklemesi | 1.716,08 ms |
| Sıcak yükleme ortalaması | 142,21 ms |
| Soğuk yükleme çalışma kümesi | 45,22 MB |

> Bu ölçümler kontrollü benchmark ortamında elde edilmiştir. Canlı masaüstü FPS, CPU kullanımı veya uzun süreli bellek tüketimi ölçümleri olarak değerlendirilmemelidir.

Ölçüm metodolojisi ve ayrıntılı sonuçlar için [docs/performance.md](docs/performance.md) dosyasına bakın.

---

## Gizlilik

- **Sıfır Ağ Trafiği:** Uygulama hiçbir dış sunucuya bağlanmaz, telemetri veya analitik verisi toplamaz.

- **Fare ve Pencere Verileri:** `Cursor.Position` yalnızca anlık tepki hesapları için bellekte okunur. `EnumWindows` yalnızca görünür pencere dikdörtgenlerini ve Win32 sınıf adlarını (`GetClassNameW`) okur. Pencere başlıkları (`GetWindowText`), ekran içeriği, pano veya tuş vuruşları okunmaz.

- **Yerel Saklama:** Uygulama ayarları `%LOCALAPPDATA%\DesktopCar\settings.json` dosyasında saklanır. Günlük dosyaları, 2 MB dosya sınırı ve 2048 öğelik kuyruk kapasitesiyle `%LOCALAPPDATA%\DesktopCar\logs\` klasöründe yerel olarak tutulur.

---

## Bilinen Sınırlamalar ve Gelecek Geliştirmeler

DesktopCar'ın ilk kararlı sürümü yayımlanmıştır. Gelecek sürümlerde aşağıdaki konular üzerinde çalışılması planlanmaktadır:

- Yakıt seviyesinin ve şarj durumunun uygulama oturumları arasında saklanması.
- Farklı DPI ölçeklerine sahip fiziksel çoklu monitör sistemlerinde kapsamlı doğrulama.
- Uzun süreli CPU ve bellek kararlılığı testleri.

Mevcut sınırlamalar için [docs/known-limitations.md](docs/known-limitations.md), planlanan geliştirmeler için [GitHub Issues](https://github.com/ahmetcolak16/DesktopCar/issues) sayfasına bakın.

---

## Ek Dokümantasyon

| Doküman | İçerik |
|---|---|
| [README.md](README.md) | Kapsamlı İngilizce ana dokümantasyon |
| [Mimari](docs/architecture.md) | Katmanlı mimari, Mermaid diyagramları ve bileşen tasarımı |
| [Testler](docs/testing.md) | Test stratejisi, GoldenTrace ve kapsam metrikleri |
| [Performans](docs/performance.md) | Benchmark metodolojisi ve ölçüm sınırları |
| [Varlık Üretimi](docs/asset-generation.md) | 3B araç, piksel sanat baloncuk ve ses üretim süreçleri |
| [Bilinen Sınırlamalar](docs/known-limitations.md) | Mevcut sınırlamalar ve canlı doğrulama notları |
| [Varlık Kaynakları](ASSET_PROVENANCE.md) | Medya varlıklarının üretim ve kaynak bilgileri |
| [Üçüncü Taraf Bildirimleri](THIRD_PARTY_NOTICES.md) | Telif ve lisans bildirimleri |
| [Değişiklik Geçmişi](CHANGELOG.md) | Sürüm değişiklikleri |
| [Katkıda Bulunma](CONTRIBUTING.md) | Projeye katkı sağlama rehberi |

---

## Lisans

DesktopCar kaynak kodları **MIT Lisansı** altında yayımlanmaktadır.

`Copyright (c) 2026 Ahmet Çolak`

Ayrıntılar için [LICENSE](LICENSE) dosyasına bakın.

- **Medya Varlıkları:** Proje sahibinin elle çizdiği yedi şarj göstergesi ve yapay zekâ destekli üretim süreçleriyle oluşturulan proje medya varlıkları (Misket ve Kıvılcım 3B/render görselleri, 32×32 duygu baloncukları ve retro WAV ses efektleri), yalnızca proje sahibinin sahip olduğu ve lisanslamaya yetkili olduğu haklar kapsamında MIT Lisansına dahildir. Yapay zekâ destekli çıktılar üzerinde doğrulanmamış telif sahipliği iddiasında bulunulmaz.

- **Üçüncü Taraf ve Çalışma Zamanı Bileşenleri:** Test projelerinde kullanılan NuGet paketleri ve self-contained Windows dağıtım paketinde yer alan `.NET 10` çalışma zamanı bileşenleri kendi lisanslarına tabidir. Ayrıntılar için [THIRD_PARTY_NOTICES.md](THIRD_PARTY_NOTICES.md) ve [ASSET_PROVENANCE.md](ASSET_PROVENANCE.md) dosyalarına bakın.
