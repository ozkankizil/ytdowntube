using YtDownloader.Services;

namespace YtDownloader.Models
{
    public class DownloadRequestModel
    {
        public string Url { get; set; } = string.Empty;
        public string Format { get; set; } = "mp3";       // mp3 | mp4 | m4a | flac | webm | opus
        public string Quality { get; set; } = "192";      // ses: 128/192/320  video: 360/480/720/1080/best
        public bool IsPlaylist { get; set; }
        public string? PlaylistRange { get; set; }        // örn: "1:10"
        public bool MergeAV { get; set; } = true;
        public bool EmbedThumbnail { get; set; } = true;
        public bool EmbedMetadata { get; set; } = true;
    }

    public class DownloadStatusModel
    {
        public string JobId { get; set; } = string.Empty;
        public string Status { get; set; } = "pending";   // pending | downloading | converting | done | error
        public int ProgressPercent { get; set; }
        public string CurrentFile { get; set; } = string.Empty;
        public string? DownloadUrl { get; set; }
        public string? ErrorMessage { get; set; }
        public string? FileName { get; set; }
        public int TotalFiles { get; set; }
        public int CompletedFiles { get; set; }
        public List<FileEntry> AllFiles { get; set; } = new();  // Playlist'teki tüm dosyalar
    }
}
