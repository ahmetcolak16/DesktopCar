# Eski davranış kaydı

`legacy-seed42.json`, ayrıştırma öncesi `PetForm.cs` içindeki mantığın başsız tek sınıflı referansından alınmıştır. Platform erişimleri kontrollü saat, imleç, ekran ve boş engel sağlayıcısıyla değiştirilmiş; hareket formülleri, katsayılar, komut sınıfları ve geçiş sırası korunmuştur.

Kaynak SHA-256: `BB7EB848EDBCA077E16B79C922DEEDDC2F8E25AE3828DDA49219B123A4A0C539`.

Rastgelelik seed'i 42, ilk saat 2026-01-01 00:00:00 UTC, güncelleme aralığı 16 ms, ekran 1920×1040, araba 96×96. `GoldenTraceTests` içindeki senaryo kayıtla aynı girdileri yeniden oynatır. Kaydı yeni uygulama çıktısıyla otomatik yenilemeyin; uyumluluk referansı olarak tutun.

## Zaman modeli geçişi

Fixture değişmeden tutulur. Yeni replayer eski `BubbleEndsAtUtc` değerini 2026-01-01 UTC başlangıcı ve ilgili frame'in `(frame + 1) × 16 ms` zamanı üzerinden `BubbleRemaining` değerine dönüştürür. Diğer snapshot alanları doğrudan karşılaştırılır. Komutlar, ilgili 16 ms adımın başında uygulanır.

## Merkezi öncelik geçişi

Fixture değişmedi. Onaylanan sol tıklama politikası nedeniyle replayer artık ilk 1900 adımı (0–1899) karşılaştırır. Yeni `BehaviorOwner` ve `CanAcceptMovementCommands` alanları eski kayıtta bulunmadığından eski alanlar karşılaştırılır; yeni alanlar öncelik testlerinde doğrulanır. 1900 ve sonrası yeni davranış kurallarıyla test edilir; eski kayıt bu çıktıyla değiştirilmez.

## Açı normalizasyonu düzeltmesi (`BUG-002` — 2026-11-25)

`legacy-seed42.json` değişmeden korunmuştur. `SimulationMath.ShortestAngleDelta` ve `LerpAngle` fonksiyonlarındaki negatif C# `%` modülo hatası giderildikten sonra kare `0..360` birebir aynıdır. Kare `361` ve sonrasında eski hatalı formül `VisualHeading`'i ters yönde `360°` katları kadar geri sıçratırken (ör. kare 700: `220.675°`, kare 1700: `-683.985°`), düzeltilmiş formül gerçek yöne sürekli bağlı kalır (kare 700: `940.675°`, kare 1700: `36.015°`). Tüm konum, hız, hedef, `Heading`, yakıt, durum, ruh hâli ve komut alanları tüm `0..1899` boyunca birebir aynı kalır. Düzeltilmiş tam referans `normalized-angle-seed42.json` dosyasında ayrıca saklanır ve `NormalizedAngleGoldenSequenceIsPreserved` testiyle doğrulanır.
