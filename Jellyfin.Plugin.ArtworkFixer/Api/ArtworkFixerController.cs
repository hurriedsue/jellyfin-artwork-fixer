using System.Globalization;
using System.Text.RegularExpressions;
using Jellyfin.Plugin.ArtworkFixer.Upscaling;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Logging;

namespace Jellyfin.Plugin.ArtworkFixer.Api;

/// <summary>
/// Endpoints used by the Artwork Fixer page: installing and running the backdrop upscaler, and keeping copies of
/// replaced originals. Every endpoint requires an administrator.
/// </summary>
[ApiController]
[Route("ArtworkFixer")]
[Authorize(Policy = "RequiresElevation")]
public partial class ArtworkFixerController : ControllerBase
{
    private const long MaxUpload = 64L * 1024 * 1024;

    private readonly ILogger<ArtworkFixerController> _logger;

    public ArtworkFixerController(ILogger<ArtworkFixerController> logger)
    {
        _logger = logger;
    }

    private static string OriginalsDir => Path.Combine(UpscalerService.DataDir, "originals");

    /// <summary>Gets whether the upscaler is installed and working.</summary>
    [HttpGet("Upscaler")]
    public ActionResult<UpscalerStatus> GetUpscaler() => UpscalerService.Status();

    /// <summary>Downloads Real-ESRGAN from its official GitHub release and tests it.</summary>
    [HttpPost("Upscaler/Install")]
    public async Task<ActionResult<UpscalerStatus>> InstallUpscaler(CancellationToken cancellationToken)
    {
        try
        {
            return await UpscalerService.InstallAsync(_logger, cancellationToken).ConfigureAwait(false);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            return Problem(ex.Message, statusCode: StatusCodes.Status500InternalServerError);
        }
    }

    /// <summary>Runs the test upscale again (for example after a graphics driver update).</summary>
    [HttpPost("Upscaler/Test")]
    public async Task<ActionResult<UpscalerStatus>> TestUpscaler(CancellationToken cancellationToken)
        => await UpscalerService.TestAsync(_logger, cancellationToken).ConfigureAwait(false);

    /// <summary>Upscales the image in the request body 4× and returns a PNG.</summary>
    [HttpPost("Upscale")]
    [RequestSizeLimit(MaxUpload)]
    public async Task<IActionResult> Upscale([FromQuery] string? model, CancellationToken cancellationToken)
    {
        var input = await ReadBodyAsync(cancellationToken).ConfigureAwait(false);
        if (input is null)
        {
            return BadRequest("Send an image of up to 64 MB.");
        }

        try
        {
            var output = await UpscalerService.UpscaleAsync(input, model, cancellationToken).ConfigureAwait(false);
            return File(output, "image/png");
        }
        catch (Exception ex) when (ex is InvalidOperationException or TimeoutException or IOException)
        {
            _logger.LogWarning("Artwork Fixer: upscale failed: {Message}", ex.Message);
            return Problem(ex.Message, statusCode: StatusCodes.Status500InternalServerError);
        }
    }

    /// <summary>Keeps a copy of an image before it is replaced, so it can be restored later.</summary>
    [HttpPost("Originals/{itemId}")]
    [RequestSizeLimit(MaxUpload)]
    public async Task<IActionResult> SaveOriginal([FromRoute] Guid itemId, [FromQuery] string? type, CancellationToken cancellationToken)
    {
        var kind = NormaliseType(type);
        var input = await ReadBodyAsync(cancellationToken).ConfigureAwait(false);
        var ext = input is null ? null : UpscalerService.DetectExtension(input);
        if (input is null || ext is null)
        {
            return BadRequest("Send a JPEG, PNG or WebP image.");
        }

        var dir = Path.Combine(OriginalsDir, itemId.ToString("N"));
        Directory.CreateDirectory(dir);
        var name = kind + "-" + DateTime.UtcNow.ToString("yyyyMMdd-HHmmss", CultureInfo.InvariantCulture) + ext;
        await System.IO.File.WriteAllBytesAsync(Path.Combine(dir, name), input, cancellationToken).ConfigureAwait(false);
        return Ok(new { Name = name });
    }

    /// <summary>Lists the kept originals for a title, newest first.</summary>
    [HttpGet("Originals/{itemId}")]
    public ActionResult<IEnumerable<object>> ListOriginals([FromRoute] Guid itemId)
    {
        var dir = Path.Combine(OriginalsDir, itemId.ToString("N"));
        if (!Directory.Exists(dir))
        {
            return Ok(Array.Empty<object>());
        }

        var list = new DirectoryInfo(dir).GetFiles()
            .Where(f => OriginalName().IsMatch(f.Name))
            .OrderByDescending(f => f.Name)
            .Select(f => (object)new { f.Name, Size = f.Length, Saved = f.CreationTimeUtc.ToString("u", CultureInfo.InvariantCulture) })
            .ToList();
        return Ok(list);
    }

    /// <summary>Returns one kept original.</summary>
    [HttpGet("Originals/{itemId}/{name}")]
    public IActionResult GetOriginal([FromRoute] Guid itemId, [FromRoute] string name)
    {
        if (!OriginalName().IsMatch(name))
        {
            return BadRequest();
        }

        var path = Path.Combine(OriginalsDir, itemId.ToString("N"), name);
        if (!System.IO.File.Exists(path))
        {
            return NotFound();
        }

        var mime = name.EndsWith(".png", StringComparison.Ordinal) ? "image/png"
            : name.EndsWith(".webp", StringComparison.Ordinal) ? "image/webp" : "image/jpeg";
        return PhysicalFile(path, mime);
    }

    private static string NormaliseType(string? type) => type?.ToLowerInvariant() switch
    {
        "primary" => "primary",
        "logo" => "logo",
        _ => "backdrop"
    };

    [GeneratedRegex(@"^(backdrop|primary|logo)-\d{8}-\d{6}\.(jpg|png|webp)$")]
    private static partial Regex OriginalName();

    private async Task<byte[]?> ReadBodyAsync(CancellationToken cancellationToken)
    {
        using var ms = new MemoryStream();
        var buffer = new byte[81920];
        int read;
        while ((read = await Request.Body.ReadAsync(buffer, cancellationToken).ConfigureAwait(false)) > 0)
        {
            if (ms.Length + read > MaxUpload)
            {
                return null;
            }

            ms.Write(buffer, 0, read);
        }

        return ms.Length == 0 ? null : ms.ToArray();
    }
}
