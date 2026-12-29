using PdfDesk.Core.Model;
using PdfDesk.Core.Pdfium;
using PdfDesk.Core.Saving;

namespace PdfDesk.Core.Tests;

/// <summary>Text selection, and marks saved as annotations that can be edited again after reopening.</summary>
public sealed class MarkupTests : IDisposable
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

    private static async Task<WorkingDocument> OpenAsync(string path)
    {
        var document = new WorkingDocument();
        document.Initialize(await document.AddSourceAsync(path), path);
        return document;
    }

    private static Markup Ink(string color = "#FF0000") => new(Guid.NewGuid(), MarkupKind.Ink, color, 4)
    {
        Strokes = [[new(50, 60), new(90, 100), new(150, 70)]],
        Note = "Señal ✓",
    };

    private static async Task<int> AnnotationCountAsync(byte[] bytes)
    {
        return await PdfiumThread.Invoke(() =>
        {
            var (data, document) = PdfiumDocument.Load(bytes, null);
            var page = PdfiumNative.FPDF_LoadPage(document, 0);
            var count = PdfiumNative.FPDFPage_GetAnnotCount(page);
            PdfiumNative.FPDF_ClosePage(page);
            PdfiumNative.FPDF_CloseDocument(document);
            System.Runtime.InteropServices.Marshal.FreeHGlobal(data);
            return count;
        });
    }

    /// <summary>Characters 10 wide and 12 high, from a point, in a direction.</summary>
    private static IEnumerable<PageChar> Line(string text, double x, double y, int quarters = 0) =>
        text.Select((c, i) => new PageChar(c, QuarterFrame.FromFrame(new PdfBox(x + (i * 10), y, x + (i * 10) + 10, y + 12), quarters)));

    private static readonly PageChar[] NewLine = [new('\r', null), new('\n', null)];

    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(3)]
    public void Selection_WorksInEveryTextDirection(int quarters)
    {
        var text = new PageText([.. Line("Hola mundo", 100, 100, quarters), .. NewLine, .. Line("adiós", 100, 120, quarters)]);
        MarkupPoint At(double x, double y) => QuarterFrame.FromFrame(x, y, quarters);

        Assert.Equal(quarters, text.Quarters);
        Assert.Equal(0, text.CaretAt(At(0, 100).X, At(0, 100).Y));
        Assert.Equal(2, text.CaretAt(At(121, 106).X, At(121, 106).Y));
        Assert.Equal(10, text.CaretAt(At(400, 106).X, At(400, 106).Y)); // beside the line: its end
        var word = text.WordAt(At(165, 106).X, At(165, 106).Y);
        Assert.Equal("mundo", text.GetText(word.Start, word.End));
        var line = text.LineAt(At(110, 126).X, At(110, 126).Y);
        Assert.Equal("adiós", text.GetText(line.Start, line.End));
        Assert.Equal("mundo\r\nad", text.GetText(5, 14));

        var boxes = text.GetBoxes(5, 14);
        Assert.Equal(2, boxes.Count);
        Assert.Equal(QuarterFrame.FromFrame(new PdfBox(150, 100, 200, 112), quarters), boxes[0]);
        Assert.False(text.IsOverText(At(300, 106).X, At(300, 106).Y));
    }

    [Fact]
    public void Selection_KeepsColumnsApart()
    {
        var text = new PageText([.. Line("left", 0, 100), .. Line("right", 200, 100)]);
        Assert.Equal(2, text.GetBoxes(0, text.Length).Count);
        Assert.Equal(4, text.CaretAt(60, 106));
    }

    [Fact]
    public async Task Text_OfARealPage_MatchesWhatSearchFinds()
    {
        using var doc = await OpenAsync(TestPdfs.WithTextLinksOutline(_dir, "text.pdf"));
        var source = doc.Sources[0];
        var text = await source.Pdfium.ReadTextAsync(0, source.Geometry[0]);
        Assert.True(text.HasText);
        var all = text.GetText(0, text.Length);
        var word = all.Split([' ', '\r', '\n'], StringSplitOptions.RemoveEmptyEntries)[0];
        var hit = (await source.Pdfium.SearchAsync(0, word, true, false))[0][0];
        var at = source.Geometry[0].UserToBase((hit.X0 + hit.X1) / 2, (hit.Y0 + hit.Y1) / 2);
        var range = text.WordAt(at.X, at.Y);
        Assert.Contains(text.GetText(range.Start, range.End), word);
    }

    [Fact]
    public void Ink_SimplifiesStraightRuns_AndHitsNearTheLine()
    {
        var points = Enumerable.Range(0, 50).Select(i => new MarkupPoint(i, 0)).Append(new MarkupPoint(49, 30)).ToList();
        Assert.Equal(3, InkPath.Simplify(points, 0.3).Count);
        Assert.True(Ink().Hit(70, 80, 2));
        Assert.False(Ink().Hit(70, 100, 2));
    }

    [Theory]
    [InlineData(0)]
    [InlineData(90)]
    [InlineData(180)]
    [InlineData(270)]
    public async Task Marks_AppearWhereTheyWereDrawn_AlsoOnRotatedCroppedPages(int rotate)
    {
        var path = TestPdfs.Blank(_dir, $"blank{rotate}.pdf", 20, 30, 420, 430, rotate);
        foreach (var kind in new[] { MarkupKind.Ink, MarkupKind.Rectangle, MarkupKind.Underline, MarkupKind.Highlight })
        {
            using var doc = await OpenAsync(path);
            var markup = kind == MarkupKind.Ink ? Ink() with { Strokes = [[new(100, 50), new(200, 80)]] }
                : new Markup(Guid.NewGuid(), kind, "#FF0000", 2) { Boxes = [new PdfBox(100, 50, 200, 80)] };
            doc.Apply(s => PageOperations.AddMarkups(s, [(s.Pages[0].Id, markup)]));
            var output = Path.Combine(_dir, $"{kind}{rotate}.pdf");
            PdfExporter.Save(doc.Sources, doc.State, output);

            // Rendered from the file as another program sees it, private data and all.
            var bounds = await RedAsync(File.ReadAllBytes(output));
            Assert.InRange(bounds.Left, 95, 102);
            Assert.InRange(bounds.Right, 197, 205);
            Assert.InRange(bounds.Top, kind == MarkupKind.Underline ? 70 : 46, kind == MarkupKind.Underline ? 80 : 53);
            Assert.InRange(bounds.Bottom, 76, 84);
        }
    }

    [Fact]
    public async Task MarksAndEditableText_CanBeEditedAfterReopening_AlsoWhenThePageWasRotated()
    {
        var output = Path.Combine(_dir, "marks.pdf");
        using (var doc = await OpenAsync(TestPdfs.Blank(_dir, "blank.pdf", 0, 0, 400, 300, 90)))
        {
            var id = doc.State.Pages[0].Id;
            doc.Apply(s => PageOperations.AddMarkups(s, [
                (id, Ink()),
                (id, new Markup(Guid.NewGuid(), MarkupKind.Highlight, "#FFE14D", 0) { Boxes = [new(20, 20, 80, 32)], Text = "marcado", Note = "una nota" }),
                (id, new Markup(Guid.NewGuid(), MarkupKind.Arrow, "#0033CC", 2) { Strokes = [[new(10, 200), new(90, 260)]] })]));
            doc.Apply(s => PageOperations.AddOverlay(s, id, new TextOverlay(Guid.NewGuid(), TextKind.Annotation, 40, 120, 0, "Línea 1\nLínea 2", 14, "#CC0000")));
            PdfExporter.Save(doc.Sources, doc.State, output);
        }

        using var again = await OpenAsync(output);
        Assert.False(again.IsDirty);
        var page = again.State.Pages[0];
        Assert.Equal([MarkupKind.Ink, MarkupKind.Highlight, MarkupKind.Arrow], page.Markups.Select(m => m.Kind));
        Assert.Equal(new MarkupPoint(90, 100), page.Markups[0].Strokes[0][1]);
        Assert.Equal("Señal ✓", page.Markups[0].Note);
        Assert.Equal(("marcado", "una nota", new PdfBox(20, 20, 80, 32)), (page.Markups[1].Text, page.Markups[1].Note, page.Markups[1].Boxes[0]));
        var text = Assert.Single(page.Overlays);
        Assert.Equal(("Línea 1\nLínea 2", 14d, "#CC0000", 40d, 120d, 0), (text.Text, text.FontSize, text.Color, text.X, text.Y, text.Rotation));
        Assert.Null(TestPdfs.RedBounds(await again.Sources[0].Pdfium.RenderAsync(0, 0, 1))); // no longer drawn by PDFium: the app draws them

        // Rotate by a quarter turn, delete all but the ink, and save over the file.
        again.Apply(s => PageOperations.Rotate(s, new HashSet<Guid> { page.Id }, 1));
        again.Apply(s => PageOperations.RemoveMarkup(PageOperations.RemoveMarkup(s, page.Id, page.Markups[1].Id), page.Id, page.Markups[2].Id));
        again.Apply(s => PageOperations.RemoveOverlay(s, page.Id, text.Id));
        PdfExporter.Save(again.Sources, again.State, output);
        Assert.Equal(1, await AnnotationCountAsync(File.ReadAllBytes(output)));

        using var rotated = await OpenAsync(output);
        var point = rotated.State.Pages[0].Markups[0].Strokes[0][0];
        Assert.Equal(new MarkupPoint(400 - 60, 50), point); // (x, y) on the 300 × 400 page, turned clockwise
    }

    [Fact]
    public async Task Marks_ChangedByAnotherProgram_AreLeftAlone()
    {
        using var doc = await OpenAsync(TestPdfs.Blank(_dir, "blank.pdf", 0, 0, 400, 300, 0));
        doc.Apply(s => PageOperations.AddMarkups(s, [(s.Pages[0].Id, Ink())]));
        var bytes = PdfExporter.Build(doc.Sources, doc.State);
        var moved = await PdfiumThread.Invoke(() =>
        {
            var (_, document) = PdfiumDocument.Load(bytes, null);
            var page = PdfiumNative.FPDF_LoadPage(document, 0);
            var annot = PdfiumNative.FPDFPage_GetAnnot(page, 0);
            PdfiumNative.FPDFAnnot_SetRect(annot, new PdfiumNative.RectF { Left = 200, Bottom = 10, Right = 320, Top = 80 });
            PdfiumNative.FPDFPage_CloseAnnot(annot);
            PdfiumNative.FPDF_ClosePage(page);
            var stream = new MemoryStream();
            PdfiumNative.SaveTo(document, stream, PdfiumNative.SaveNoIncremental);
            PdfiumNative.FPDF_CloseDocument(document);
            return stream.ToArray();
        });
        var path = Path.Combine(_dir, "moved.pdf");
        File.WriteAllBytes(path, moved);
        using var again = await OpenAsync(path);
        Assert.Empty(again.State.Pages[0].Markups);
        Assert.Equal(1, await AnnotationCountAsync(PdfExporter.Build(again.Sources, again.State)));
    }

    [Fact]
    public async Task ReopeningAndSaving_DoesNotGrowTheFile()
    {
        var path = TestPdfs.Blank(_dir, "grow.pdf", 0, 0, 400, 300, 0);
        var sizes = new List<long>();
        for (var i = 0; i < 5; i++)
        {
            using var doc = await OpenAsync(path);
            if (i == 0)
            {
                doc.Apply(s => PageOperations.AddMarkups(s, [(s.Pages[0].Id, Ink()), (s.Pages[0].Id, new Markup(Guid.NewGuid(), MarkupKind.Highlight, "#FFE14D", 0) { Boxes = [new(20, 20, 80, 32)] })]));
            }

            PdfExporter.Save(doc.Sources, doc.State, path);
            sizes.Add(new FileInfo(path).Length);
        }

        Assert.InRange(sizes[^1], 0, sizes[1] + 20); // the first save only appends the document information
    }

    [Fact]
    public async Task FlattenForms_KeepsMarksEditable()
    {
        using var doc = await OpenAsync(TestPdfs.Blank(_dir, "blank.pdf", 0, 0, 400, 300, 0));
        doc.Apply(s => PageOperations.SetFlattenForms(PageOperations.AddMarkups(s, [
            (s.Pages[0].Id, new Markup(Guid.NewGuid(), MarkupKind.Highlight, "#FF0000", 0) { Boxes = [new(100, 100, 200, 150)] })]), true));
        var bytes = PdfExporter.Build(doc.Sources, doc.State);
        Assert.Equal(1, await AnnotationCountAsync(bytes));
        Assert.InRange((await RedAsync(bytes)).Left, 98, 102);
    }

    /// <summary>Red area at 1 pixel per point, drawn from the bytes alone.</summary>
    private static async Task<(int Left, int Top, int Right, int Bottom)> RedAsync(byte[] bytes)
    {
        using var pdf = await PdfiumDocument.OpenAsync(bytes);
        var b = await pdf.RenderAsync(0, 0, 1);
        return TestPdfs.RedBounds(b) ?? throw new InvalidOperationException("Nothing red on the page.");
    }
}
