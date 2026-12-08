using PdfDesk.Core.Images;
using PdfDesk.Core.Model;
using PdfDesk.Core.Pdfium;
using PdfDesk.Core.Saving;

namespace PdfDesk.Core.Tests;

/// <summary>Images as pages, stamps, blank pages, page numbers, document info, flattening, search, links and outline.</summary>
public sealed class FeatureTests : IDisposable
{
    private readonly string _dir = TestPdfs.TempDir();

    public void Dispose()
    {
        try
        {
            Directory.Delete(_dir, recursive: true);
        }
        catch (IOException)
        {
        }
    }

    private static async Task<WorkingDocument> OpenAsync(params string[] paths)
    {
        var document = new WorkingDocument();
        var pages = new List<PageItem>();
        foreach (var path in paths)
        {
            pages.AddRange(await document.AddSourceAsync(path));
        }

        document.Initialize(pages, paths.Length == 1 ? paths[0] : null);
        return document;
    }

    private string Save(WorkingDocument doc, string name)
    {
        var output = Path.Combine(_dir, name);
        PdfExporter.Save(doc.Sources, doc.State, output);
        return output;
    }

    [Fact]
    public async Task Jpeg_OpensAsOnePage_SizedByItsDpi_AndIsEmbeddedWithoutReencoding()
    {
        var jpg = TestPdfs.Image(_dir, "photo.jpg", 300, 200, dpi: 150);
        using var doc = await OpenAsync(jpg);
        Assert.Equal(SourceKind.Image, doc.Sources[0].Kind);
        Assert.Equal([(144.0, 96.0)], doc.Sources[0].Pdfium.PageSizes.Select(s => (Math.Round(s.Width, 2), Math.Round(s.Height, 2))));

        var output = Save(doc, "photo.pdf");
        var saved = File.ReadAllBytes(output);
        Assert.True(saved.AsSpan().IndexOf(File.ReadAllBytes(jpg)) >= 0, "the JPEG was re-encoded");
        Assert.NotNull(await TestPdfs.RedBoundsAsync(output));
    }

    [Fact]
    public void LargePhoto_IsScaledDownToFitA4()
    {
        var image = ImageFile.Load(TestPdfs.Image(_dir, "big.jpg", 4000, 3000, dpi: 72));
        var (width, height) = image.PageSize();
        Assert.Equal(595.28, height, 2);
        Assert.True(width <= 841.89, $"width {width}");
    }

    [Fact]
    public async Task ExifOrientation_TurnsThePageUpright()
    {
        var jpg = TestPdfs.Image(_dir, "portrait.jpg", 300, 200, dpi: 96, orientation: 6);
        using var doc = await OpenAsync(jpg);
        var (w, h) = doc.Sources[0].Pdfium.PageSizes[0];
        Assert.Equal((150.0, 225.0), (Math.Round(w, 2), Math.Round(h, 2)));
    }

    [Theory]
    [InlineData(0, 100, 150, 149, 199)]
    [InlineData(1, 50, 150, 99, 199)]
    public async Task ImageStamp_IsDrawnInItsBox_WithTransparency(int rotation, int left, int top, int right, int bottom)
    {
        var page = TestPdfs.Blank(_dir, "blank.pdf", 0, 0, 595, 842, 0);
        var png = ImageFile.Load(TestPdfs.Image(_dir, "sign.png", 100, 50)); // left half red, right half transparent
        using var doc = await OpenAsync(page);
        var stamp = new ImageOverlay(Guid.NewGuid(), 100, 150, 100, 50, rotation, png);
        doc.Apply(s => PageOperations.AddImage(s, s.Pages[0].Id, stamp));
        var output = Save(doc, $"stamp-{rotation}.pdf");

        var bounds = await TestPdfs.RedBoundsAsync(output);
        Assert.True(bounds.HasValue, "no image drawn");
        var (l, t, r, b) = bounds.Value;
        Assert.True(Math.Abs(l - left) <= 2 && Math.Abs(t - top) <= 2 && Math.Abs(r - right) <= 2 && Math.Abs(b - bottom) <= 2,
            $"bounds {bounds}, expected {(left, top, right, bottom)}");
    }

    [Fact]
    public async Task BlankPage_IsInsertedAndSaved()
    {
        using var doc = await OpenAsync(TestPdfs.Numbered(_dir, "a.pdf", 2));
        var blank = await doc.AddBlankPageAsync(200, 300);
        doc.Apply(s => PageOperations.Insert(s, 1, [blank]));
        var output = Save(doc, "with-blank.pdf");
        Assert.Equal([(300.0, 500.0), (200.0, 300.0), (310.0, 500.0)], await TestPdfs.PageSizesAsync(output));
    }

    [Fact]
    public async Task AddingPagesFromOtherSources_KeepsFormFieldsAndBookmarksOfTheMainFile()
    {
        using var doc = await OpenAsync(TestPdfs.Form(_dir, "form.pdf"));
        var source = doc.Sources[0];
        doc.Apply(s => PageOperations.SetFormValue(s, new FieldKey(source.Id, "person.name"), "Ana", ""));
        var blank = await doc.AddBlankPageAsync(200, 300);
        doc.Apply(s => PageOperations.Insert(s, 0, [blank]));
        var output = Save(doc, "form-plus-blank.pdf");

        using var reopened = await OpenAsync(output);
        Assert.Equal([(200.0, 300.0), (400.0, 400.0), (595.0, 842.0)], reopened.Sources[0].Pdfium.PageSizes);
        var name = Assert.Single(reopened.Sources[0].FormFields, f => f.Name == "person.name");
        Assert.Equal(("Ana", 1), (name.Value, name.PageIndex));

        using var outlined = await OpenAsync(TestPdfs.WithTextLinksOutline(_dir, "outline.pdf"), TestPdfs.Numbered(_dir, "one.pdf", 1));
        using var saved = await OpenAsync(Save(outlined, "outline-combined.pdf"));
        Assert.Equal("Chapter 1", Assert.Single(saved.Sources[0].Outline).Title);
    }

    [Fact]
    public async Task RepeatedPages_AreCopied()
    {
        using var doc = await OpenAsync(TestPdfs.Numbered(_dir, "a.pdf", 3));
        var sourceId = doc.Sources[0].Id;
        doc.Apply(s => PageOperations.Insert(s, 2, [PageItem.Create(sourceId, 0)]));
        var output = Save(doc, "repeated.pdf");
        Assert.Equal([300.0, 310.0, 300.0, 320.0], (await TestPdfs.PageSizesAsync(output)).Select(p => p.Width));
    }

    [Fact]
    public async Task PageNumbers_AreAddedAtTheBottomCentre_OfEveryPage()
    {
        using var doc = await OpenAsync(TestPdfs.Blank(_dir, "blank.pdf", 0, 0, 595, 842, 0));
        var options = new PageNumberOptions(NumberPosition.BottomCenter, "Page {n} of {N}", 1, 12, "#FF0000");
        doc.Apply(s => PageNumbering.Apply(s, options, _ => (595, 842), (text, size) => text.Length * size * 0.5));
        Assert.Equal("Page 1 of 1", Assert.Single(doc.State.Pages[0].Overlays).Text);

        var (left, top, right, bottom) = (await TestPdfs.RedBoundsAsync(Save(doc, "numbered.pdf")))!.Value;
        Assert.InRange((left + right) / 2.0, 280, 315);
        Assert.InRange(bottom, 800, 842 - 18);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(3)]
    public void DisplayedToBase_InvertsTheUsersRotation(int quarters)
    {
        const double w = 200, h = 300;
        foreach (var (bx, by) in new[] { (0.0, 0.0), (w, 0.0), (20.0, 50.0) })
        {
            // Clockwise rotation of the base page as displayed.
            var (dx, dy) = quarters switch
            {
                0 => (bx, by),
                1 => (h - by, bx),
                2 => (w - bx, h - by),
                _ => (by, w - bx),
            };
            Assert.Equal((bx, by), PageNumbering.DisplayedToBase(w, h, quarters, dx, dy));
        }
    }

    [Fact]
    public async Task DocumentInfo_IsSetAndCleared()
    {
        var path = TestPdfs.Numbered(_dir, "a.pdf", 1, title: "Old title");
        using var doc = await OpenAsync(path);
        Assert.Equal("Old title", doc.Sources[0].Info.Title);
        doc.Apply(s => PageOperations.SetInfo(s, new DocumentInfo("New title", "Ana", "", "")));
        using (var saved = await OpenAsync(Save(doc, "info.pdf")))
        {
            Assert.Equal(new DocumentInfo("New title", "Ana", "", ""), saved.Sources[0].Info);
        }

        doc.Apply(s => PageOperations.SetInfo(s, DocumentInfo.Empty));
        using var cleared = await OpenAsync(Save(doc, "cleared.pdf"));
        Assert.Equal("", cleared.Sources[0].Info.Title);
    }

    [Fact]
    public async Task FlattenForms_KeepsTheValuesVisible_ButRemovesTheFields()
    {
        using var doc = await OpenAsync(TestPdfs.Form(_dir, "form.pdf"));
        var source = doc.Sources[0];
        doc.Apply(s => PageOperations.SetFormValue(s, new FieldKey(source.Id, "person.name"), "Ana Flat", ""));
        doc.Apply(s => PageOperations.SetFlattenForms(s, true));
        var output = Save(doc, "flat.pdf");

        using var reopened = await OpenAsync(output);
        Assert.Empty(reopened.Sources[0].FormFields);
        Assert.True(await TestPdfs.CountDarkPixelsAsync(output, 0, 50, 80, 250, 100) > 20, "value not drawn");
    }

    [Fact]
    public async Task Search_FindsEachOccurrence_WithItsPosition()
    {
        using var doc = await OpenAsync(TestPdfs.WithTextLinksOutline(_dir, "text.pdf"));
        var pdfium = doc.Sources[0].Pdfium;

        var hits = await pdfium.SearchAsync(0, "hello", matchCase: false, wholeWord: false);
        Assert.Equal(2, hits.Count);
        var first = Assert.Single(hits[0]);
        Assert.InRange(first.X0, 48, 53);
        Assert.InRange(first.Y0, 295, 305);

        Assert.Single(await pdfium.SearchAsync(0, "hello", matchCase: true, wholeWord: false));
        Assert.Empty(await pdfium.SearchAsync(0, "hell", matchCase: false, wholeWord: true));
        Assert.Empty(await pdfium.SearchAsync(1, "hello", matchCase: false, wholeWord: false));
    }

    [Fact]
    public async Task LinksAndOutline_AreRead()
    {
        using var doc = await OpenAsync(TestPdfs.WithTextLinksOutline(_dir, "text.pdf"));
        var source = doc.Sources[0];

        Assert.Equal(2, source.Links.Count);
        Assert.Contains(source.Links, l => l.TargetPageIndex == 1 && l.Uri is null && l.Rect.Y0 == 295);
        Assert.Contains(source.Links, l => l.Uri == "https://example.com/" && l.TargetPageIndex is null);

        var chapter = Assert.Single(source.Outline);
        Assert.Equal(("Chapter 1", 0), (chapter.Title, chapter.PageIndex));
        var section = Assert.Single(chapter.Children);
        Assert.Equal(("Section", 1), (section.Title, section.PageIndex));
    }

    [Fact]
    public async Task FolderScanner_ListsImagesAsOnePage()
    {
        var folder = Path.Combine(_dir, "scan");
        Directory.CreateDirectory(folder);
        TestPdfs.Numbered(folder, "a.pdf", 2);
        TestPdfs.Image(folder, "b.png", 20, 10);
        File.WriteAllText(Path.Combine(folder, "c.jpg"), "not an image");
        File.WriteAllText(Path.Combine(folder, "notes.txt"), "ignored");

        var items = await Combine.FolderScanner.ScanAsync(folder, includeSubfolders: false);

        Assert.Equal(["a.pdf", "b.png", "c.jpg"], items.Select(i => i.FileName));
        Assert.Equal((1, null), (items[1].PageCount, items[1].Problem));
        Assert.Equal("not a readable image", items[2].Problem);
    }

    [Fact]
    public async Task Build_ReturnsTheDocumentInMemory()
    {
        using var doc = await OpenAsync(TestPdfs.Numbered(_dir, "a.pdf", 3));
        doc.Apply(s => PageOperations.Delete(s, new HashSet<Guid> { s.Pages[0].Id }));
        var bytes = PdfExporter.Build(doc.Sources, doc.State);
        using var built = await PdfiumDocument.OpenAsync(bytes);
        Assert.Equal(2, built.PageCount);
    }
}
