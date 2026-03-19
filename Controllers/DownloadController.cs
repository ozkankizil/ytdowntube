using Microsoft.AspNetCore.Mvc;
using YtDownloader.Models;
using YtDownloader.Services;

namespace YtDownloader.Controllers
{
    public class DownloadController : Controller
    {
        private readonly YtDlpService _ytDlp;
        private readonly ILogger<DownloadController> _logger;

        public DownloadController(YtDlpService ytDlp, ILogger<DownloadController> logger)
        {
            _ytDlp = ytDlp;
            _logger = logger;
        }

        // POST /Download/Start
        [HttpPost]
        public IActionResult Start([FromBody] DownloadRequestModel request)
        {
            if (string.IsNullOrWhiteSpace(request?.Url))
                return Json(new { success = false, error = "URL gerekli." });

            var validFormats = new[] { "mp3", "mp4", "m4a", "webm", "mkv", "opus", "flac" };
            if (!validFormats.Contains(request.Format?.ToLower()))
                return Json(new { success = false, error = "Geçersiz format." });

            var jobId = _ytDlp.CreateJob();
            _ytDlp.StartDownloadAsync(jobId, request);

            return Json(new { success = true, jobId });
        }

        // GET /Download/Status?jobId=xxx
        [HttpGet]
        public IActionResult Status(string jobId)
        {
            if (string.IsNullOrWhiteSpace(jobId))
                return Json(new { success = false, error = "JobId gerekli." });

            var s = _ytDlp.GetJobStatus(jobId);
            if (s == null)
                return Json(new { success = false, error = "Is bulunamadi." });

            return Json(new
            {
                success        = true,
                jobId          = s.JobId,
                status         = s.Status,
                progress       = s.ProgressPercent,
                currentFile    = s.CurrentFile,
                downloadUrl    = s.DownloadUrl,
                fileName       = s.FileName,
                errorMessage   = s.ErrorMessage,
                totalFiles     = s.TotalFiles,
                completedFiles = s.CompletedFiles,
                allFiles       = s.AllFiles.Select(f => new { f.Name, f.Url })
            });
        }

        // POST /Download/Cleanup?jobId=xxx
        [HttpPost]
        public IActionResult Cleanup(string jobId)
        {
            if (!string.IsNullOrWhiteSpace(jobId))
                _ytDlp.CleanupJob(jobId);

            return Json(new { success = true });
        }
    }
}
