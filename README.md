# Khub

Windows 10/11 için temizlik, sistem bilgisi, makro ve auto clicker programı. Türkçe ve İngilizce.

## Özellikler

- **Temizlik:** geçici dosyalar, tarayıcı önbellekleri, hata raporları, geri dönüşüm kutusu. Her grubun boyutunu gösterir, dosyaları tek tek seçebilirsin.
- **Büyük dosyalar:** seçtiğin konumdaki en büyük dosyaları bulur ve geri dönüşüm kutusuna taşır.
- **Uygulamalar:** kurulu program, oyun ve mağaza uygulamalarını boyutlarıyla listeler ve kaldırır.
- **Sistem bilgisi:** işlemci, ekran kartı, bellek, anakart, ağ, canlı kullanım.
- **Disk sağlığı:** durum, sıcaklık, kalan ömür, çalışma süresi, hata sayıları (ayrıntılar yönetici izni ister).
- **Makro:** fare ve klavyeyi kaydeder; tekrar sayısı, hız (0.1x–10x) ve bekleme süresi ayarlanır.
- **Auto clicker:** istediğin fare ya da klavye tuşu, 500 CPS'ye kadar, sabit nokta, tıklama sınırı, basılı tut kipi.

![Makro](docs/makro.png)
![Auto clicker](docs/auto-clicker.png)

## Kısayollar

| Tuş | İş |
| --- | --- |
| F6 | Auto clicker başlat / durdur |
| F8 | Makroyu oynat / durdur |
| F9 | Kaydı başlat / durdur |

Hepsi program içinden değiştirilebilir.

## Bilinmesi gerekenler

- Temizlik sayfasında silinen dosyalar geri alınamaz. Büyük dosyalar sayfası geri dönüşüm kutusunu kullanır.
- Program imzalı değil; Windows SmartScreen ilk açılışta uyarabilir.
- Yönetici olarak çalışan bir pencerede makro ve auto clicker kullanmak için Khub'ı da yönetici olarak aç.
- Bazı çevrimiçi oyunlar makro ve auto clicker kullanımını yasaklar.

## Derleme

```powershell
powershell -ExecutionPolicy Bypass -File build.ps1
powershell -ExecutionPolicy Bypass -File test.ps1
```

.NET Framework 4.8 (Windows 11'de hazır gelir) ve setup için [Inno Setup 6](https://jrsoftware.org/isinfo.php) gerekir. Çıktılar `dist` klasörüne yazılır. `test.ps1` fareyi ve klavyeyi birkaç saniye kullanır.
