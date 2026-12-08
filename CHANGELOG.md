# Changelog

Notable changes to PdfDesk, newest first. The format follows
[Keep a Changelog](https://keepachangelog.com/en/1.1.0/) and versions follow
[Semantic Versioning](https://semver.org/).

Add each user-facing change under **Unreleased** in the same PR. When releasing, rename
**Unreleased** to the new version and date, then push the tag: the release workflow uses that section
as the release notes and fails if it is missing.

## [Unreleased]

### Changed

- Saving now uses PDFium, the engine PdfDesk already uses to show PDFs, instead of PDFsharp. PDFsharp
  6.5 and later is no longer MIT-licensed, and one engine for viewing and saving means what you see is
  what gets saved.
- Filled-in form fields keep the look PDFium draws for them instead of asking every viewer to redraw
  them, so they look the same in PdfDesk, Chrome and Edge. Field borders thinner than 1 pt
  are drawn without a border.
- Flattened text uses the standard Helvetica font when every character fits its character set (á, ñ,
  €, …), so the saved file stays small; other text (Ω, Č, →, …) embeds Arial as before.
- Text annotations keep their text, colour and size for other viewers to edit, and their look is
  drawn from Arial's outlines, so they appear the same in every viewer.
- An encrypted PDF saved on its own keeps its form fields, bookmarks and metadata (it is still saved
  without the password).
- Files that PDFsharp could not read but PdfDesk could show can now be saved.

### Fixed

- **About › Third-party notices** now lists the components bundled with the current PDFium build
  (adds Google Highway) and no longer repeats part of the FreeType license.

## [0.4.1] - 2026-10-17

### Added

- Releases include `SHA256SUMS.txt` and a GitHub build provenance attestation, so downloads can
  be verified (see README › Verify the download).

## [0.4.0] - 2026-10-17

### Added

- **⋯ › Extract pages to new PDF…** saves the selected pages (or the current page) as a new file, and
  **⋯ › Split into one PDF per page…** saves every page as its own file. The open document is not changed.
- **F1** (or ⋯ › Keyboard shortcuts) lists all keyboard and mouse shortcuts.
- README links to the public [roadmap](https://github.com/users/Miguel897/projects/2).

## [0.3.0] - 2026-10-17

### Changed

- The project moved to [github.com/Miguel897/pdfdesk](https://github.com/Miguel897/pdfdesk); links in
  the app point there. Old links redirect.
- README with screenshots; bug report and feature request forms; security policy.

### Fixed

- Combine dialog: file names are aligned with the other columns, and rows are no taller than needed.

## [0.2.0] - 2026-10-17

### Added

- App icon.
- **⋯ › About PdfDesk**: version, privacy statement, links, and third-party license notices.

## [0.1.1] - 2026-10-17

### Security

- Updated the bundled `System.Security.Cryptography.Pkcs` library to 10.0.13, fixing
  [GHSA-846f-f764-76mx](https://github.com/advisories/GHSA-846f-f764-76mx) (high) and
  [GHSA-2fmv-rv2c-59x7](https://github.com/advisories/GHSA-2fmv-rv2c-59x7) (moderate).
  Updating from 0.1.0 is recommended.

## [0.1.0] - 2026-10-13

First release.

### Added

- View PDFs with continuous scrolling, zoom and thumbnails.
- Reorder pages by dragging thumbnails, rotate and delete pages, with undo/redo.
- Combine the PDFs of a folder, and insert pages from other PDFs by dropping files.
- Fill in forms: drawn-in text, editable text annotations, and fillable PDF fields.
- Open password-protected PDFs.
- Optional "Open with" registration in Explorer.

[Unreleased]: https://github.com/Miguel897/pdfdesk/compare/v0.4.1...HEAD
[0.4.1]: https://github.com/Miguel897/pdfdesk/compare/v0.4.0...v0.4.1
[0.4.0]: https://github.com/Miguel897/pdfdesk/compare/v0.3.0...v0.4.0
[0.3.0]: https://github.com/Miguel897/pdfdesk/compare/v0.2.0...v0.3.0
[0.2.0]: https://github.com/Miguel897/pdfdesk/compare/v0.1.1...v0.2.0
[0.1.1]: https://github.com/Miguel897/pdfdesk/compare/v0.1.0...v0.1.1
[0.1.0]: https://github.com/Miguel897/pdfdesk/releases/tag/v0.1.0
