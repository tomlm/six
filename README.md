[![Build and Test](https://github.com/tomlm/Six/actions/workflows/BuildAndRunTests.yml/badge.svg)](https://github.com/tomlm/Six/actions/workflows/BuildAndRunTests.yml)[![NuGet](https://img.shields.io/nuget/v/Six.svg)](https://www.nuget.org/packages/Six)

![Logo](https://raw.githubusercontent.com/tomlm/Six/refs/heads/main/icon.png)

# Six

A terminal image viewer that renders images using [Kitty graphics](https://sw.kovidgoyal.net/kitty/graphics-protocol/) or [Sixel](https://en.wikipedia.org/wiki/Sixel), allowing you to browse a folder full of images directly in your terminal.


## Features

- Renders images inline in the terminal via the Kitty graphics protocol, in 24-bit colour
- Falls back to Sixel, with a 256 colour palette, on terminals that do not support Kitty
- Detects which of the two the terminal speaks at startup, so neither has to be configured
- Plays animated GIFs, on Kitty terminals — the frames are handed over once and the terminal
  runs the animation itself
- Browses all images in a folder (and subfolders)
- Multiple sort modes: random, name, name descending, date, date ascending
- Optional folder-grouping mode
- Auto-advance slideshow
- Alt-file cycling (compare same filename across different folders)
- Preloads neighboring images for fast navigation
- Image upscaling via [upscayl](https://github.com/upscayl/upscayl-ncnn) (`U`)
- Delete files directly from the viewer
- Open images in the default OS viewer (`O`)
- Shows ANSI art (`.ans`) as text at its own size, clipped to the window rather than scaled
- Redraws for the new size when the terminal is resized

## Supported Formats

`.png`, `.jpg`, `.jpeg`, `.bmp`, `.gif`, `.webp`, `.ico`, `.tiff`, `.tif`, and ANSI art in `.ans`

ANSI art is read as code page 437, DOS style, with the width from its SAUCE record (80 columns
without one) and iCE colours when SAUCE asks for them; a file that is valid UTF-8 is read as UTF-8.
It is drawn as text in the terminal's own font, centred when it is narrower than the window and cut
off at the window's edges when it is wider or taller.

## Requirements

- A terminal emulator with graphics support, either:
  - Kitty graphics (e.g. [kitty](https://sw.kovidgoyal.net/kitty/), [WezTerm](https://wezterm.org/), [Ghostty](https://ghostty.org/), Konsole) — used when available, and shows images in full colour
  - Sixel (e.g. [Windows Terminal](https://github.com/microsoft/terminal), iTerm2, foot, mlterm, XTerm)
- [.NET 10](https://dotnet.microsoft.com/download/dotnet/10.0) runtime

## Choosing a protocol

Six asks the terminal which protocol it speaks and uses the better one it finds. To override that —
for a terminal that answers wrongly, or to compare the two — pass `--kitty` (`-k`) or `--sixel` (`-s`):

```bash
six --kitty <folder>
six --sixel <folder>
```

The header line names the protocol in use. Animation needs Kitty; a sixel terminal shows the
first frame of an animated GIF and nothing more. To see the questions Six asks the terminal on the way
in and the answers it gets back, byte for byte:

```bash
six --probe
```

## Installation

Install as a .NET global tool:

```bash
dotnet tool install -g Six
```


## Usage

```bash
six <folder>
six <file>
```

Given a folder, recursively scans it for images and opens the viewer.

Given an image file, opens the viewer on that image, with the other images in the same folder
(not its subfolders) sorted by name, so next and previous step to its neighbours.

## Key Bindings

| Key | Action |
|-----|--------|
| `←` / `→` | Previous / Next image |
| `↑` / `↓` | Cycle alternate files with the same filename across folders |
| `Home` | First image in current folder group |
| `End` | Last image in current folder group |
| `Shift+Home` | Very first image |
| `Shift+End` | Very last image |
| `PageDown` | First image of next folder |
| `PageUp` | First image of previous folder |
| `Space` | Toggle auto-advance slideshow (3 s interval) |
| `N` | Sort by name (ascending) |
| `Shift+N` | Sort by name (descending) |
| `D` | Sort by date (descending) |
| `Shift+D` | Sort by date (ascending) |
| `S` | Sort by size (largest first) |
| `Shift+S` | Sort by size (smallest first) |
| `.` / `Shift+.` | Toggle random / last sort mode |
| `G` | Toggle group-by-folder mode |
| `/` | Search by path (`Enter` keeps the match, `Escape` cancels) |
| `C` | Copy the current file's path to the clipboard |
| `O` | Open image in default OS viewer |
| `U` | Upscale image with upscayl (`_resized` copy) |
| `R` | Replace the original with its `_resized` copy, then batch-upscale its copies in other folders |
| `Shift+R` | Same as `R`, upscaling the other copies in parallel |
| `Delete` | Delete current image (and all copies with same filename) |
| `H` | Show help (all keys) |
| `Q` / `Escape` | Quit |

## Building from Source

```bash
git clone https://github.com/tomlm/six.git
cd six/src/Six
dotnet build
```

To pack as a tool:

```bash
dotnet pack
```

## Dependencies

- [SkiaSharp](https://github.com/mono/SkiaSharp) — image decoding and scaling
- [JeremyAnsel.ColorQuant](https://github.com/JeremyAnsel/JeremyAnsel.ColorQuant) — color quantization for the Sixel palette

## License

MIT
