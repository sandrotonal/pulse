<div align="center">

# Pulse

**Language:** English | [Türkçe](README.tr.md)

**A polished Dynamic Island for Windows 11**

Media controls, synced lyrics, Pomodoro focus timer, file drop shelf, and system controls in one fluid native desktop widget.

<p>
  <a href="https://github.com/sandrotonal/pulse/releases/latest"><strong>⬇ Download for Windows</strong></a>
  &nbsp;·&nbsp;
  <a href="#see-it-in-action">See it in action</a>
  &nbsp;·&nbsp;
  <a href="https://github.com/sandrotonal/pulse/issues/new">Report a bug</a>
</p>

<sub>Windows 10/11 &nbsp;·&nbsp; x64 &nbsp;·&nbsp; Portable (no installer required) &nbsp;·&nbsp; Live EN / TR &nbsp;·&nbsp; 439 Tests &nbsp;·&nbsp; MIT</sub>

<br />

<p id="see-it-in-action">
  <img src="docs/images/pulse-demo.webp" width="760" alt="Pulse Dynamic Island for Windows demo cycling through Media Dashboard, Idle strip, Split Island, System Controls, Drop Shelf, and Git & GitHub panel" />
</p>

[![Latest Release](https://img.shields.io/github/v/release/sandrotonal/pulse?style=flat-square&color=30D158&label=Release)](https://github.com/sandrotonal/pulse/releases/latest)
[![Downloads](https://img.shields.io/github/downloads/sandrotonal/pulse/total?style=flat-square&color=0078D4)](https://github.com/sandrotonal/pulse/releases)
[![NET 9](https://img.shields.io/badge/.NET-9.0-512BD4?style=flat-square&logo=dotnet)](https://dotnet.microsoft.com/)
[![WinUI 3](https://img.shields.io/badge/WinUI-3.0-0078D4?style=flat-square&logo=windows11)](https://learn.microsoft.com/en-us/windows/apps/winui/winui3/)
[![Tests](https://img.shields.io/badge/Tests-439%20Passing-30D158?style=flat-square)](tests/Pulse.Tests)
[![License](https://img.shields.io/badge/License-MIT-green?style=flat-square)](LICENSE)

</div>

---

## Why Pulse?

- **Truly Native & Fluid** — Built with C# / .NET 9, WinUI 3, and `Microsoft.UI.Composition` damped-spring physics (no Electron or WebView bloat).
- **Portable & Private** — Single self-contained `Pulse.exe` with no runtime install, no account, and local media/OCR processing.
- **Tested & Bilingual** — 439 automated xUnit tests, zero-restart **English & Turkish** switching, and fullscreen game-mode auto-hide.

---

## Features at a Glance

### Media
- Controls Spotify, Apple Music, YouTube, browsers, and VLC via native Windows GSMTC.
- Synced `lrclib` lyrics (current + next line), interactive drag-to-seek bar, ±15s skip, album-art frost tinting, and audio output route switcher.

### Focus
- Monochrome Pomodoro timer with `25/50m` work, `5/15m` break, and `1–180m` custom presets.
- Optional **Focus Auto-DND** (silences routine alerts during focus and restores afterward) and completion chime.

### Desktop Tools
- WASAPI master volume slider, one-tap **Global Microphone Mute**, live battery/charging indicator, headphone status, and smart idle strip (clock, date, Open-Meteo weather).
- Real-time OS alert capsules for Windows toasts (WhatsApp, Discord, browsers), Bluetooth devices, downloads, and screenshots.

### Drop Shelf
- Drag files, images, or text snippets onto the island — or auto-stage `Win+Shift+S` screenshots.
- Pinning, inline Quick Note, Quick Look preview, offline `Windows.Media.Ocr` text copy, OLE drag-out (`Drag All`), and one-tap ZIP packaging.

### Developer Tools *(Opt-in)*
- Zero-CPU `.git` watcher + ETag-cached GitHub REST API deck (5th panel).
- Branch/dirty count, click-to-copy Commit SHA, Actions CI status, safe `Fetch` / `Pull (ff-only)`, `+ New PR`, and 2-step `Merge → Confirm?` with Windows Credential Manager PAT storage.

---

## Screenshots

<table>
  <tr>
    <td align="center" width="50%">
      <img src="docs/images/island-expanded-media.jpg" alt="Expanded Media Dashboard with Spotify and synced lyrics" /><br />
      <sub><strong>Media Dashboard</strong> — artwork frost, seek bar &amp; live lyrics</sub>
    </td>
    <td align="center" width="50%">
      <img src="docs/images/island-idle.jpg" alt="Smart Idle Strip with clock, date, and weather" /><br />
      <sub><strong>Smart Idle Strip</strong> — clock, date &amp; local weather</sub>
    </td>
  </tr>
  <tr>
    <td align="center">
      <img src="docs/images/island-split.jpg" alt="Split Island pairing media playback with Drop Shelf badge" /><br />
      <sub><strong>Split Island</strong> — media + Drop Shelf / Focus side by side</sub>
    </td>
    <td align="center">
      <img src="docs/images/island-expanded-system.jpg" alt="System & Controls panel" /><br />
      <sub><strong>System &amp; Controls</strong> — volume, mic mute, battery &amp; output</sub>
    </td>
  </tr>
  <tr>
    <td align="center">
      <img src="docs/images/island-expanded-shelf.jpg" alt="Drop Shelf panel with pinned items and ZIP action" /><br />
      <sub><strong>Drop Shelf</strong> — pinning, Quick Look, OCR &amp; ZIP export</sub>
    </td>
    <td align="center">
      <img src="docs/images/island-expanded-dev.jpg" alt="Git & GitHub Developer Workspace panel" /><br />
      <sub><strong>Developer Workspace</strong> — branch, SHA, Actions CI &amp; PRs</sub>
    </td>
  </tr>
</table>

---

## Quick Start

### Option 1: Portable Download (Recommended)
Both downloads are **100% self-contained** (they bundle the .NET 9 and Windows App SDK runtimes — no separate install required):
- **Smaller download (`~93 MB`):** Download [`Pulse-win-x64.zip`](https://github.com/sandrotonal/pulse/releases/download/v2.6.0/Pulse-win-x64.zip), extract, and run `Pulse.exe`.
- **Simplest one-file launch (`~239 MB`):** Download [`Pulse.exe`](https://github.com/sandrotonal/pulse/releases/download/v2.6.0/Pulse.exe) directly and run it — no extraction needed.

Move the app to a permanent folder (e.g., `%LOCALAPPDATA%\Programs\Pulse\`) and click the **globe toggle (`TR | EN`)** in Settings header or **System → Language** to switch languages live.

### Option 2: Scoop Manifest
A ready-to-use Scoop manifest is included at [`packaging/scoop/pulse.json`](packaging/scoop/pulse.json):
```powershell
scoop install https://raw.githubusercontent.com/sandrotonal/pulse/main/packaging/scoop/pulse.json
```

### Controls & Hotkeys
| Input | Action |
| :--- | :--- |
| **Click Pill** | Expand / collapse the dashboard |
| **Mouse Wheel** | Switch pages (Media, Focus, System, Drop Shelf, Developer) |
| **`Win + Alt + I`** | Show / hide the island |
| **`Win + Shift + F`** | Start / pause the focus timer |
| **Click Artwork** | Jump to the active media app |
| **Tray / Right-Click** | Settings, DND, Startup, Hide / Exit |

---

## Known Limitations

- **Windows SmartScreen Warning:** Pulse is currently an unsigned open-source build. On first run, click **More info → Run anyway**. SHA-256 checksums are published on every release page.
- **Exclusive Fullscreen Games:** Auto-hide works reliably on borderless fullscreen and most games; exclusive D3D overlays behave per Windows DWM compositor limits.
- **Windows 10 Older Builds:** Targets `10.0.17763.0+` with safe fallbacks, though best Liquid Glass and titlebar visuals are on **Windows 11**.
- **Single-File Size:** Self-contained bundling includes the .NET 9 and Windows App SDK runtimes (~239 MB `.exe`, ~93 MB `.zip`).

---

## Build from Source

Prerequisites: **Windows 10/11 (x64)** and **[.NET 9.0 SDK](https://dotnet.microsoft.com/download/dotnet/9.0)**.

```powershell
git clone https://github.com/sandrotonal/pulse.git
cd pulse

dotnet build Pulse.sln -c Release
dotnet test tests\Pulse.Tests\Pulse.Tests.csproj -c Release --no-build
dotnet run --project src/Pulse/Pulse.csproj

# Produce standalone self-contained exe
dotnet publish src/Pulse/Pulse.csproj -c Release -r win-x64 -o ./publish
```

---

## Contributing

Pull requests, bug reports, and feature suggestions are welcome! Fork the repo, create a branch, ensure all 439 tests pass, and open a PR.

## Author & Links

Built by [Ömer Özbay](https://gucluyumhe.dev) ([@sandrotonal](https://github.com/sandrotonal)).

- **Project Showcase:** [gucluyumhe.dev/projects/13](https://gucluyumhe.dev/projects/13)
- **Technical Deep-Dive (Medium):** [Building Pulse: Bringing a Liquid Glass Dynamic Island to Windows with GPU Composition Springs](https://medium.com/dispatch-magazine/building-pulse-bringing-a-liquid-glass-dynamic-island-to-windows-with-gpu-composition-spring-c251b15c9f72)

## License

Distributed under the MIT License. See `LICENSE` for more information. [![Securify Security Status](https://img.shields.io/badge/securify-verified-green?logo=data:image/svg%2bxml;base64,PHN2ZyB4bWxucz0iaHR0cDovL3d3dy53My5vcmcvMjAwMC9zdmciIHZpZXdCb3g9IjAgMCAyNTYgMjU2IiBmaWxsPSIlMjM1OGE2ZmYiPjxwYXRoIGQ9Ik0gMTI4IDE5MiBMIDEyOCAyNTYgTCA2NC41IDI1NiBMIDMyIDIyMyBMIDAgMTkyIEwgMCAxMjggTCA2NCAxMjggWiBNIDI1NiAxOTIgTCAyNTYgMjU2IEwgMTkyLjUgMjU2IEwgMTYwIDIyMyBMIDEyOCAxOTIgTCAxMjggMTI4IEwgMTkyIDEyOCBaIE0gMTI4IDY0IEwgMTI4IDEyOCBMIDY0LjUgMTI4IEwgMzIgOTUgTCAwIDY0IEwgMCAwIEwgNjQgMCBaIE0gMjU2IDY0IEwgMjU2IDEyOCBMIDE5Mi41IDEyOCBMIDE2MCA5NSBMIDEyOCA2NCBMIDEyOCAwIEwgMTkyIDAgWiIvPjwvc3ZnPg==)](https://securify.dev)
