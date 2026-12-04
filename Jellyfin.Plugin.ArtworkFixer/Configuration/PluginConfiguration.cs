using MediaBrowser.Model.Plugins;

namespace Jellyfin.Plugin.ArtworkFixer.Configuration;

/// <summary>
/// Settings saved by the Artwork Fixer page.
/// </summary>
public class PluginConfiguration : BasePluginConfiguration
{
    /// <summary>Gets or sets the poster width, in pixels, below which a poster counts as low resolution.</summary>
    public int MinPosterWidth { get; set; } = 600;

    /// <summary>Gets or sets the backdrop width, in pixels, below which a backdrop counts as low resolution.</summary>
    public int MinBackdropWidth { get; set; } = 1280;

    /// <summary>Gets or sets the logo width, in pixels, below which a logo counts as low-resolution.</summary>
    public int MinLogoWidth { get; set; } = 500;

    /// <summary>Gets or sets a value indicating whether image sizes are checked (one request per title, cached).</summary>
    public bool CheckResolution { get; set; } = true;

    /// <summary>Gets or sets the two-letter language code whose artwork is listed first.</summary>
    public string PreferredLanguage { get; set; } = "en";

    /// <summary>Gets or sets a value indicating whether titles with no logo are listed.</summary>
    public bool FlagMissingLogo { get; set; } = false;

    /// <summary>Gets or sets the width, in pixels, that upscaled backdrops are saved at.</summary>
    public int UpscaleTargetWidth { get; set; } = 3840;

    /// <summary>Gets or sets the width, in pixels, that upscaled posters are saved at.</summary>
    public int PosterTargetWidth { get; set; } = 2000;

    /// <summary>Gets or sets the width, in pixels, that upscaled logos are saved at.</summary>
    public int LogoTargetWidth { get; set; } = 800;

    /// <summary>Gets or sets the Real-ESRGAN model used for upscaling.</summary>
    public string UpscaleModel { get; set; } = "realesrgan-x4plus";

    /// <summary>Gets or sets a value indicating whether a copy of each replaced image is kept so it can be restored.</summary>
    public bool KeepOriginals { get; set; } = true;
}
