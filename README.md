# YTGrab — YouTube Downloader (.NET 8 MVC)

## Gereksinimler

| Araç | Kurulum |
|---|---|
| .NET 8 SDK | https://dotnet.microsoft.com/download |
| yt-dlp | `winget install yt-dlp` (Win) / `sudo apt install yt-dlp` (Linux) |
| FFmpeg | `winget install FFmpeg` (Win) / `sudo apt install ffmpeg` (Linux) |

## Kurulum

```bash
git clone / dosyaları aç
cd YtDownloader
dotnet restore
dotnet run
```

Tarayıcıda: `https://localhost:5001`

## appsettings.json Yapılandırma

```json
{
  "YtDlp": {
    "Path": "yt-dlp",           // veya tam yol: "C:/tools/yt-dlp.exe"
    "FfmpegPath": "ffmpeg"      // veya tam yol: "C:/tools/ffmpeg.exe"
  }
}
```

## Özellikler

- YouTube video indirme (tekli link)
- YouTube Playlist indirme (aralık seçimiyle)
- YouTube Music desteği
- MP3 (128/192/320 kbps)
- MP4 (360p / 480p / 720p / 1080p / En İyi)
- M4A, FLAC, Opus, WebM
- Kapak resmi ve metadata gömme
- Gerçek zamanlı progress bar
- Playlist → otomatik ZIP arşivi
- Tamamlanınca otomatik tarayıcı indirmesi

## Proje Yapısı

```
YtDownloader/
├── Controllers/
│   ├── HomeController.cs       ← URL girişi, video bilgisi
│   └── DownloadController.cs   ← İndirme başlatma, durum sorgulama
├── Models/
│   ├── VideoInfoModel.cs
│   └── DownloadRequestModel.cs
├── Services/
│   └── YtDlpService.cs         ← yt-dlp çağrıları, iş yönetimi
├── Views/
│   ├── Home/Index.cshtml       ← Ana sayfa + JS
│   └── Shared/_Layout.cshtml
├── wwwroot/
│   ├── css/site.css
│   ├── js/site.js
│   └── downloads/              ← Geçici indirme klasörü
├── Program.cs
├── appsettings.json
└── YtDownloader.csproj
```

## Notlar

- `wwwroot/downloads/` 60 dakika sonra otomatik temizlenir.
- Büyük playlist'ler için Kestrel timeout 60 dakikaya ayarlıdır.
- Windows'ta yt-dlp.exe'yi `wwwroot/tools/` altına koyabilirsiniz.
