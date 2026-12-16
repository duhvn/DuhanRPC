<div align="center">

<img src="src/DuhanRPC/Assets/DuhanRPC.ico" width="80" alt="" />

# DuhanRPC

Spotify'da dinlediğin şarkıyı Discord durumunda gösteren Türkçe bir Windows uygulaması.

[İndir](https://github.com/duhvn/DuhanRPC/releases/latest)

</div>

## Ne yapar

Spotify masaüstü uygulamasında çalan şarkıyı okuyup Discord'da "Spotify dinliyor" olarak gösterir: şarkı adı, sanatçı, kapak ve süre çubuğu. Hesabına bağlanmaz, giriş istemez. Şarkıyı Windows'un medya oturumundan alır.

- Podcast'lerde program adını gösterir.
- Şarkı sözlerini gösterebilir. LRCLIB'den alır, varsayılan olarak kapalı. Güncel satır Discord'da görünür, bulunan sözler bilgisayarına kaydedilir.
- Profilde "Spotify üzerinden oynat" düğmesi çıkar. Şu an şarkının Spotify aramasını açıyor.
- Duraklatınca ve reklam girince durumu kaldırır.
- Tepsiye küçülür, istersen Windows ile açılır.

## İndirme

[Releases](https://github.com/duhvn/DuhanRPC/releases/latest) sayfasından `Setup` ile biten dosyayı indirip çalıştır, kurulum bu kadar. Kurulum istemiyorsan `.zip` dosyasını bir klasöre çıkarıp `DuhanRPC.exe`'yi aç. ARM işlemcili bilgisayarlarda `ARM64` yazanları kullan.

Windows 10 (1809 veya üstü) ya da Windows 11 gerekiyor. Bir de masaüstü Spotify ile masaüstü Discord. .NET kurman gerekmez.

Uygulama imzalı değil, o yüzden ilk açılışta Windows "bilgisayarınızı korudu" diyebilir. "Daha fazla bilgi", sonra "Yine de çalıştır" diyerek geçebilirsin. Kaynak kod burada, istersen kendin de derleyebilirsin.

## Kullanım

Uygulamayı aç, Spotify'da bir şarkı çal. Ana sayfada Spotify ve Discord kartlarının yanında yeşil nokta görüyorsan tamamdır. Discord'da Ayarlar > Etkinlik Gizliliği altında "Mevcut etkinliği durum mesajı olarak göster" açık olmalı.

Pencereyi kapatırsan uygulama tepsiye küçülür. Tamamen çıkmak için tepsi simgesine sağ tıklayıp Çıkış'a bas.

## Çalışmazsa

- Discord'da görünmüyorsa: Discord'un tarayıcı değil masaüstü sürümü açık mı, Spotify'ın da masaüstü sürümünde şarkı çalıyor mu bak. Duraklatılan şarkı gizlenir.
- Kapak yoksa: kapak iTunes ve Deezer kataloglarından aranıyor. Şarkı orada yoksa yedek bir görsel çıkar.
- Hâlâ olmuyorsa `%LOCALAPPDATA%\DuhanRPC\duhanrpc.log` dosyasına bak. Sorun bildirirken oradaki satırları ekle.

## Gizlilik

Hesap bilgisi toplamaz. Dışarıya sadece şunlar gider: şarkı bilgisi Discord'a, şarkı, sanatçı ve albüm adı kapak için iTunes ile Deezer'a, söz özelliği açıksa şarkı bilgisi ve süre LRCLIB'e. Ayarlar, log ve kaydedilen sözler `%LOCALAPPDATA%\DuhanRPC` klasöründe durur.

## Derleme

.NET 10 SDK ve Visual Studio gerekiyor ("Windows uygulama geliştirme" ile "C++ ile masaüstü geliştirme" iş yükleri).

```powershell
git clone https://github.com/duhvn/DuhanRPC.git
cd DuhanRPC
dotnet run --project src/DuhanRPC -p:Platform=x64
```

ZIP paketi için `.\publish.ps1` çalıştır. Kendi Discord uygulamanı kullanmak istersen `src/DuhanRPC/Models/AppConstants.cs` içindeki kimliği değiştir. Kapak yokken gösterilecek görsel için o uygulamaya `logo` adında bir resim yüklemen gerekir. Yeni sürüm çıkarmak için `v1.0.1` gibi bir etiket gönder, gerisini GitHub Actions yapar.

## Lisans

MIT. Spotify, Discord, Apple ve Deezer ile bir bağlantısı yok, resmî bir uygulama değil.
