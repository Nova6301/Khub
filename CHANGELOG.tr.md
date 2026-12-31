# Güncelleme notları

## 7.4.0

### Yeni
- **Rahatlat:** Hızlandırıcı'da ve Genel bakış'taki bellek kutusunda tek düğme. Açık programlarını kapatmadan belleği boşaltır: bekleyen programlar kullanmadıkları belleği geri verir
- Penceresi olmayan arka plan programları Windows'un tasarruf moduna geçer, açtığında normale döner. Araç takımları gibi küçük yardımcılar kapanır, gerekince yeniden açılır
- Kullandığın programa, oyunlara, kayıt programlarına ve ses çalan programlara dokunulmaz
- İstersen belleğin dörtte üçü dolunca kendisi çalışır. Kapalı gelir

## 7.3.1

### Değişen
- **Fare testi:** yeni ve gerçekçi bir fare modeli. Her tuş ayrı yanar, tekerlek seninkiyle birlikte döner

## 7.3.0

### Yeni
- Dayanıklılık testinde **Bütün parçalar:** işlemciyi, belleği, ekran kartını, ekran belleğini ve diski sırayla, sonra hepsini birden yükler ve sorunlu görünen parçayı söyler
- Bu test sırasında bilgisayar kapanırsa Khub bir sonraki açılışta hangi parçanın denendiğini söyler

### Düzeltilen
- **Sıcaklıklar** artık tek bir sürücü cevap vermeyince hep birlikte durmaz. Eski değer yeniymiş gibi gösterilmez, yük testi de bağlı olduğu sıcaklık okunamazsa durur
- **Ekran kartı testi:** masaüstüne ve Khub'ın penceresine öncelik verilir, böylece yavaş kartlarda da değerler akmaya devam eder
- **Disk sıcaklığı** Sistem bilgisi ve Disk sağlığı bölümlerinde aynıdır ve ikisinde de güncel kalır

## 7.2.2

### Düzeltilen
- **Kopya dosyalar** artık programlara ve yazılım projelerine ait dosyaları listelemez, Program Files dışında olsalar bile. Bir programın kendi klasöründeki dosya fazlalık değildir, yerine kısayol konursa program bozulabilir
- Daha önce böyle bir dosyanın yerine kısayol bıraktıysan Dosya bulucu'nun Kısayollar bölümü bunları seçili olarak en üstte gösterir, tek tuşla gerçek dosyaya çevirirsin
- **Geçici dosyalar:** geçici klasörden çalışan bir program açıkken klasörüne dokunulmaz
- **Büyük dosyalar:** seçtiğin dosya bir programa, oyuna ya da projeye aitse silmeden önce söyler

## 7.2.1

### Düzeltilen
- **USB kutusundaki diskler:** Disk sağlığı artık kutunun içindeki diskin gerçek adını ve sağlığını okur. Önceden yıpranmış bir disk için bile %100 kalan ömür yazabiliyordu
- **Toplam yazılan:** bazı SSD'lerde yanlış birimle hesaplanıyordu (birkaç TB yerine birkaç MB). Birimi bilinmeyen diskte artık yanlış sayı yerine hiç gösterilmez
- Sağlığı okunamayan diskte "Sağlıklı" yerine "Sağlık okunamadı" yazar

## 7.2.0

### Yeni
- **Sade kategorisi:** duvar kağıdına hiçbir şey çizmeyen, yalnızca simgelerin yerini değiştiren 21 düzen. Sütunlar, alt sıra, dört köşe, çerçeve, renk sırası, daire, kalp, piramit, merdiven ve dahası

## 7.1.0

### Yeni
- **Tasarım kütüphanesi:** Masaüstü düzenleyicide 56 hazır tasarım, büyük resimlerle ve türlerine göre. Birine tıkla, kendi masaüstünde gör, beğenirsen uygula
- **Kutusuz tasarımlar:** petek, yarış şeritleri, metro haritası, dev yazılı afiş, neon tabela, ahşap raflar ve kutup ışığı. Eğlencesine Windows 95 pencereleri, komut pencereleri ve bantlı not kağıtları
- Bu görünümler editörde de var, kendi kutularına uygulayabilirsin

### Değişen
- Cam tasarımlar kendi bölümünde, artık ilk sırada değiller

## 7.0.0

### Yeni
- **Masaüstü editörü:** masaüstünü gerçek boyutunda açıp elinle düzenle. Simgeleri sürükle, etraflarına kutu çiz, adını, rengini ve görünümünü seç, simgeleri sıra, blok ya da çember yap, her adımı geri al
- **Yeni tasarımlar:** cam paneller, ışıklı raflarda oyun vitrini, yan panel, neon çerçeveler, renkli karolar, rıhtım ve yörünge. Khub bunları duvar kağıdına çizer, arka planda bir şey çalışmaz
- **Kendi düzenlerin** kaydedilir ve listede seni bekler
- **Wallpaper Engine ile çalışır:** kutular hareketli duvar kağıdı ile simgelerin arasında durur, önizleme gerçek duvar kağıdını gösterir. Bunun için Khub arka planda açık kalır

### Değişen
- Masaüstü düzenleyicideki Geri al, kendi duvar kağıdını da geri getirir

## 6.9.1

### Değişen
- **Akıcı kaydırma:** sayfalar, listeler ve menü artık fare tekerleğiyle satır satır zıplamıyor, kayarak ilerliyor

## 6.9.0

### Yeni
- **Masaüstü düzenleyici:** masaüstüne bakıp en fazla sekiz düzen önerir ve bir şey değişmeden önce kendi duvar kağıdında, kendi simgelerinle gösterir. Duvar kağıdının sakin yerini bulur, programları ve oyunları gruplar, simgeleri renge göre dizer ve dahası. Geri al eski düzeni getirir. Birden çok ekranda hangisinin düzenleneceğini seçersin, istersen bütün simgeleri oraya toplarsın
- **Masaüstündeki dağınık dosyalar** tek tıkla türüne göre klasörlere girer, bu da geri alınabilir
- **Discord:** site ve Discord sunucumuz artık sağ altta iki simge

## 6.8.0

### Yeni
- **Windows durumu:** Sistem bilgisi'nde Windows'un etkin olup olmadığı, etkinliğin nereden geldiği ve ne zamana kadar geçerli olduğu
- **Sahte sunucu uyarısı:** bir araç Windows'u sahte bir lisans sunucusuna bağladıysa Khub bunu söyler ve kaydı tek tıkla siler. İkinci el bilgisayarlarda işe yarar
- **Anakarttaki anahtar:** üreticinin bilgisayara kaydettiği Windows anahtarını gösterir, format sonrası gerekirse diye

### Değişen
- **Güncelleme notları** Ayarlar'dan her sayfanın altına, "Önerini yaz"ın yanına taşındı

### Düzeltilen
- **Beyazlayan listeler:** Khub çalışırken Temizlik sayfasındaki ve Dosya bulucu'daki listeler bembeyaz ve okunmaz oluyordu

## 6.7.0

### Yeni
- **Kısayollar:** kopyaların yerine bırakılan her kısayol artık Dosya bulucu'da listeleniyor. Açtığı dosyayı ve hâlâ çalışıp çalışmadığını gösterir
- **Kısayolu onar:** taşıdığın ya da adını değiştirdiğin dosya bulunur ve kısayolları yeniden ona bağlanır
- **Gerçek dosyaya çevir:** kısayolun yerine tek tıkla dosyanın gerçek bir kopyası gelir
- **Dosyanın yanına not:** istersen asıl dosyanın yanına, kısayollarının yerini yazan bir .md dosyası konur. Kapalı gelir
- **Güncelleme notları:** her sürümde neyin değiştiği artık Ayarlar'dan okunabiliyor

### Değişen
- Khub, kısayolların açtığı bir dosyayı silmeden önce uyarır. Kopya silerken kısayolları kalan dosyaya kendisi bağlar

## 6.6.0

### Yeni
- **Klasöre göre kopyalar:** bir klasörü işaretleyip kopyalarını sil ya da orada tutup başka yerlerdeki aynılarını seç. Her klasör ne kadar yer açacağını ve aynı dosyaların nerede olduğunu gösterir. Tek tek seçmek hâlâ mümkün
- **Yerine kısayol bırak:** silinen her kopyanın yerine, kalan dosyayı açan bir kısayol konabilir
- **Bütün diskler** bir kerede taranabilir ve 1.000 yerine 20.000 kopya grubu gösterilir

### Değişen
- Steam'in oyun klasörlerindeki kopyalara dokunulmaz, çünkü oyunlar kendi dosyalarını ister
- Seçilenler arasında program dosyası varsa Khub uyarır

## 6.5.1

### Düzeltilen
- **Güncelleme seni Khub'sız bırakmaz:** yeni sürümün açılıp açılmadığı önce denenir. Antivirüs engellerse elindeki sürüm yerinde kalır ve Khub bunu söyler
- **Sürücüler:** Windows'un her zaman reddettiği paketler artık önerilmez, örneğin Intel'in 1968 tarihli, yalnızca ad taşıyan ve "Başarısız" ile biten sürücüleri. Windows kurulu sürücüyü tutarsa Khub bunu söyler ve yeniden önermez, gerçek bir hatada da nedenini gösterir
- **Sürücü taraması:** kısa sürede çok arama yapılınca Microsoft yanıt vermeyi kesiyor, Khub da bunu "güncel" sanıyordu. Artık bekleyip kendisi sürdürür, yanıt alamadığı aygıt kalırsa söyler

## 6.5.0

### Yeni
- **VRAM raporu:** tamircilerin NVIDIA kartlarda kullandığı MATS bellek testinin raporunu açar, her bellek kanalının hatalarını ve bozuk bitlerini, bunun neye işaret ettiğiyle gösterir. MATS'in kendisi Khub'ın içinde gelmez

## 6.4.0

### Yeni
- **Öneriler:** Khub'ın içinden, hesap açmadan öneri yaz ya da sorun bildir. Yalnızca yazdığın metin, Khub sürümü ve dilin gönderilir
- Her sayfanın altındaki satır Khub'ın beta olduğunu söyler ve siteye bağlantı verir

### Değişen
- **Menünün altı:** Ayarlar ve "Güncellemeleri denetle" artık sade, yazılı satırlar. Yönetici hakları satırı kalktı

## 6.3.1

### Yeni
- **Mikrofon testi:** hangi mikrofonun deneneceğini seç

### Değişen
- **PC kartı:** yeni, sade tasarım ve seviyenin yerini gösteren bir cetvel

### Düzeltilen
- **Fan kontrolü:** Khub kartı okurken Otomatik'e dönüş yok sayılabiliyor ve fan hızlı kalıyordu. Artık her zaman uygulanır, kontrol edilip yeniden denenir. Eski bir sürümün hızlı bıraktığı fan da ilk açılışta karta geri verilir
- **Üretici sayfasını aç,** Khub'ın tanımadığı üreticiler için artık arama sayfası açmaz, çünkü orada sahte sürücü siteleri çoğu zaman ilk sırada çıkar. Bilgisayar üreticisinin resmi sayfasını ya da Microsoft'un sürücü kataloğunu açar

## 6.3.0

### Yeni
- **Mouse testi:** tuşlarına bastıkça yanan, tekerleği seninkiyle dönen gerçekçi bir mouse, her tuş için çift tıklama hatasını gösteren bir kart ve canlı grafiği, ortalaması ve kararlılığıyla yenileme hızı
- **Klavye testi:** tuşlar çöker ve yanar, her tuş basışlarını sayar, arızalı tuş kırmızı olur. Avrupa ve Amerikan düzeni var
- **Kulaklık testi:** çizilmiş bir kulaklıkta sol, sağ ve iki taraf, ses ayarı ve mikrofonun canlı dalgası

### Değişen
- **Tam ekranda gösterge:** artık oyunun ekranında kalır. Khub tam ekran oyunu kenarlıksız tam ekrana geçirir, çünkü Windows öbür türün üstünde hiçbir şey göstermez. Bunu kapatabilir ya da öteki ekranı seçebilirsin

## 6.2.0

### Yeni
- **Tam ekranda gösterge:** oyun ekranı kendine alınca FPS göstergesi öteki ekranında da açılır. İstersen hep öteki ekranda tutabilirsin

## 6.1.1

### Düzeltilen
- **Birden çok çıkışa ses:** bilgisayar meşgulken artık takılmaz, asıl sese daha yakın başlar ve gecikme zamanla büyümez

## 6.1.0

### Yeni
- **Temalar:** Ayarlar'da küçük önizlemeleriyle Klasik mor, Klasik açık, Windows koyu, Windows açık, Kehribar ve Yeşil ışık arasından seç ya da Windows'a uy

### Değişen
- Başka bir tema seçmediysen Khub yeniden klasik mor görünümle açılır

## 6.0.1

### Düzeltilen
- **Genel bakışta grafikler geri geldi:** işlemci, bellek ve ekran kartı son dakikalarını yeniden gösterir, farenin altındaki değerle birlikte

## 6.0.0

### Yeni
- **Yeni görünüm:** Windows 11 tarzında düz yüzeyler, tek mavi ve ayar satırları, koyu ve açık. Mor geçişler, halkalar ve parlamalar kalktı
- **Yeni simge:** görev çubuğunda net kalan kesik bir K
- **Yapılacaklar listeli genel bakış:** eski sürücüler, sorunlar, dolmak üzere olan diskler ve gereksiz dosyalar, en önemlisi başta. Her birinin yanında ilgili sayfayı açan bir düğme var

## 5.4.1

### Değişen
- **Menüde Ekstralar:** 3B kasa, PC kartı, oyun raporları ve telefon paneli menünün sonunda, açana kadar katlı duran Ekstralar altında

### Düzeltilen
- **Sürücü güncellerken Khub kapanıyordu:** ekran kartının takılı olduğu PCI Express yuvasının sürücüleri kartı kısa süre yeniden başlatır, Khub da o sırada kartı okuyordu. Artık sürücü kurulurken ekran kartından hiçbir şey okunmaz ve bu yuva sürücüleri en sona kalır. Kart başka bir nedenle yeniden başlarsa Khub kapanmak yerine bağlantısını yeniden kurar

## 5.4.0

### Yeni
- **Ekran kartı fan kontrolü:** otomatik, sessiz, dengeli, performans ya da sabit hız, çizilmiş eğri ve o anki fan hızıyla. Her kip 85 °C'ye kadar tam hıza ulaşır, sabit hız %30'un altına inmez. AMD Radeon RX 5000 ve sonrası eğriyi sürücüde tutar, NVIDIA RTX 30 ve sonrasında eğriyi Khub açıkken uygular. Khub kapanınca kart kendi ayarına döner
- **NVIDIA hot spot ve video belleği sıcaklığı:** HWiNFO gibi sürücünün kendi sensörlerinden okunur. Video belleği sıcaklığı GDDR6X ya da daha yeni bellekli kartlarda görünür, örneğin RTX 3080, 4070 Ti ve 4080. Sensörler, stres testleri, gösterge ve 3B görünüm bunları kullanır

## 5.3.0

### Yeni
- **Her aygıt taranır:** Khub, Windows Update'in yanında her aygıtı Microsoft Update Kataloğu'nda da arar. Orada Windows'un kendiliğinden vermediği daha yeni sürücüler de bulunur, örneğin ağ, yonga seti ve Management Engine sürücüleri. Paketler Microsoft'tan iner, imzaları denetlenir ve Windows'un kendi pnputil aracı onları yalnızca aygıta uyuyorsa ve şimdikinden üstünse kurar
- **Yeni sürücüler sayfası:** üstte "10 aygıtın sürücüsü eski" özeti, her aygıt için türü, şimdiki ve yeni tarihi ve kendi Güncelle düğmesi olan bir satır, kurulurken ilerleme, güncel olanlar ise katlı

## 5.2.1

### Düzeltilen
- **3B görünüm akıcı:** artık ekran kartıyla ve tek sahne olarak çizilir. Döndürmek denediğimiz bilgisayarda saniyede yaklaşık 12 kareden 170'in üstüne çıktı, işlemciyi de dörtte bir kadar kullanıyor. Diğer sayfalar daha az bellek kullanan hafif çizimde kaldı

## 5.2.0

### Yeni
- **Üreticiden ekran kartı sürücüsü:** Sürücüler sayfası en yeni ekran kartı sürücüsünü AMD, NVIDIA ya da Intel'in kendi sitesinde arar, kuruluyla karşılaştırır ve resmi kurulumu indirir. Dosya yalnızca o üreticinin imzasını taşıyorsa çalışır. Intel kartlara Intel'in kendi yardımcısı sunulur. "Hepsini tek tıkla kur" bunu da kapsar
- **Dizüstüler:** Khub dizüstünü masaüstünden kasa türüne ve gerçek pile bakarak kendisi ayırır. Dizüstünde 3B görünüm dizüstü gösterir, Sistem bilgisi, sorun bulucu ve 3B görünüm de pil sağlığını, şarj döngüsünü ve kapasiteyi gösterir. Masaüstünde bunların hiçbiri görünmez
- **RGB'li ayrıntılı 3B modeller:** ışıklı pompalı ve radyatörlü sıvı soğutma, ışıklı bellekler, güç katı soğutucuları, kablolar, ışık şeritleri ve halkalı fanlar. Dizüstülerde gökkuşağı klavye, ekranda gösterge paneli ve kenar ışıkları var. Renkler akar ve kapatılabilir
- **Yeni etiketleri:** yeni ve değişen sayfalar, sen açana kadar menüde küçük bir "Yeni" etiketi taşır

### İyileşen
- İki ekran kartlı dizüstülerde oyun kartı seçilir, adı alışılmadık NVIDIA kartları da doğru masaüstü ya da dizüstü sürücüsünü bulur

## 5.1.0

### Yeni
- **Bütün sürücüleri tek tıkla kur:** Khub Windows Update'i arar, hiç sürücüsü olmayan aygıtları işaretler ve tek bir sorudan sonra hepsini kurar. Windows Update'te sürücüsü olmayan aygıtların adını yazar, onları üreticiden alabilirsin
- **Her zaman yönetici olarak çalış:** açık gelir, Ayarlar'dan kapatılabilir. Khub Windows ile başlarken bir başlangıç görevi kullanır, böylece Windows her seferinde sormaz
- **Kodlu video belleği hataları:** VRAM testi bozuk bitler için 0xD0 gibi bir hata kodu, hangi bitler olduklarını ve hatanın video belleğinin neresinde bulunduğunu gösterir
- **Yeni UFO testi:** yıldızlı gökyüzünde tam, yarım ve çeyrek kare hızında üç sıra, kare hızı, yenileme hızı, kare ve saniye başına piksel, kare atlanınca kırmızıya dönen bir HAZIR çubuğu

## 5.0.2

### Düzeltilen
- **Performans testi:** ekran kartı testi ekranın yenileme hızında takılıyordu, örneğin 180 Hz ekranda 180 FPS. Artık bu sınır olmadan çalışır ve puan kartın gücünü gösterir. Puanlar eskisinden yüksektir, eski sonuçlarla karşılaştırılamaz

## 5.0.1

### Düzeltilen
- **Performans testi:** ekran kartı bölümü hep "iptal edildi" ile bitiyor ve sonuç kaydedilmiyordu. Tamamlanan test artık sayılıyor

## 5.0.0

### Yeni
- **Telefon paneli:** QR kodu okut, FPS, sıcaklık ve yükü telefonundan canlı izle. Telefona bir şey kurulmaz. Sayfa yalnızca gösterir, yalnızca ev ağında çalışır ve gizli bir kod ister
- **Takılmaların nedeni:** oyun raporları artık her takılma anında ne çalıştığını söyler, örneğin Windows Update diski kullanıyordu. En kötülerinin saatini de yazar
- **3B kasa:** çevirebildiğin bir kasa. Parçalar sıcaklıklarının rengini alır, ekran kartı fanları gerçek hızında döner. Değerleri için parçaya tıkla
- **PC kartı:** parçaların, test puanların ve 1'den 99'a, Bronz'dan Elmas'a bir seviyeyle paylaşılabilir bir resim. Üstünde ad ya da seri numarası yok

## 4.0.0

### Yeni
- **Sorun bulucu:** tek tıkla bellek modüllerini ve hızını, yenileme hızını, disk alanını ve sağlığını, başlangıç programlarını, sürücüleri, sıcaklıkları ve daha fazlasını denetler, her sorun için ne yapacağını söyler
- **Çökmeler açıklanır:** mavi ekranlar, ani kapanmalar, sürücü sıfırlanmaları ve sürekli çöken programlar, sade bir dille ve olası nedeniyle
- **Oyun raporları:** Khub oyunları fark eder, kapattığında ortalama FPS'i, %1 düşüğü, takılmaları ve en yüksek sıcaklıkları bir öncekiyle karşılaştırıp gösterir
- **Beni ne yavaşlatıyor:** gösterge ve raporlar sınırlayanı söyler: ekran kartı, işlemci, bellek, video belleği, ısı ya da FPS sınırı
- **Oyun kipi:** isteğe bağlı. Oyun sırasında güç planını yükseltir, sonra geri alır ve kapatılabilecek programları önerir
- **Sıcaklık geçmişi:** gün, hafta ve ay grafikleri, bilgisayar aynı yükte eskisinden sıcak çalışırsa uyarı
- **Saatin yanında sıcaklık:** isteğe bağlı, ekran kartı ya da işlemci için
