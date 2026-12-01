using System.Diagnostics;
using System.IO.Compression;
using System.Runtime.InteropServices;
using Microsoft.Extensions.Logging;

namespace Jellyfin.Plugin.ArtworkFixer.Upscaling;

/// <summary>
/// Downloads, checks and runs Real-ESRGAN (the portable ncnn-vulkan build), which upscales images on the GPU.
/// The program lives in this plugin's data folder; nothing is installed system-wide.
/// </summary>
internal static class UpscalerService
{
    /// <summary>Official Real-ESRGAN release that carries the portable ncnn-vulkan builds.</summary>
    private const string Release = "v0.2.5.0";

    private const string Build = "20220424";

    /// <summary>A 48×32 PNG used to check that the upscaler runs on this machine.</summary>
    private const string TestPng =
        "iVBORw0KGgoAAAANSUhEUgAAADAAAAAgCAIAAADbtmxLAAAAYElEQVR42u3WwQkAIQxE0REt0CJShMWkIIvawxawzk1B2B88DREeJIhl9Kmq74lVqKo0+a7+Jj26qQABAnQcFAaU5kKYfFc/IwME6H+gNKDT700wMkCAAPEfYocAAbqjXv0GLIM69NnpAAAAAElFTkSuQmCC";

    private static readonly SemaphoreSlim Gate = new(1, 1);

    private static readonly HttpClient Http = new() { Timeout = TimeSpan.FromMinutes(15) };

    /// <summary>Models shipped in the release archive.</summary>
    internal static readonly string[] Models = { "realesrgan-x4plus", "realesrgan-x4plus-anime", "realesr-animevideov3" };

    private static string? _lastError;

    internal static string DataDir => Plugin.Instance?.DataFolderPath
        ?? throw new InvalidOperationException("Artwork Fixer has not finished loading.");

    internal static string ToolDir => Path.Combine(DataDir, "realesrgan");

    private static string VerifiedFile => Path.Combine(ToolDir, "verified.txt");

    private static string ExeName => OperatingSystem.IsWindows() ? "realesrgan-ncnn-vulkan.exe" : "realesrgan-ncnn-vulkan";

    private static string? PlatformName
    {
        get
        {
            if (OperatingSystem.IsMacOS())
            {
                return "macos";
            }

            if (RuntimeInformation.OSArchitecture != Architecture.X64)
            {
                return null;
            }

            return OperatingSystem.IsWindows() ? "windows" : OperatingSystem.IsLinux() ? "ubuntu" : null;
        }
    }

    internal static string? DownloadUrl => PlatformName is null
        ? null
        : $"https://github.com/xinntao/Real-ESRGAN/releases/download/{Release}/realesrgan-ncnn-vulkan-{Build}-{PlatformName}.zip";

    internal static string? FindExe()
    {
        try
        {
            return Directory.Exists(ToolDir)
                ? Directory.EnumerateFiles(ToolDir, ExeName, SearchOption.AllDirectories).FirstOrDefault()
                : null;
        }
        catch (IOException)
        {
            return null;
        }
    }

    internal static UpscalerStatus Status()
    {
        var exe = FindExe();
        string? verified = null;
        try
        {
            if (exe is not null && File.Exists(VerifiedFile))
            {
                verified = File.ReadAllText(VerifiedFile).Trim();
            }
        }
        catch (IOException)
        {
            // treated as not verified
        }

        return new UpscalerStatus
        {
            Supported = DownloadUrl is not null,
            Installed = exe is not null,
            Verified = verified is not null,
            VerifiedAt = verified,
            Location = exe is null ? null : Path.GetDirectoryName(exe),
            DownloadUrl = DownloadUrl,
            LastError = _lastError,
            Models = Models
        };
    }

    /// <summary>Downloads the official archive, unpacks it into the plugin data folder and runs a test upscale.</summary>
    internal static async Task<UpscalerStatus> InstallAsync(ILogger logger, CancellationToken cancellationToken)
    {
        var url = DownloadUrl ?? throw new InvalidOperationException(
            "Real-ESRGAN has no ready-made build for this server's operating system or processor.");

        await Gate.WaitAsync(cancellationToken).ConfigureAwait(false);
        var zipPath = Path.Combine(Path.GetTempPath(), "artworkfixer-realesrgan-" + Guid.NewGuid().ToString("N") + ".zip");
        try
        {
            logger.LogInformation("Artwork Fixer: downloading Real-ESRGAN from {Url}", url);
            using (var response = await Http.GetAsync(url, HttpCompletionOption.ResponseHeadersRead, cancellationToken).ConfigureAwait(false))
            {
                response.EnsureSuccessStatusCode();
                var file = File.Create(zipPath);
                await using (file.ConfigureAwait(false))
                {
                    await response.Content.CopyToAsync(file, cancellationToken).ConfigureAwait(false);
                }
            }

            if (Directory.Exists(ToolDir))
            {
                Directory.Delete(ToolDir, true);
            }

            Directory.CreateDirectory(ToolDir);
            ZipFile.ExtractToDirectory(zipPath, ToolDir, true);

            var exe = FindExe() ?? throw new InvalidOperationException("The download did not contain the upscaler program.");
            if (!OperatingSystem.IsWindows())
            {
                File.SetUnixFileMode(
                    exe,
                    UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute
                    | UnixFileMode.GroupRead | UnixFileMode.GroupExecute
                    | UnixFileMode.OtherRead | UnixFileMode.OtherExecute);
            }

            _lastError = null;
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            _lastError = "Download failed: " + ex.Message;
            logger.LogError(ex, "Artwork Fixer: could not install Real-ESRGAN");
            throw;
        }
        finally
        {
            Gate.Release();
            TryDelete(zipPath);
        }

        return await TestAsync(logger, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>Upscales a tiny built-in image to prove the program and the GPU work.</summary>
    internal static async Task<UpscalerStatus> TestAsync(ILogger logger, CancellationToken cancellationToken)
    {
        TryDelete(VerifiedFile);
        try
        {
            var output = await UpscaleAsync(Convert.FromBase64String(TestPng), Models[0], cancellationToken).ConfigureAwait(false);
            if (output.Length < 100)
            {
                throw new InvalidOperationException("The test produced an empty image.");
            }

            await File.WriteAllTextAsync(VerifiedFile, DateTime.UtcNow.ToString("u"), cancellationToken).ConfigureAwait(false);
            _lastError = null;
            logger.LogInformation("Artwork Fixer: Real-ESRGAN test upscale succeeded");
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            _lastError = ex.Message;
            logger.LogWarning("Artwork Fixer: Real-ESRGAN test failed: {Message}", ex.Message);
        }

        return Status();
    }

    /// <summary>Upscales an image 4× and returns it as PNG. Only one upscale runs at a time.</summary>
    internal static async Task<byte[]> UpscaleAsync(byte[] input, string? model, CancellationToken cancellationToken)
    {
        var exe = FindExe() ?? throw new InvalidOperationException(
            "The upscaler isn't installed yet. Open Settings and press Download Upscaler.");
        var ext = DetectExtension(input) ?? throw new InvalidOperationException("That file isn't a JPEG, PNG or WebP image.");
        if (model is null || Array.IndexOf(Models, model) < 0)
        {
            model = Models[0];
        }

        var toolDir = Path.GetDirectoryName(exe)!;
        var work = Path.Combine(Path.GetTempPath(), "artworkfixer-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(work);
        var inPath = Path.Combine(work, "in" + ext);
        var outPath = Path.Combine(work, "out.png");
        await File.WriteAllBytesAsync(inPath, input, cancellationToken).ConfigureAwait(false);

        await Gate.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            var psi = new ProcessStartInfo(exe)
            {
                WorkingDirectory = toolDir,
                RedirectStandardError = true,
                RedirectStandardOutput = true,
                UseShellExecute = false,
                CreateNoWindow = true
            };
            foreach (var arg in new[] { "-i", inPath, "-o", outPath, "-n", model, "-s", "4", "-f", "png", "-m", Path.Combine(toolDir, "models") })
            {
                psi.ArgumentList.Add(arg);
            }

            using var process = Process.Start(psi) ?? throw new InvalidOperationException("The upscaler program could not be started.");
            var stderr = process.StandardError.ReadToEndAsync(cancellationToken);
            var stdout = process.StandardOutput.ReadToEndAsync(cancellationToken);
            using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            timeout.CancelAfter(TimeSpan.FromMinutes(5));
            try
            {
                await process.WaitForExitAsync(timeout.Token).ConfigureAwait(false);
            }
            catch (OperationCanceledException)
            {
                try
                {
                    process.Kill(true);
                }
                catch (InvalidOperationException)
                {
                    // already exited
                }

                if (cancellationToken.IsCancellationRequested)
                {
                    throw;
                }

                throw new TimeoutException("The upscaler took longer than 5 minutes and was stopped.");
            }

            var errText = await stderr.ConfigureAwait(false);
            await stdout.ConfigureAwait(false);
            if (process.ExitCode != 0 || !File.Exists(outPath))
            {
                throw new InvalidOperationException("The upscaler failed. " + Tail(errText));
            }

            return await File.ReadAllBytesAsync(outPath, cancellationToken).ConfigureAwait(false);
        }
        finally
        {
            Gate.Release();
            try
            {
                Directory.Delete(work, true);
            }
            catch (IOException)
            {
                // temp folder is cleaned by the OS later
            }
            catch (UnauthorizedAccessException)
            {
                // same
            }
        }
    }

    internal static string? DetectExtension(byte[] b)
    {
        if (b.Length > 3 && b[0] == 0xFF && b[1] == 0xD8 && b[2] == 0xFF)
        {
            return ".jpg";
        }

        if (b.Length > 8 && b[0] == 0x89 && b[1] == 0x50 && b[2] == 0x4E && b[3] == 0x47)
        {
            return ".png";
        }

        if (b.Length > 12 && b[0] == 'R' && b[1] == 'I' && b[2] == 'F' && b[3] == 'F'
            && b[8] == 'W' && b[9] == 'E' && b[10] == 'B' && b[11] == 'P')
        {
            return ".webp";
        }

        return null;
    }

    private static string Tail(string text)
    {
        var lines = text.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Where(l => !l.EndsWith('%'))
            .ToArray();
        var tail = string.Join(" ", lines.Skip(Math.Max(0, lines.Length - 4)));
        if (tail.Contains("vkCreateInstance", StringComparison.OrdinalIgnoreCase)
            || tail.Contains("invalid gpu", StringComparison.OrdinalIgnoreCase))
        {
            tail += " (No usable Vulkan graphics card was found. Update your graphics driver and try again.)";
        }

        return tail.Length > 600 ? tail[^600..] : tail;
    }

    private static void TryDelete(string path)
    {
        try
        {
            if (File.Exists(path))
            {
                File.Delete(path);
            }
        }
        catch (IOException)
        {
            // ignore
        }
        catch (UnauthorizedAccessException)
        {
            // ignore
        }
    }
}

/// <summary>What the settings page shows about the upscaler.</summary>
public class UpscalerStatus
{
    public bool Supported { get; set; }

    public bool Installed { get; set; }

    public bool Verified { get; set; }

    public string? VerifiedAt { get; set; }

    public string? Location { get; set; }

    public string? DownloadUrl { get; set; }

    public string? LastError { get; set; }

    public IReadOnlyList<string> Models { get; set; } = Array.Empty<string>();
}
