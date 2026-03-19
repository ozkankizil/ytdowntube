namespace YtDownloader.Models
{
    public class VideoInfoModel
    {
        public string Title { get; set; } = string.Empty;
        public string Thumbnail { get; set; } = string.Empty;
        public string Duration { get; set; } = string.Empty;
        public string Author { get; set; } = string.Empty;
        public string Url { get; set; } = string.Empty;
        public bool IsPlaylist { get; set; }
        public int VideoCount { get; set; }
        public List<PlaylistEntry> PlaylistEntries { get; set; } = new();
        public string? ErrorMessage { get; set; }
    }

    public class PlaylistEntry
    {
        public int Index { get; set; }
        public string Title { get; set; } = string.Empty;
        public string Duration { get; set; } = string.Empty;
        public string Url { get; set; } = string.Empty;
    }
}
