<div align="center">

# Değişim

**Dosyayı seç, Ctrl + Alt'a bas, dilime tıkla. Bitti.**

Windows için dairesel panelli dosya dönüştürücü.<br>
PDF, Word, görsel, video, ses: hepsi tek kısayolda, hepsi kendi bilgisayarında.

![Windows](https://img.shields.io/badge/Windows-10%20%7C%2011-4C8DF6)
![.NET 8](https://img.shields.io/badge/.NET-8-A77BF3)
![Lisans](https://img.shields.io/badge/lisans-MIT-35B871)

### [⬇ Değişim'i indir](https://github.com/Egertekin1016/degisim/releases/latest/download/Degisim.zip)

<img src="docs/tanitim.gif" width="480" alt="Dosyayı seçip Ctrl + sol Alt'a basınca açılan dairesel panel">

</div>

## Neden

PDF'i Word'e çevirmek ya da bir videoyu küçültmek için her seferinde reklamlı bir siteye dosya yüklemek gerekiyor. Değişim aynı işi masaüstünden, dosyayı hiçbir yere göndermeden yapar.

## Nasıl kullanılır

1. `Degisim.exe`'yi aç. Saatin yanında renkli simgesi belirir.
2. Masaüstünde ya da Dosya Gezgini'nde bir veya daha fazla dosya seç.
3. **Ctrl + sol Alt**'a bas. Panel imlecin etrafında açılır.
4. Bir dilime tıkla. Sonuç, orijinal dosyanın yanına yeni dosya olarak kaydedilir.

Vazgeçmek için Esc'e bas, ortadaki yuvarlağa ya da panelin dışına tıkla. AltGr paneli açmaz, `@` yazarken karşına çıkmaz.

## Dosyaya göre değişen panel

İç halka dosyayı **dönüştürür**, dış halka üstünde **işlem** yapar.

<img src="docs/paneller.png" alt="PDF, görsel ve video için açılan paneller">

### Dönüştürme

| Dosya | Hedef |
|---|---|
| PDF | Word, PNG, JPG, TXT |
| Word | PDF, DOCX, PNG, TXT, RTF, ODT |
| TXT, MD | PDF, Word |
| Excel, CSV | PDF, XLSX, CSV |
| PowerPoint | PDF, PPTX, PNG, JPG |
| Görsel | PDF, PNG, JPG, WEBP, ICO, BMP, TIFF |
| GIF | MP4, PNG, JPG, WEBP, PDF |
| Video | MP4, MP3, GIF, WAV, MKV, MOV, WEBM |
| Ses | MP3, WAV, M4A, FLAC, OGG |

### İşlemler

| İşlem | Dosya | Ne yapar |
|---|---|---|
| Birleştir | PDF, görsel | Seçilenleri ad sırasıyla tek PDF yapar |
| Ayır | PDF | Her sayfayı ayrı dosya yapar |
| Şifrele / Şifre kaldır | PDF | AES-256 ile parola koyar ya da bilinen parolayı kaldırır |
| Küçült | PDF, görsel, video | Boyutu düşürür, videoda 16 / 25 / 50 / 100 MB hedefi seçilir |
| Metni al | PDF, görsel | Taranmış sayfadaki yazıyı metne çevirir (OCR) |
| Arkayı sil | Görsel | Arka planı silip saydam PNG yapar |
| Kırp | Video, ses | Seçilen bölümü keser |

Birkaç görsel seçip **PDF** dersen hepsi tek PDF olur.

## Arka planı sil

<img src="docs/arka-plan.png" width="720" alt="Kahve fincanı fotoğrafı ve arka planı silinmiş hâli">

İlk kullanımda onay alıp 43 MB'lık bir model indirir, sonrasında internetsiz çalışır. En iyi sonucu nesnenin tamamı kadrajdayken verir.

## Kırp

<img src="docs/kirp.png" width="620" alt="Başlangıç ve bitiş karelerini gösteren kırpma penceresi">

## Ayarlar

Simgeye sağ tıkla → **Ayarlar**. Kısayolu ve kaliteyi değiştirebilir, kullanmadığın dilimleri gizleyebilirsin. **Windows ile başlat** da aynı menüde.

<img src="docs/ayarlar.png" width="420" alt="Ayarlar penceresi">

## Gerekenler

| | Ne için |
|---|---|
| Windows 10 (2004) ya da üstü, 64 bit | Uygulama |
| [.NET 8 Desktop Runtime](https://dotnet.microsoft.com/download/dotnet/8.0) | Uygulama |
| ffmpeg: `winget install Gyan.FFmpeg` | Video, ses ve WEBP |
| Microsoft Office | Word, Excel, PowerPoint ve PDF → Word/TXT |
| Windows'ta Türkçe dil paketi | Türkçe metin tanıma |

## Kurulum

1. [Degisim.zip](https://github.com/Egertekin1016/degisim/releases/latest/download/Degisim.zip) dosyasını indir (7 MB) ve içindeki `Degisim.exe`'yi istediğin klasöre çıkarıp çalıştır. Kurulum yok.
2. Açılmazsa [.NET 8 Desktop Runtime](https://dotnet.microsoft.com/download/dotnet/8.0) (x64) kur.
3. Video ve ses için ffmpeg'i kur: `winget install Gyan.FFmpeg`

> [!NOTE]
> Uygulamanın dijital imzası yok, bu yüzden Windows ilk açılışta "bilinmeyen yayımcı" uyarısı gösterebilir. Yalnızca bu sayfadan indirdiysen **Ek bilgi → Yine de çalıştır** ile açabilir, istersen aşağıdaki gibi kendin derleyebilirsin. Dosyanın SHA-256 özeti [sürüm sayfasında](https://github.com/Egertekin1016/degisim/releases/latest).

### Kaynaktan derleme

[.NET 8 SDK](https://dotnet.microsoft.com/download/dotnet/8.0) kuruluyken depoyu indir ve klasöründe şunu çalıştır:

```powershell
dotnet publish src/Degisim.csproj -c Release -r win-x64 --self-contained false -p:PublishSingleFile=true -p:DebugType=none -o uygulama
```

Uygulama `uygulama/Degisim.exe` olarak oluşur.

## Kullanılan projeler

- [PDFsharp 6.2.4](https://github.com/empira/PDFsharp) (MIT)
- [rembg](https://github.com/danielgatis/rembg) projesinin yayımladığı `silueta` modeli, [U²-Net](https://github.com/xuebinqin/U-2-Net) tabanlı (depoya dahil değil)
- [ffmpeg](https://ffmpeg.org) (ayrı kurulur, depoya dahil değil)
- Kahve fotoğrafı: Rachel Michetti, [scikit-image](https://scikit-image.org) örnek görselleri (CC0)

## Yapan

**Ege Ertekin** · [MIT lisansı](LICENSE)

<sub>Panelin ortasında biraz sabredersen bir şey bulabilirsin.</sub>
