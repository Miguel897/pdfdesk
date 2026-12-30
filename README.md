# PdfDesk

**English** · [Español](README.es.md)

A small, fast Windows app for everyday PDF chores: view, search, reorder, combine, mark up, fill in forms and sign.
Nothing leaves your PC, and nothing is written until you click **Save**.

[![CI](https://github.com/Miguel897/pdfdesk/actions/workflows/ci.yml/badge.svg)](https://github.com/Miguel897/pdfdesk/actions/workflows/ci.yml)
[![Latest release](https://img.shields.io/github/v/release/Miguel897/pdfdesk)](https://github.com/Miguel897/pdfdesk/releases/latest)
[![License: free to use](https://img.shields.io/badge/license-free%20to%20use-blue)](LICENSE)
[![Roadmap](https://img.shields.io/badge/roadmap-GitHub%20Project-blue)](https://github.com/users/Miguel897/projects/2)

![PdfDesk showing a report with page thumbnails](docs/images/viewer.png)

- **View** PDFs with smooth continuous scrolling, zoom and thumbnails; **find text** (Ctrl+F); jump through **bookmarks** and follow **links**.
- **Reorder** pages by dragging thumbnails (multi-select with Ctrl/Shift), **rotate**, **duplicate** and **delete** pages, with undo/redo.
- **Combine** the PDFs and images of a folder: tick files, sort by name (`2` before `10`), date or by hand, then fine-tune page by page before saving.
- **Insert** pages from other PDFs or **images** (JPG, PNG…: one page each, photos kept as they are) by dropping files onto the thumbnail strip, or insert a **blank page**.
- **Extract** selected pages to a new PDF, **split** a document into one PDF per page, or **export pages as PNG/JPG images** (⋯ menu).
- **Add page numbers** ("Page 1 of 12", any corner) and edit the **document properties** (title, author…).
- **Fill in forms**:
  - **Text** draws typed text into the page (looks the same in every viewer).
  - **Editable text** saves it as a standard annotation that Acrobat, Edge, etc. can still move and edit.
  - **Image** places a picture on the page, e.g. a scanned signature (transparent PNGs stay transparent); drag to move, corner to resize.
  - Fillable PDFs: text fields and checkboxes are highlighted and can be typed into or ticked. Optionally **flatten** them when saving so they can no longer be changed.
- **Select and copy** text, **highlight**, **underline** or **strike through** it, and add **notes**; a tab lists all the annotations.
- **Draw** with the pen (or sign by hand), rectangles and arrows. Marks are standard PDF annotations and can be edited again after reopening the file.
- **Print** all pages, the selected ones or a range (Ctrl+P), unsaved changes included.
- In **English and Spanish** (follows Windows, or ⋯ › Language), with **light and dark** themes.
- Opens password-protected PDFs (asks for the password).

| Fill in forms | Combine the PDFs of a folder |
|---|---|
| ![Filling in a form's fields](docs/images/forms.png) | ![The Combine dialog listing the PDFs of a folder](docs/images/combine.png) |
| **Highlight, draw and add notes** | **Find text and jump through bookmarks** |
| ![Highlights, a rectangle, an arrow and a note on a page, with the annotations tab open](docs/images/annotations.png) | ![Matches of a search highlighted on the page, with the bookmarks tab open](docs/images/find.png) |
| **Sign with an image of your signature** | **Dark theme** |
| ![A scanned signature placed on the signature line of a form](docs/images/signature.png) | ![PdfDesk with the dark theme](docs/images/dark.png) |

The screenshots use fictional sample documents.

## Download

Get `PdfDesk.exe` from the [latest release](https://github.com/Miguel897/pdfdesk/releases/latest).
It is a single self-contained file: no installer, no .NET install, no admin rights.
Free for personal and business use ([license](#license)).

Requirements: Windows 10/11 x64.

The exe is not code-signed, so SmartScreen may warn on first start (**More info › Run anyway**).

### Verify the download

Each release lists the SHA-256 checksum in `SHA256SUMS.txt`. In PowerShell, in the download folder:

```powershell
(Get-FileHash .\PdfDesk.exe -Algorithm SHA256).Hash.ToLower()
```

The result must match the value in `SHA256SUMS.txt`. Releases also carry a GitHub build provenance
attestation, which proves the exe was built by this repository's release workflow from the tagged
source. With the [GitHub CLI](https://cli.github.com/):

```powershell
gh attestation verify .\PdfDesk.exe --repo Miguel897/pdfdesk
```

### Open PDFs from Explorer

In PdfDesk: **⋯ › Show PdfDesk in "Open with"**. Then in Explorer right-click a PDF ›
**Open with › Choose another app › PdfDesk** and tick **Always** if you want it as the default.
This is registered for your user only (no admin). If you move `PdfDesk.exe`, use the menu item again.

## Using it

| Action | How |
|---|---|
| Open | Ctrl+O, drop a PDF on the window, or Explorer "Open with" |
| Save / Save as a copy | Ctrl+S / Ctrl+Shift+S (a combined document asks for a name on first save) |
| Print | Ctrl+P |
| Select text | Drag, double-click (word), triple-click (line), Ctrl+A; Ctrl+C copies |
| Mark the selected text | H highlight, U underline, K strike through |
| Highlighter / pen | H / P |
| Paste an image | Ctrl+V |
| Undo / Redo | Ctrl+Z / Ctrl+Y |
| Move pages | Drag thumbnails, or Alt+↑ / Alt+↓ |
| Rotate / duplicate / delete pages | Toolbar buttons, Ctrl+D, Del, or right-click a thumbnail (selected pages, or the current page) |
| Add pages from other PDFs | Drop files onto the thumbnail strip at the wanted position, or drop them on the page to append |
| Text tool / Editable text tool | T / Shift+T, then click on a page and type. Esc finishes |
| Move a text box | Drag the blue handle on its left |
| Navigate | PgUp / PgDn, Home / End, or type a page number in the status bar |
| Zoom | Ctrl+wheel, Ctrl+plus / Ctrl+minus, Ctrl+0; fit width / fit page in the status bar |
| All shortcuts | F1, or ⋯ › Keyboard shortcuts |

Good to know:

- Save writes to a temporary file first and then replaces the target, so a failed save never damages the file.
- Saving a document that came from one file keeps its form fields, bookmarks and metadata. A combined
  document is assembled page by page: filled-in values stay visible, but form fields are no longer
  interactive and bookmarks are dropped.
- Saved copies of password-protected PDFs are not password-protected.
- **Editable text**, marks and drawings can be edited again after reopening the file, unless another program
  changed them. **Text** becomes part of the page: it stays editable only until you close the document.

## Privacy

PdfDesk works entirely offline. It has no telemetry, makes no network connections and needs no
account. Your files never leave your PC. The only things it writes besides your PDFs are listed below.

## Where data is stored

| What | Where |
|---|---|
| Settings (window, recent files, text defaults) | `%APPDATA%\PdfDesk\settings.json` |
| Log (7 days) | `%LOCALAPPDATA%\PdfDesk\logs` (⋯ › Open log folder) |
| "Open with" registration | `HKCU\Software\Classes\PdfDesk.pdf`, `HKCU\Software\Classes\Applications\PdfDesk.exe` |

## Build

Notes for the maintainer. The source is published so that anyone can review it; the [license](#license) does
not allow modifying or reusing it.

Requires the .NET 10 SDK.

```powershell
dotnet build PdfDesk.slnx
dotnet test PdfDesk.slnx
dotnet run --project src/PdfDesk.App -- "C:\path\file.pdf"

# Single self-contained exe in .\publish (~66 MB)
dotnet publish src/PdfDesk.App -c Release -r win-x64 -o publish
```

Package versions are pinned centrally in `Directory.Packages.props` and locked in `packages.lock.json`
(CI restores in locked mode). After changing a package, run `dotnet restore --force-evaluate`.

### Releasing

The version comes from git tags ([MinVer](https://github.com/adamralph/minver)); there is no version
number to edit. Untagged builds get a pre-release version such as `0.1.2-alpha.0.3`.

1. In [CHANGELOG.md](CHANGELOG.md), rename **Unreleased** to the new version and date (in a PR).
2. Tag that commit on `main` and push the tag: `git tag v1.0.0 && git push origin v1.0.0`.

The release workflow tests, publishes `PdfDesk.exe` and creates the GitHub release. The release notes
are the version's CHANGELOG section followed by GitHub's generated list of PRs (dependency bumps
excluded). Tags with a suffix such as `v1.1.0-beta.1` become pre-releases.

## Project layout

```
src/PdfDesk.Core      document model, PDFium interop (rendering and saving), combine, settings
src/PdfDesk.App       WPF app (MVVM): main window, combine dialog, Open-with registration
tests/PdfDesk.Core.Tests  xUnit; test PDFs are generated in code
docs/PRD.md           requirements and design decisions
```

Rendering and saving use [PDFium](https://pdfium.googlesource.com/pdfium/) (Chrome's PDF engine, via
`bblanchon.PDFium.Win32`), which is permissively licensed.

## License

PdfDesk is free to use, also **commercially inside companies**, but it is not open source: the code may be
read, not modified, reused in other projects or redistributed. See [LICENSE](LICENSE) for the exact terms.
Versions up to 0.6.0 were published under the MIT License and keep it.

PdfDesk.exe bundles PDFium, CommunityToolkit.Mvvm and the .NET runtime. Their licenses are
in [THIRD-PARTY-NOTICES.txt](THIRD-PARTY-NOTICES.txt), also shown in the app under **⋯ › About PdfDesk**.
