using Microsoft.AspNetCore.Mvc;
using YtDownloader.Models;
using YtDownloader.Services;

namespace YtDownloader.Controllers
{
    public class HomeController : Controller
    {
        private readonly YtDlpService _ytDlp;
        private readonly ILogger<HomeController> _logger;

        public HomeController(YtDlpService ytDlp, ILogger<HomeController> logger)
        {
            _ytDlp = ytDlp;
            _logger = logger;
        }

        // GET /
        public IActionResult Index()
        {
            return View();
        }

        // POST /Home/FetchInfo  →  AJAX ile çağrılır
        [HttpPost]
        public async Task<IActionResult> FetchInfo([FromBody] FetchInfoRequest req)
        {
            if (string.IsNullOrWhiteSpace(req?.Url))
                return Json(new { success = false, error = "URL boş olamaz." });

            var url = req.Url.Trim();

            // Basit URL doğrulama
            if (!url.StartsWith("http://") && !url.StartsWith("https://"))
                return Json(new { success = false, error = "Geçerli bir URL giriniz." });

            if (!url.Contains("youtube.com") && !url.Contains("youtu.be") && !url.Contains("music.youtube.com"))
                return Json(new { success = false, error = "Sadece YouTube ve YouTube Music linkleri desteklenmektedir." });

            _ytDlp.CleanupOldFiles(60); // Fırsatçı temizlik

            var info = await _ytDlp.GetVideoInfoAsync(url);

            if (!string.IsNullOrEmpty(info.ErrorMessage))
                return Json(new { success = false, error = info.ErrorMessage });

            return Json(new
            {
                success = true,
                title = info.Title,
                author = info.Author,
                thumbnail = info.Thumbnail,
                duration = info.Duration,
                isPlaylist = info.IsPlaylist,
                videoCount = info.VideoCount,
                entries = info.PlaylistEntries.Take(50).Select(e => new
                {
                    index = e.Index,
                    title = e.Title,
                    duration = e.Duration
                }),
                url = info.Url
            });
        }
    }

    public class FetchInfoRequest
    {
        public string? Url { get; set; }
    }
}
