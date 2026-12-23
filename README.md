<div align="center">

ExifGlass - AI & EXIF metadata viewer
===

<a href="https://imageglass.org/exifglass">
  <img src="https://img.shields.io/github/downloads/d2phap/exifglass/total?color=%23ed604c&label=total%20downloads" />
</a>

<a href="https://imageglass.org/exifglass">
  <img src="https://img.shields.io/github/downloads/d2phap/exifglass/latest/total?color=%23ed604c&label=latest%20version" />
</a>
</div>

ExifGlass is a cross-platform EXIF metadata viewing tool, designed to work seamlessly with [ImageGlass - A Fast, Seamless Photo Viewer](https://imageglass.org), but can also be used as a standalone software on your computer. 

With ExifGlass, you can easily access a comprehensive overview of the technical details associated with your images, including camera settings, location data, and more. This tool is particularly useful for professional photographers or anyone interested in the technical aspects of digital photography. Whether you use ExifGlass as a standalone software or in conjunction with ImageGlass, it provides a convenient and efficient way to view and manage the metadata associated with your images.

For AI images, ExifGlass shows the prompt and settings that tools like Stable Diffusion, ComfyUI and Midjourney save inside the file, so you can see how an image was made and reuse its settings. It tells you when a file is marked as AI-generated, too.

ExifGlass is open source. Buying it here supports its development, and the [Microsoft Store](https://apps.microsoft.com/detail/9MX8S9HZ57W8?launch=true&cid=eg_github_readme&mode=full) and the [Mac App Store](https://apps.apple.com/app/apple-store/id6790062127?pt=128974924&ct=eg_github_readme&mt=8) keep it up to date.

<div align="center">

<a href="https://apps.microsoft.com/detail/9MX8S9HZ57W8?launch=true&amp;cid=eg_github_readme&amp;mode=full">
  <img width="168" src=".github/badge-ms-store.svg" alt="Download ExifGlass on the Microsoft Store" />
</a>
&nbsp;&nbsp;
<a href="https://apps.apple.com/app/apple-store/id6790062127?pt=128974924&amp;ct=eg_github_readme&amp;mt=8">
  <img width="168" src=".github/badge-app-store.svg" alt="Download ExifGlass on the App Store" />
</a>
<br/><br/>


<a href="https://imageglass.org/exifglass">
<img src=".github/eg_ai_light.webp" alt="ExifGlass showing the prompt, model and sampler settings of an AI image" />
</a>

</div>


## Requirements
- Windows 11, 10 64-bit build 1809 or later
- macOS 14+ Apple Silicon arm64
- Linux X11 desktop x64: Ubuntu 20.04+, Mint 20+, Debian 11+, Fedora 30+, RHEL 9+


## Features

### View, edit and export photo metadata
- One table for every tag ExifTool reads, grouped, with tag IDs: search, sort, hide groups, and quick filters for dates and times, GPS, converted values, prompts, models and provenance.
- An inspector for the selected tag, with the preview, the exposure, and the camera, lens, time and place.
- Select an embedded image tag to see a small preview in the inspector. ExifGlass keeps these previews in memory until you reload the file, open another file or quit. **Save binary data** exports the original bytes.
- Copy a value, a row or a selection; export the rows in view as CSV, plain text or ExifTool-style JSON.
- Edit, add and delete tags. Remove GPS data, AI generation data or embedded thumbnails before sharing a file, or strip all metadata. Changes wait until you save, and ExifTool keeps the original file as a backup.
- **Edit → Remove embedded thumbnails** removes writable thumbnails, including EXIF, Photoshop and XMP copies. It keeps larger previews and the main image. ExifGlass warns you if it finds read-only thumbnails that will stay in the file.
- **Edit → Remove embedded previews** clears previews such as Preview Image and Jpg From Raw while keeping the main image and thumbnails. Some RAW formats retain a zero-length preview field. Previews that also store camera metadata, such as the JPEG in Panasonic RW2 files, stay in place.
- **Remove AI generation data** removes detected AI tags, including prompts, workflows, Firefly retouches and AI training preferences. If Content Credentials record AI use, the entire embedded credential history is removed. Camera-only credentials and ordinary Lightroom adjustments are kept.
- On supported Canon CR3 files, ExifGlass clears both the preview and the full-size JPEG without shifting the RAW tracks or shrinking the file. If the RAW data is incomplete, the preview may be the only full-size image.
- The command bar shows the ExifTool command for the read or pending save. It hides during CR3 preview removal because ExifGlass performs that step directly.

### View AI generation data
- The prompt, negative prompt, models, LoRAs and embeddings, sampler, scheduler, steps, CFG, seed and size, read from AUTOMATIC1111 and Forge, ComfyUI, InvokeAI, NovelAI, Fooocus, SwarmUI, Draw Things, Easy Diffusion, Tensor.Art and Midjourney files.
- ComfyUI workflows summarised (nodes, samplers, models) and saved as a `.json` file that loads back into ComfyUI.
- Provenance: C2PA Content Credentials (shown as not verified, because ExifGlass checks no signature), the IPTC digital source type, AI labels and AI-training signals.
- An "AI generation" group at the top of the table, each field linked to the tag it was read from.
- Copy the generation parameters as AUTOMATIC1111 text, or export them as text or JSON.


## Register ExifGlass as external tool in ImageGlass

### ImageGlass 10
ImageGlass 10 comes with an ExifGlass tool already set up (ID `Tool_ExifGlass`, hotkey <kbd>X</kbd>). Press <kbd>X</kbd> to open ExifGlass beside the photo; it closes when ImageGlass closes. If the tool was removed, or ExifGlass is installed somewhere else, open Settings > Tools in ImageGlass, click "Add" and fill in:

- **ID**: `Tool_ExifGlass`
- **Integrated with [ImageGlass.SDK](https://github.com/ImageGlass/SDK)**: checked
- **Hotkey**: <kbd>X</kbd>
- **Executable** and **Argument**, depending on how you installed ExifGlass:
  - Windows (Store or MSIX): `exifglass`, with the argument `<file>`. These versions add `exifglass` to PATH.
  - Windows (ZIP): the full path of `ExifGlass.exe`, with the argument `<file>`.
  - macOS: `/Applications/ExifGlass.app`, with the argument `<file>`.
  - Linux (AppImage): the full path of the `.AppImage` file, with the argument `<file>`.
  - Linux (Flatpak): `flatpak`, with the argument `run io.github.d2phap.exifglass <file>`.


<img width="800" alt="image" src="https://github.com/user-attachments/assets/28c26471-1858-4928-885c-1b1b1cd34793" />

### ImageGlass 9 (Windows only)
Add ExifGlass as an integrated tool, as [ImageGlass Docs / ImageGlass tools](https://imageglass.org/docs/imageglass-tools#add-your-tool-to-imageglass) describes: the executable is `ExifGlass.exe` (or `exifglass`) and the argument `<file>`. ExifGlass closes when you turn the tool off or close ImageGlass.


## License
ExifGlass is released under the terms of [GPLv3](https://github.com/d2phap/ExifGlass/blob/main/LICENSE). The store versions are paid builds of the same code that support its development.
