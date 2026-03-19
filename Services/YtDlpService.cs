using System.Diagnostics;
using System.Text;
using System.Text.RegularExpressions;
using Newtonsoft.Json.Linq;
using YtDownloader.Models;

namespace YtDownloader.Services
{
    public class FileEntry
    {
        public string Name { get; set; } = string.Empty;
        public string Url  { get; set; } = string.Empty;
    }

    public class YtDlpService
    {
        private readonly string _ytDlpPath;
        private readonly string _ffmpegPath;
        private readonly string _outputDir;
        private readonly ILogger<YtDlpService> _logger;

        private static readonly Dictionary<string, DownloadStatusModel> _jobs = new();
        private static readonly object _lock = new();

        public YtDlpService(IWebHostEnvironment env, ILogger<YtDlpService> logger, IConfiguration config)
        {
            _logger    = logger;
            _ytDlpPath = config["YtDlp:Path"] ?? DetectYtDlp();
            _ffmpegPath = config["YtDlp:FfmpegPath"] ?? "ffmpeg";
            _outputDir  = Path.Combine(env.WebRootPath, "downloads");
            Directory.CreateDirectory(_outputDir);
        }

        private static string DetectYtDlp()
        {
            if (OperatingSystem.IsWindows())
            {
                var local = Path.Combine(AppContext.BaseDirectory, "wwwroot", "tools", "yt-dlp.exe");
                if (File.Exists(local)) return local;
                return "yt-dlp.exe";
            }
            return "yt-dlp";
        }

        // ─── Video / Playlist Bilgisi ─────────────────────────────────────────────

        public async Task<VideoInfoModel> GetVideoInfoAsync(string url)
        {
            try
            {
                return IsPlaylistUrl(url)
                    ? await GetPlaylistInfoAsync(url)
                    : await GetSingleVideoInfoAsync(url);
            }
            catch (Exception ex)
            {
                return new VideoInfoModel { Url = url, ErrorMessage = $"Video bilgisi alınamadı: {ex.Message}" };
            }
        }

        private async Task<VideoInfoModel> GetSingleVideoInfoAsync(string url)
        {
            var (output, error, exitCode) = await RunProcessAsync(_ytDlpPath, $"--dump-json --no-playlist \"{url}\"");

            if (exitCode != 0 || string.IsNullOrWhiteSpace(output))
                return new VideoInfoModel { Url = url, ErrorMessage = string.IsNullOrWhiteSpace(error) ? "Video bulunamadı." : error };

            try
            {
                var json = JObject.Parse(output);
                return new VideoInfoModel
                {
                    Title      = json["title"]?.ToString() ?? "Bilinmiyor",
                    Author     = json["uploader"]?.ToString() ?? json["channel"]?.ToString() ?? "Bilinmiyor",
                    Thumbnail  = json["thumbnail"]?.ToString() ?? "",
                    Duration   = FormatDuration(json["duration"]?.ToObject<int?>() ?? 0),
                    Url        = url,
                    IsPlaylist = false
                };
            }
            catch { return new VideoInfoModel { Url = url, ErrorMessage = "JSON parse hatası." }; }
        }

        private async Task<VideoInfoModel> GetPlaylistInfoAsync(string url)
        {
            // --yes-playlist zorla, aksi hâlde watch?v=...&list=... linklerde
            // yt-dlp sadece tek videoyu döndürebilir
            var (output, error, exitCode) = await RunProcessAsync(_ytDlpPath,
                $"--flat-playlist --yes-playlist --dump-single-json \"{url}\"", timeoutSeconds: 90);

            if (exitCode != 0 || string.IsNullOrWhiteSpace(output))
                return new VideoInfoModel { Url = url, IsPlaylist = true, ErrorMessage = string.IsNullOrWhiteSpace(error) ? "Playlist bulunamadı." : error };

            try
            {
                var json    = JObject.Parse(output);
                var entries = json["entries"] as JArray ?? new JArray();

                var model = new VideoInfoModel
                {
                    Title      = json["title"]?.ToString() ?? "Playlist",
                    Author     = json["uploader"]?.ToString() ?? json["channel"]?.ToString() ?? "Bilinmiyor",
                    Thumbnail  = entries.FirstOrDefault()?["thumbnails"]?.LastOrDefault()?["url"]?.ToString() ?? "",
                    Url        = url,
                    IsPlaylist = true,
                    VideoCount = entries.Count
                };

                foreach (var (entry, i) in entries.Select((e, i) => (e, i)))
                {
                    model.PlaylistEntries.Add(new PlaylistEntry
                    {
                        Index    = i + 1,
                        Title    = entry["title"]?.ToString() ?? $"Video {i + 1}",
                        Duration = FormatDuration(entry["duration"]?.ToObject<int?>() ?? 0),
                        Url      = entry["url"]?.ToString() ?? ""
                    });
                }

                return model;
            }
            catch (Exception ex)
            {
                return new VideoInfoModel { Url = url, IsPlaylist = true, ErrorMessage = ex.Message };
            }
        }

        // ─── Job Yönetimi ─────────────────────────────────────────────────────────

        public string CreateJob()
        {
            var jobId = Guid.NewGuid().ToString("N")[..12];
            lock (_lock)
            {
                _jobs[jobId] = new DownloadStatusModel { JobId = jobId, Status = "pending" };
            }
            return jobId;
        }

        public DownloadStatusModel? GetJobStatus(string jobId)
        {
            lock (_lock) { return _jobs.TryGetValue(jobId, out var s) ? s : null; }
        }

        public Task StartDownloadAsync(string jobId, DownloadRequestModel request)
        {
            _ = Task.Run(() => DoDownloadAsync(jobId, request));
            return Task.CompletedTask;
        }

        // ─── İndirme ──────────────────────────────────────────────────────────────

        private async Task DoDownloadAsync(string jobId, DownloadRequestModel request)
        {
            UpdateJob(jobId, j => { j.Status = "downloading"; j.ProgressPercent = 0; });

            try
            {
                // İndirmeden önce klasördeki mevcut dosyaları kaydet
                var beforeFiles = Directory.GetFiles(_outputDir).ToHashSet();

                var args = BuildArguments(request, _outputDir);
                _logger.LogInformation("[{JobId}] yt-dlp: {Args}", jobId, args);

                var process = new Process
                {
                    StartInfo = new ProcessStartInfo
                    {
                        FileName               = _ytDlpPath,
                        Arguments              = args,
                        RedirectStandardOutput = true,
                        RedirectStandardError  = true,
                        UseShellExecute        = false,
                        CreateNoWindow         = true,
                        StandardOutputEncoding = Encoding.UTF8
                    }
                };

                process.Start();
                await ReadOutputAsync(process, jobId);
                await process.WaitForExitAsync();

                if (process.ExitCode != 0)
                {
                    UpdateJob(jobId, j => { j.Status = "error"; j.ErrorMessage = "yt-dlp başarısız oldu. URL ve araçları kontrol edin."; });
                    return;
                }

                // Bu iş tarafından oluşturulan yeni dosyaları bul
                var newFiles = Directory.GetFiles(_outputDir)
                    .Where(f => !beforeFiles.Contains(f) && !f.EndsWith(".part") && !f.EndsWith(".ytdl"))
                    .OrderBy(f => f)
                    .ToList();

                if (newFiles.Count == 0)
                {
                    UpdateJob(jobId, j => { j.Status = "error"; j.ErrorMessage = "Hiç dosya oluşturulamadı."; });
                    return;
                }

                var fileLinks = newFiles.Select(f =>
                {
                    var name = Path.GetFileName(f);
                    var url  = "/downloads/" + Uri.EscapeDataString(name);
                    return new FileEntry { Name = name, Url = url };
                }).ToList();

                // Tek dosya → direkt link
                // Birden fazla dosya → tüm linkleri gönder, UI listeler
                UpdateJob(jobId, j =>
                {
                    j.Status           = "done";
                    j.ProgressPercent  = 100;
                    j.DownloadUrl      = fileLinks[0].Url;
                    j.FileName         = fileLinks[0].Name;
                    j.TotalFiles       = fileLinks.Count;
                    j.CompletedFiles   = fileLinks.Count;
                    j.AllFiles         = fileLinks;
                });
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "İndirme hatası: {JobId}", jobId);
                UpdateJob(jobId, j => { j.Status = "error"; j.ErrorMessage = ex.Message; });
            }
        }

        private async Task ReadOutputAsync(Process process, string jobId)
        {
            var progressRx = new Regex(@"\[download\]\s+(\d+(?:\.\d+)?)%");
            var fileRx     = new Regex(@"\[download\] Destination: (.+)");
            var convertRx  = new Regex(@"\[(?:ffmpeg|ExtractAudio)\]");
            var plItemRx   = new Regex(@"\[download\] Downloading item (\d+) of (\d+)");

            async Task ReadStream(StreamReader reader)
            {
                while (!reader.EndOfStream)
                {
                    var line = await reader.ReadLineAsync();
                    if (line == null) continue;
                    _logger.LogDebug("[{JobId}] {Line}", jobId, line);

                    // Playlist kaçıncı video
                    var plm = plItemRx.Match(line);
                    if (plm.Success)
                    {
                        var cur   = int.Parse(plm.Groups[1].Value);
                        var total = int.Parse(plm.Groups[2].Value);
                        UpdateJob(jobId, j =>
                        {
                            j.CompletedFiles = cur - 1;
                            j.TotalFiles     = total;
                            j.Status         = "downloading";
                            j.CurrentFile    = $"{cur} / {total} indiriliyor...";
                        });
                    }

                    // İlerleme yüzdesi
                    var pm = progressRx.Match(line);
                    if (pm.Success && double.TryParse(pm.Groups[1].Value,
                        System.Globalization.NumberStyles.Float,
                        System.Globalization.CultureInfo.InvariantCulture, out var pct))
                    {
                        UpdateJob(jobId, j => { j.ProgressPercent = (int)Math.Min(pct, 99); });
                    }

                    // Hedef dosya adı
                    var fm = fileRx.Match(line);
                    if (fm.Success)
                    {
                        var fname = Path.GetFileName(fm.Groups[1].Value.Trim());
                        UpdateJob(jobId, j => { j.CurrentFile = fname; });
                    }

                    // FFmpeg dönüştürme
                    if (convertRx.IsMatch(line))
                        UpdateJob(jobId, j => { j.Status = "converting"; j.CurrentFile = "Dönüştürülüyor..."; });
                }
            }

            await Task.WhenAll(
                ReadStream(process.StandardOutput),
                ReadStream(process.StandardError)
            );
        }

        private string BuildArguments(DownloadRequestModel req, string outputDir)
        {
            var sb = new StringBuilder();

            // ── Çıktı yolu ──
            // Playlist: 001_SarkiAdi.mp3
            // Tekli:    SarkiAdi.mp3
            if (req.IsPlaylist)
                sb.Append($"-o \"{outputDir}\\%(playlist_index)03d_%(title)s.%(ext)s\" ");
            else
                sb.Append($"-o \"{outputDir}\\%(title)s.%(ext)s\" ");

            // ── Ses formatları ──
            if (req.Format is "mp3" or "m4a" or "opus" or "flac")
            {
                sb.Append($"-x --audio-format {req.Format} ");
                sb.Append(req.Format == "mp3" ? $"--audio-quality {req.Quality}K " : "--audio-quality 0 ");
                if (req.EmbedThumbnail) sb.Append("--embed-thumbnail ");
                if (req.EmbedMetadata)  sb.Append("--embed-metadata --add-metadata ");
            }
            // ── Video formatları ──
            else if (req.Format is "mp4" or "webm" or "mkv")
            {
                var vf = req.Quality == "best"
                    ? "bestvideo+bestaudio/best"
                    : $"bestvideo[height<={req.Quality}]+bestaudio/best[height<={req.Quality}]";
                sb.Append($"-f \"{vf}\" ");
                if (req.MergeAV) sb.Append($"--merge-output-format {req.Format} ");
            }

            // ── Playlist ──
            if (req.IsPlaylist)
            {
                sb.Append("--yes-playlist ");
                if (!string.IsNullOrWhiteSpace(req.PlaylistRange))
                {
                    // "1:10" → "1-10"
                    var range = req.PlaylistRange.Replace(":", "-");
                    sb.Append($"--playlist-items {range} ");
                }
            }
            else
            {
                sb.Append("--no-playlist ");
            }

            sb.Append($"--ffmpeg-location \"{_ffmpegPath}\" ");
            sb.Append("--retries 3 ");
            sb.Append($"\"{req.Url}\"");

            return sb.ToString();
        }

        // ─── Temizlik ─────────────────────────────────────────────────────────────

        public void CleanupJob(string jobId)
        {
            lock (_lock) { _jobs.Remove(jobId); }
        }

        public void CleanupOldFiles(int olderThanMinutes = 120)
        {
            try
            {
                var cutoff = DateTime.UtcNow.AddMinutes(-olderThanMinutes);
                foreach (var file in Directory.GetFiles(_outputDir))
                {
                    try
                    {
                        if (File.GetCreationTimeUtc(file) < cutoff)
                            File.Delete(file);
                    }
                    catch { /* ignore */ }
                }
            }
            catch (Exception ex) { _logger.LogWarning(ex, "Temizlik hatası"); }
        }

        // ─── Yardımcı ─────────────────────────────────────────────────────────────

        private async Task<(string output, string error, int exitCode)> RunProcessAsync(
            string fileName, string args, int timeoutSeconds = 30)
        {
            var p = new Process
            {
                StartInfo = new ProcessStartInfo
                {
                    FileName               = fileName,
                    Arguments              = args,
                    RedirectStandardOutput = true,
                    RedirectStandardError  = true,
                    UseShellExecute        = false,
                    CreateNoWindow         = true,
                    StandardOutputEncoding = Encoding.UTF8
                }
            };
            p.Start();
            var outTask = p.StandardOutput.ReadToEndAsync();
            var errTask = p.StandardError.ReadToEndAsync();
            using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(timeoutSeconds));
            await p.WaitForExitAsync(cts.Token);
            return (await outTask, await errTask, p.ExitCode);
        }

        private static bool IsPlaylistUrl(string url) =>
            url.Contains("playlist?list=") ||
            url.Contains("/playlist/") ||
            url.Contains("list=");   // watch?v=...&list=... de playlist sayılır

        private static string FormatDuration(int seconds)
        {
            if (seconds <= 0) return "--:--";
            var ts = TimeSpan.FromSeconds(seconds);
            return ts.TotalHours >= 1
                ? $"{(int)ts.TotalHours}:{ts.Minutes:D2}:{ts.Seconds:D2}"
                : $"{ts.Minutes}:{ts.Seconds:D2}";
        }

        private void UpdateJob(string jobId, Action<DownloadStatusModel> update)
        {
            lock (_lock)
            {
                if (_jobs.TryGetValue(jobId, out var job)) update(job);
            }
        }
    }
}
