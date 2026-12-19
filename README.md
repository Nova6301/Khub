# Khub

Windows 10/11 için temizlik, sistem bilgisi, makro ve auto clicker programı. Türkçe ve İngilizce.

## Özellikler

- **Temizlik:** geçici dosyalar, tarayıcı önbellekleri, hata raporları, geri dönüşüm kutusu. Her grubun boyutunu gösterir, dosyaları tek tek seçebilirsin.
- **Hızlandırıcı:** uygulama başına CPU, RAM ve GPU kullanımını gösterir, gereksizleri kapatır, açılışta başlayanları yönetir.
- **Yer kullanımı:** diski klasör klasör gezip neyin ne kadar yer kapladığını gösterir ve siler; sistem klasörleri korunur.
- **Büyük dosyalar:** seçtiğin konumdaki en büyük dosyaları bulur ve geri dönüşüm kutusuna taşır.
- **Uygulamalar:** program, oyun ve mağaza uygulamalarını simgesi, konumu, diski ve boyutuyla listeler ve kaldırır.
- **Sistem bilgisi:** üstte özet, altta donanım, sürücü, hizmet ve güncelleme ayrıntıları; içinde arama yapılır.
- **Disk sağlığı:** SMART verisinden hesaplanan sağlık yüzdesi, sıcaklık, bozuk sektörler, aşınma (SATA diskler yönetici izni ister).
- **Sürücüler:** Windows Update kataloğunda yeni sürücü arar ve yükler, kurulu sürücülerin yaşını gösterir.
- **Ses:** sesi aynı anda birden fazla çıkışa verir (örneğin iki kulaklık ya da kulaklık ve hoparlör), her biri için ses ve gecikme ayarlanır; %500'e kadar yükseltir. Yükseltme için boşta bir ses çıkışı gerekir (monitör ya da sanal aygıt).
- **Makro:** fare ve klavyeyi kaydeder; tekrar sayısı, hız (0.1x–10x) ve bekleme süresi ayarlanır.
- **Auto clicker:** istediğin fare ya da klavye tuşu, 500 CPS'ye kadar, sabit nokta, tıklama sınırı, basılı tut kipi.
- **Güncelleme:** yeni sürüm çıkınca program içinde bildirir, tek tıkla kurar.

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
- Khub açılışta ve 6 saatte bir GitHub'dan son sürümü sorar; başka hiçbir veri göndermez.
- Raporu kopyala seçeneği IP, MAC ve seri numaralarını da içerir; paylaşmadan önce kontrol et.
- Yönetici olarak çalışan bir pencerede makro ve auto clicker kullanmak için Khub'ı da yönetici olarak aç.
- Bazı çevrimiçi oyunlar makro ve auto clicker kullanımını yasaklar.

## Derleme

```powershell
powershell -ExecutionPolicy Bypass -File build.ps1
powershell -ExecutionPolicy Bypass -File test.ps1
```

.NET Framework 4.8 (Windows 11'de hazır gelir) ve setup için [Inno Setup 6](https://jrsoftware.org/isinfo.php) gerekir. Çıktılar `dist` klasörüne yazılır. `test.ps1` arka planda çalışır; `-Full` eklenirse fare, klavye ve ses çıkışını da birkaç saniye kullanır.
