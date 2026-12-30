# Changelog

Notable changes to PdfDesk, newest first. The format follows
[Keep a Changelog](https://keepachangelog.com/en/1.1.0/) and versions follow
[Semantic Versioning](https://semver.org/).

Add each user-facing change under **Unreleased** in the same PR. When releasing, rename
**Unreleased** to the new version and date, then push the tag: the release workflow uses that section
as the release notes and fails if it is missing.

## [Unreleased]

### Changed

- The license and **⋯ › About PdfDesk** show the full name of the copyright holder.

## [0.7.0] - 2026-12-30

### Changed

- **New license**: PdfDesk stays free to use, also commercially inside companies, but its code may no longer
  be modified, reused in other projects or redistributed. Versions up to 0.6.0 keep the MIT License.
  **⋯ › About PdfDesk** shows the license.

## [0.6.0] - 2026-12-29

### Added

- **Spanish**: PdfDesk is shown in Spanish when Windows is, and in English otherwise. **⋯ › Language**
  chooses one or the other.
- **Select and copy text**: drag over it (also across pages), double-click a word, triple-click a line, or
  Ctrl+A; Ctrl+C copies.
- **Highlight, underline and strike through** the selected text in several colors, or drag with the
  **highlighter** (H). All the results of a search can be highlighted at once.
- **Draw on pages**: pen (P) for signing or writing by hand, rectangles and arrows, with color and line
  width. Drag a drawing to move it, Del to delete it.
- **Notes** on any mark, and an **Annotations** tab that lists the marks of the document, jumps to them and
  copies their texts and notes.
- **Edit again after reopening**: editable text, marks and drawings saved by PdfDesk can be changed or deleted
  when the file is opened again. They are standard PDF annotations, so other programs show them too.
- **Paste an image** (Ctrl+V), e.g. a screenshot or a signature, onto the page.
- **Print** (Ctrl+P): all pages, the current one, the selected ones or a range, including unsaved changes.
  Pages keep their real size and are only shrunk when larger than the paper.
- **Duplicate page** (Ctrl+D): copies the selected pages with the text and images added to them.
- **Right-click menu** on the page thumbnails with the page commands.
- **Dark mode**: follows the app mode of Windows, or choose light or dark in **⋯ › Theme**.

### Changed

- New look with the Windows 11 style. Font size, color and the other text box buttons now float over the
  page, and only while a text tool or text box is active.
- The side tabs show icons, to make room for the annotations.
- **Flatten form fields when saving** no longer flattens editable text saved earlier by PdfDesk.

## [0.5.0] - 2026-12-23

### Added

- **Find text** (Ctrl+F): matches are highlighted on the pages; Enter/F3 and Shift+Enter/Shift+F3 move
  between them.
- **Bookmarks** tab next to the page thumbnails, and clickable **links** (pages of the same file; web
  links ask before opening the browser).
- **Images as pages**: open, drop, insert or combine JPG, PNG, BMP, GIF and TIFF files; each becomes a
  page. Photos are kept as they are (no re-compression), turned upright from their EXIF orientation and
  scaled to fit A4.
- **Add image** to a page, e.g. a scanned signature: transparent PNGs stay transparent; drag to move,
  drag the corner to resize, Del to remove.
- **Insert blank page** (⋯ menu), the size of the current page.
- **Add page numbers** (⋯ menu): position, text such as "Page {n} of {N}", first number and size. Each
  number is a normal text box that can be moved, edited or deleted.
- **Export pages as images** (⋯ menu): the selected pages or the current one as PNG or JPG at 150 dpi.
- **Document properties** (⋯ menu): title, author, subject and keywords.
- **Flatten form fields when saving** (⋯ menu): fields and comments become plain page content.

### Changed

- Inserting pages from other files, or repeating a page, no longer drops the form fields, bookmarks
  and document properties of the main file when saving: it is edited in place and only the added pages
  are copied into it.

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
- PDFium updated to chromium/8206 (161.0.8206).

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

[Unreleased]: https://github.com/Miguel897/pdfdesk/compare/v0.7.0...HEAD
[0.7.0]: https://github.com/Miguel897/pdfdesk/compare/v0.6.0...v0.7.0
[0.6.0]: https://github.com/Miguel897/pdfdesk/compare/v0.5.0...v0.6.0
[0.5.0]: https://github.com/Miguel897/pdfdesk/compare/v0.4.1...v0.5.0
[0.4.1]: https://github.com/Miguel897/pdfdesk/compare/v0.4.0...v0.4.1
[0.4.0]: https://github.com/Miguel897/pdfdesk/compare/v0.3.0...v0.4.0
[0.3.0]: https://github.com/Miguel897/pdfdesk/compare/v0.2.0...v0.3.0
[0.2.0]: https://github.com/Miguel897/pdfdesk/compare/v0.1.1...v0.2.0
[0.1.1]: https://github.com/Miguel897/pdfdesk/compare/v0.1.0...v0.1.1
[0.1.0]: https://github.com/Miguel897/pdfdesk/releases/tag/v0.1.0
