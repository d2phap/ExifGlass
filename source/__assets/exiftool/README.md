# Bundled ExifTool

ExifGlass wraps the command-line [ExifTool](https://exiftool.org) by Phil Harvey. Each
platform head bundles its own ExifTool build; this folder is the one shared place those
builds are dropped in.

Both subfolders are **git-ignored** (large + freely re-obtainable) — only the shared
[`LICENSE`](LICENSE) is tracked. A fresh clone therefore has neither, so re-populate them
from an [exiftool.org](https://exiftool.org) release before publishing (`Directory.Build.targets`
guards every ExifTool item on `Exists(...)`, so a clone *without* the assets still builds —
but the app then has no ExifTool and `--selftest` fails its `exiftool` check).

| Folder  | Used by         | Contents                                                                |
|---------|-----------------|-------------------------------------------------------------------------|
| `win/`  | Windows head    | The compiled Windows build: `exiftool.exe` + its `exiftool_files/` runtime |
| `unix/` | Linux + macOS   | The Perl distribution: the `exiftool` script + `lib/`                    |

> **Drop in, don't patch.** The release artifacts go in unmodified — a version bump is
> just a re-drop, not a hand-curated merge. All platforms use **ExifTool 13.69**.

## Getting the source

Releases are available from [exiftool.org](https://exiftool.org) and [SourceForge](https://sourceforge.net/projects/exiftool/files/).

### Windows — `win/`

1. Download the **Windows Executable** zip [exiftool-13.69_64.zip](https://downloads.sourceforge.net/project/exiftool/exiftool-13.69_64.zip) from SourceForge (64-bit).
2. Unzip it. It contains `exiftool(-k).exe` and an `exiftool_files/` folder.
3. Rename `exiftool(-k).exe` → **`exiftool.exe`** (dropping `(-k)` makes it non-interactive —
   it won't pause for a keypress).
4. Copy `exiftool.exe` and the whole `exiftool_files/` folder into `win/`.

Result:

```
win/
  exiftool.exe
  exiftool_files/          # bundled Strawberry-Perl runtime + lib/
```

No compilation step — the exe is already self-contained.

### Linux + macOS — `unix/`

1. Download the **macOS/Unix** tarball [Image-ExifTool-13.69.tar.gz](https://downloads.sourceforge.net/project/exiftool/Image-ExifTool-13.69.tar.gz) from SourceForge.
2. Extract it. You get an `Image-ExifTool-<ver>/` folder containing the `exiftool` Perl
   script, `lib/`, and supporting files.
3. Copy its contents into `unix/`. At minimum you need the `exiftool` script and `lib/`.

Result (trimmed to the essentials):

```
unix/
  exiftool                 # the Perl script
  lib/                     # Image/ + File/ modules
```

## Building per platform

### Windows

Nothing to build — the bundled `exiftool.exe` runs as-is. The Windows head
bundles `win/exiftool.exe` + `exiftool_files/` verbatim.

### macOS

Nothing to compile — the macOS head ships the **`unix/exiftool` Perl script + `lib/`**
as-is and runs it on the **system Perl** (macOS always has Perl).

> It deliberately does *not* use a PAR-compiled binary like Linux: `pp` staples its
> archive past the Mach-O's `__LINKEDIT`, which `codesign` rejects — so a PAR binary
> can't be notarized. This matches ExifTool's own official
> macOS distribution. `pack-mac-app.sh` relocates the script + `lib/` into
> `Contents/Resources/` (codesign rejects non-Mach-O under `Contents/MacOS/`) and
> symlinks `exiftool` back so the resolver finds it.
>
> The Mac App Store build is the exception: App Review takes `/usr/bin/perl` for a
> deprecated technology, so it carries its own Perl, built by
> [`../mac/build-perl.sh`](../mac/build-perl.sh) and bundled in `Contents/Resources/perl`
> by `pack-mac-pkg-appstore.sh`; `ExifToolLocator.BundledPerl` runs the script on it.

### Linux

To ship a **self-contained** `exiftool` (Perl embedded via PAR::Packer, so end users need
no system Perl), compile it from `unix/` with
[`../linux/build-exiftool.sh`](../linux/build-exiftool.sh) (or the VS Code
`build-exiftool-linux-<arch>` task):

```bash
# From source/ — Linux host only (pp can't cross-compile).
./__assets/linux/build-exiftool.sh x64            # add --force to rebuild
```

Prerequisites (Debian/Ubuntu — `libperl-dev` supplies the Perl headers `pp` links against):

```bash
sudo apt-get install -y perl cpanminus build-essential libperl-dev
sudo cpanm --notest PAR::Packer Archive::Zip Compress::Zlib Digest::SHA \
                    IO::Compress::Bzip2 Time::Piece IO::String
```

The output is cached per-RID at `unix/build/linux-<arch>/exiftool`. The Linux head
bundles that binary **if it exists**; otherwise it falls back to bundling the raw
`unix/exiftool` script + `lib/` (which then needs system Perl at runtime). The VS Code
`publish-aot-linux-x64` and `pack-linux-x64-flatpak` tasks run `build-exiftool-linux-x64`
first.

> `pp` bundles the *host* Perl + native libs, so it only builds for the OS/arch it runs on
> — build on a Linux runner (or WSL), per target architecture. Do **not** `strip` the
> result: PAR appends its archive as a trailing ELF overlay and `strip` discards it,
> silently truncating the binary into a broken PAR loader.

## After a version bump

Refresh both `win/` and `unix/` from the same release. On Linux, run
`./__assets/linux/build-exiftool.sh x64 --force` from `source/` to replace any cached binary.

The app embeds ExifTool's tag table (writable flag, type and groups of every tag) generated
from the bundled build. Regenerate it whenever ExifTool changes, then run the tests:

```bash
cd source/tools && dotnet run gen-tagdb.cs     # writes ExifGlass.Core/Metadata/TagDb.bin.br
```

## exifglass.config

[`exifglass.config`](exifglass.config) is ExifGlass's own ExifTool config. Every head copies it
next to ExifTool, and the app passes it with `-config` as the very first argument of its
`-stay_open` process (ExifTool ignores a later `-config`). It:

- reads ComfyUI's animated-PNG `comf` chunks as `PNG:Prompt` / `PNG:Workflow`;
- defines the PNG text and QuickTime keys AI tools write, so "Remove AI generation data" can
  delete them (ExifTool deletes only tags it knows);
- defines the TC260 AI label and the Camera Raw fields used to remove individual Firefly retouches from a mixed list;
- on macOS and Linux, ends an orphaned ExifTool once the app that started it is gone
  (Windows uses a job object instead).

A terminal user who wants to see what the app sees runs the same `-config` first, as the
command bar shows.

## Runtime resolution

The app runs the ExifTool next to its executable (`BundledExifTool`): `exiftool.exe`
on Windows, the compiled `exiftool` on Linux (or the Perl script fallback), and the
`exiftool` Perl script on macOS. A custom path from Settings comes first and `PATH` last
(`ExifToolLocator`).
