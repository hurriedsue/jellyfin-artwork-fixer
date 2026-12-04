# Artwork Fixer for Jellyfin

Artwork Fixer adds an admin-only page to the Jellyfin dashboard. It helps you find movies and shows whose artwork is missing or too small, and replace it without leaving the page.

> **Disclosure:** This plugin was developed with the assistance of an AI model (Claude, by Anthropic). Every change
> is reviewed manually by a human. It has been tested on a single Jellyfin 12.4 installation and is provided as is,
> without warranty of any kind. Test it on one title before relying on it.

It does not depend on any other plugin or repository.

## How it works

1. **Scan.** Press **Scan Library**. The page reads your movies and shows and lists every title that has a problem: no poster, no backdrop, no logo (optional), or a poster or backdrop narrower than the size you set in Settings. The width of each image is checked once and remembered in your browser, so later scans are quick.
2. **Choose a title.** Use the filters to narrow the list, then press **Fix Artwork…** on a title.
3. **Pick a replacement.** The window shows the alternative posters, backdrops and logos that Jellyfin's metadata sources offer for that title. They are sorted with your preferred language first, then by rating, then by size. You can also sort by rating or size only, or filter by language. Press **Use This** and Jellyfin downloads and applies that image.
4. **Other options.** If nothing suitable is offered, you can upload your own image, or press **Refresh Metadata** to ask Jellyfin to look again. **Open Title Page** takes you to the title.

5. **Extract a logo.** Press **Extract Logo** on any title in the list. To reach titles that have no problems, set **Problem** to **All Titles**. You can also open **Fix Artwork…**, go to the **Logo** tab and press **Extract From Poster** (or pick an image file). Drag a box around the title on the poster and the background is removed automatically. You can then fine-tune it with the colour picker, sliders and the Erase and Restore brushes. Press **Use As Logo** to save it as a transparent PNG.
6. **Upscale a poster, backdrop or logo.** On the **Poster**, **Backdrop** or **Logo** tab, press **Upscale This Poster**, **Upscale This Backdrop** or **Upscale This Logo**. Logos keep their transparent background. The server's graphics card upscales it with Real-ESRGAN, and you get a before/after slider to compare. Press **Use Upscaled…** to apply it. **Upscale All Low-Res Artwork** on the main page does every low-resolution poster, backdrop and logo in the current list in one go. Set the **Problem** filter first to do only one kind.

If **Keep Originals** is on (the default), a copy of every image you replace is kept in the plugin's data folder. **Restore Original** in the title's window puts it back.

Apart from those kept originals, the page does not store images or keep a database of its own. It uses Jellyfin's built-in image functions, so anything you change appears exactly as if you had used Jellyfin's own image editor.

## Who can use it

Only administrators. The page lives in the dashboard, and every action it takes (listing remote images, downloading or uploading an image) goes through Jellyfin's own image endpoints, which require an administrator account.

## Install (recommended: through Jellyfin)

1. In Jellyfin go to **Dashboard → Plugins → Repositories → +** and add:
   - Name: `Artwork Fixer`
   - URL: `https://raw.githubusercontent.com/hurriedsue/jellyfin-artwork-fixer/main/manifest.json`
2. Open the **Catalog**, find **Artwork Fixer** under General, and install it.
3. Restart Jellyfin. **Artwork Fixer** then appears in the dashboard's left-hand menu.

## Install (manual)

1. Download `ArtworkFixer_x.x.x.x.zip` from the latest **Release**.
2. Unzip it into a new folder inside your Jellyfin plugins folder, for example `C:\ProgramData\Jellyfin\Server\plugins\ArtworkFixer_1.0.0.0\`.
3. Restart Jellyfin.

Built for **Jellyfin 12.x** (`targetAbi 12.0.0.0`, .NET 10).

## Settings

Under **Settings** on the page: the poster, backdrop and logo widths below which an image counts as low-resolution (defaults 600, 1280 and 500 pixels), whether to check sizes at all, and whether to list titles with no logo. Under **AI Upscaling**: the upscaler download and test, the poster, backdrop and logo upscale widths (defaults 2000, 3840 and 800), the model (Photos and Live Action, or Animation), and **Keep Originals**.

## AI upscaling

Upscaling uses [Real-ESRGAN](https://github.com/xinntao/Real-ESRGAN) (BSD-3-Clause), the portable `realesrgan-ncnn-vulkan` build from its official v0.2.5.0 release. To set it up, open **Settings** on the page and press **Download Upscaler**. Artwork Fixer downloads the archive for your server's system (Windows or Linux x64, or macOS), unpacks it into the plugin's data folder, and runs a short test. Nothing is installed system-wide.

- It needs a graphics card with Vulkan support (most Nvidia, AMD and Intel GPUs, with an up-to-date driver).
- Images are upscaled 4×, then scaled to the width you choose, and saved as high-quality JPEG. Posters default to 2000 pixels wide (1000, 1500, 2000 or 3000), backdrops to 3840 (1920, 2560 or 3840), and logos to 800 (800, 1000 or 1200). Logos are saved as PNG with their transparency: the colours and the transparency are upscaled separately and recombined.
- Only one upscale runs at a time, and each one is stopped if it takes longer than 5 minutes.
- If the test fails after a driver update, press **Test Upscaler** again.

## Licence

MIT. See `LICENSE`.
