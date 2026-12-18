using Microsoft.AspNetCore.Mvc;
using TabularStudio.Server.Services;

namespace TabularStudio.Server.Controllers;

[ApiController]
[Route("api/update")]
public sealed class UpdateController : ControllerBase
{
    private readonly AppUpdateService _updater;

    public UpdateController(AppUpdateService updater) => _updater = updater;

    [HttpGet("status")]
    public IActionResult GetStatus() => Ok(_updater.GetStatus());

    [HttpPost("check")]
    public async Task<IActionResult> Check([FromBody] CheckUpdateRequest? req, CancellationToken ct) =>
        Ok(await _updater.CheckForUpdatesAsync(req?.IncludePrerelease ?? false, ct));

    [HttpPost("download")]
    public IActionResult StartDownload() => Ok(_updater.StartDownload());

    [HttpPost("cancel")]
    public IActionResult CancelDownload() => Ok(_updater.CancelDownload());

    [HttpPost("apply")]
    public IActionResult Apply()
    {
        var (started, message, logPath) = _updater.ApplyUpdateAndRestart();
        return Ok(new { started, message, logPath, status = _updater.GetStatus() });
    }

    [HttpPost("open-download-dir")]
    public IActionResult OpenDownloadDir()
    {
        var path = _updater.OpenDownloadDirectory();
        return Ok(new { opened = true, path });
    }
}

public sealed record CheckUpdateRequest(bool IncludePrerelease = false);
