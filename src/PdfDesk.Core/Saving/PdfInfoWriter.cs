using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;

namespace PdfDesk.Core.Saving;

/// <summary>
/// Sets document information keys on a PDF written by PDFium's FPDF_SaveAsCopy (PDFium has no API
/// for it) as one incremental update (ISO 32000-1 §7.5.6): the changed /Info dictionary is appended
/// with a new xref section and a trailer with /Prev. The bytes PDFium wrote are not touched. Keys
/// already in /Info are kept unless replaced (an empty value removes a key); without an /Info a new one is created.
/// Supports what FPDF_SaveAsCopy writes: a classic xref table, objects not inside object streams.
/// </summary>
internal static partial class PdfInfoWriter
{
    private static readonly HashSet<string> DateKeys = ["CreationDate", "ModDate"];

    /// <summary>Appends the update to <paramref name="pdf"/>, which holds the whole file.</summary>
    public static void Apply(MemoryStream pdf, IReadOnlyDictionary<string, string> info)
    {
        var bytes = pdf.ToArray();
        var text = Encoding.Latin1.GetString(bytes); // 1 byte = 1 char: indexes are file offsets
        var startxref = StartXrefRegex().Match(text, Math.Max(0, text.Length - 1024));
        if (!startxref.Success)
        {
            throw new InvalidDataException("startxref not found.");
        }

        var prevXref = int.Parse(startxref.Groups[1].Value, CultureInfo.InvariantCulture);
        var offsets = ReadXrefTable(text, prevXref);
        var trailerStart = text.IndexOf("trailer", prevXref, StringComparison.Ordinal);
        var trailer = ReadDict(text, text.IndexOf("<<", trailerStart, StringComparison.Ordinal)).Text;
        var size = int.Parse(SizeRegex().Match(trailer).Groups[1].Value, CultureInfo.InvariantCulture);
        var root = RefRegex("Root").Match(trailer);
        if (!root.Success)
        {
            throw new InvalidDataException("Trailer has no /Root.");
        }

        var changed = new SortedDictionary<int, string>(); // object number -> new "<<...>>"
        var nextObject = size;

        // Document information.
        // An empty value removes the key.
        var infoEntries = info
            .Select(kv => (kv.Key, kv.Value.Length == 0 ? "" : DateKeys.Contains(kv.Key) ? AsciiHex(kv.Value) : TextHex(kv.Value))).ToList();
        var infoRef = RefRegex("Info").Match(trailer);
        int infoNumber;
        if (infoRef.Success && offsets.TryGetValue(int.Parse(infoRef.Groups[1].Value, CultureInfo.InvariantCulture), out var infoOffset))
        {
            infoNumber = int.Parse(infoRef.Groups[1].Value, CultureInfo.InvariantCulture);
            changed[infoNumber] = SetKeys(ReadObjectDict(text, infoOffset), infoEntries);
        }
        else
        {
            infoNumber = nextObject++;
            changed[infoNumber] = SetKeys("<<>>", infoEntries);
        }

        // Write the update: objects, xref (one subsection per object, plus the free-list head), trailer.
        var update = new StringBuilder("\n");
        var written = new List<(int Number, int Offset)>();
        foreach (var (number, dict) in changed)
        {
            written.Add((number, bytes.Length + update.Length));
            update.Append(CultureInfo.InvariantCulture, $"{number} 0 obj\n{dict}\nendobj\n");
        }

        var xrefOffset = bytes.Length + update.Length;
        update.Append("xref\n0 1\n0000000000 65535 f\r\n");
        foreach (var (number, offset) in written)
        {
            update.Append(CultureInfo.InvariantCulture, $"{number} 1\n{offset:D10} 00000 n\r\n");
        }

        var id = IdRegex().Match(trailer);
        var firstId = id.Success ? id.Groups[1].Value : Convert.ToHexString(RandomNumberGenerator.GetBytes(16));
        update.Append(CultureInfo.InvariantCulture,
            $"trailer\n<</Size {nextObject} /Root {root.Groups[1].Value} {root.Groups[2].Value} R /Info {infoNumber} 0 R /Prev {prevXref} ");
        update.Append(CultureInfo.InvariantCulture,
            $"/ID[<{firstId}><{Convert.ToHexString(RandomNumberGenerator.GetBytes(16))}>]>>\nstartxref\n{xrefOffset}\n%%EOF\n");

        pdf.Seek(0, SeekOrigin.End);
        pdf.Write(Encoding.Latin1.GetBytes(update.ToString()));
    }

    /// <summary>PDF date string, e.g. D:20261208153000+01'00'.</summary>
    public static string Date(DateTimeOffset when)
    {
        var offset = when.Offset;
        var sign = offset < TimeSpan.Zero ? '-' : '+';
        return string.Create(CultureInfo.InvariantCulture,
            $"D:{when:yyyyMMddHHmmss}{sign}{Math.Abs(offset.Hours):D2}'{Math.Abs(offset.Minutes):D2}'");
    }

    /// <summary>Object number -> byte offset, from a classic xref table (in-use entries only).</summary>
    private static Dictionary<int, int> ReadXrefTable(string pdf, int at)
    {
        if (string.CompareOrdinal(pdf, at, "xref", 0, 4) != 0)
        {
            throw new NotSupportedException("The last xref section is not a classic xref table.");
        }

        var offsets = new Dictionary<int, int>();
        var lines = pdf[(at + 4)..pdf.IndexOf("trailer", at, StringComparison.Ordinal)]
            .Split(['\r', '\n'], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        for (var i = 0; i < lines.Length;)
        {
            var header = lines[i++].Split(' ');
            var (first, count) = (int.Parse(header[0], CultureInfo.InvariantCulture), int.Parse(header[1], CultureInfo.InvariantCulture));
            for (var n = 0; n < count; n++, i++)
            {
                var entry = lines[i].Split(' ');
                if (entry[2] == "n")
                {
                    offsets[first + n] = int.Parse(entry[0], CultureInfo.InvariantCulture);
                }
            }
        }

        return offsets;
    }

    private static string ReadObjectDict(string pdf, int objectOffset)
    {
        var obj = pdf.IndexOf("obj", objectOffset, StringComparison.Ordinal);
        var start = pdf.IndexOf("<<", obj, StringComparison.Ordinal);
        if (obj < 0 || start < 0 || start > pdf.IndexOf("endobj", obj, StringComparison.Ordinal))
        {
            throw new InvalidDataException($"No dictionary at offset {objectOffset}.");
        }

        return ReadDict(pdf, start).Text;
    }

    /// <summary>The balanced "&lt;&lt;...&gt;&gt;" starting at <paramref name="start"/>, skipping strings.</summary>
    private static (int Start, string Text) ReadDict(string s, int start)
    {
        var depth = 0;
        for (var i = start; i < s.Length; i++)
        {
            switch (s[i])
            {
                case '(': // literal string, with nesting and escapes
                    for (var parens = 1; parens > 0 && ++i < s.Length;)
                    {
                        if (s[i] == '\\') i++;
                        else if (s[i] == '(') parens++;
                        else if (s[i] == ')') parens--;
                    }

                    break;
                case '<' when i + 1 < s.Length && s[i + 1] == '<':
                    depth++;
                    i++;
                    break;
                case '<': // hex string
                    i = s.IndexOf('>', i);
                    break;
                case '>' when i + 1 < s.Length && s[i + 1] == '>':
                    depth--;
                    i++;
                    if (depth == 0)
                    {
                        return (start, s[start..(i + 1)]);
                    }

                    break;
            }
        }

        throw new InvalidDataException("Unbalanced dictionary.");
    }

    /// <summary>Sets top-level keys of a dictionary: existing entries are replaced, new ones appended, empty values removed.</summary>
    private static string SetKeys(string dict, IEnumerable<(string Key, string Value)> entries)
    {
        var body = dict[2..^2];
        foreach (var (key, value) in entries)
        {
            if (FindTopLevelKey(body, key) is var (keyStart, valueEnd) && keyStart >= 0)
            {
                body = body[..keyStart] + body[valueEnd..];
            }

            if (value.Length > 0)
            {
                body = body.TrimEnd() + $" /{key} {value}";
            }
        }

        return "<<" + body + " >>";
    }

    /// <summary>Span of "/Key value" at nesting depth 0, or (-1, -1).</summary>
    private static (int Start, int End) FindTopLevelKey(string body, string key)
    {
        for (var i = 0; i < body.Length; i++)
        {
            switch (body[i])
            {
                case '(':
                    for (var parens = 1; parens > 0 && ++i < body.Length;)
                    {
                        if (body[i] == '\\') i++;
                        else if (body[i] == '(') parens++;
                        else if (body[i] == ')') parens--;
                    }

                    break;
                case '<' when i + 1 < body.Length && body[i + 1] == '<':
                    i += ReadDict(body, i).Text.Length - 1;
                    break;
                case '<':
                    i = body.IndexOf('>', i);
                    break;
                case '[':
                    for (var depth = 1; depth > 0 && ++i < body.Length;)
                    {
                        if (body[i] == '[') depth++;
                        else if (body[i] == ']') depth--;
                    }

                    break;
                case '/':
                    var nameEnd = i + 1;
                    while (nameEnd < body.Length && !IsDelimiter(body[nameEnd])) nameEnd++;
                    if (body[(i + 1)..nameEnd] == key)
                    {
                        var valueEnd = ValueEnd(body, nameEnd);
                        return (i, valueEnd);
                    }

                    // Skip this key's value so a value that is a name is not taken for a key.
                    i = ValueEnd(body, nameEnd) - 1;
                    break;
            }
        }

        return (-1, -1);
    }

    private static int ValueEnd(string body, int from)
    {
        var i = from;
        while (i < body.Length && char.IsWhiteSpace(body[i])) i++;
        if (i >= body.Length) return i;
        switch (body[i])
        {
            case '<' when i + 1 < body.Length && body[i + 1] == '<':
                return i + ReadDict(body, i).Text.Length;
            case '<':
                return body.IndexOf('>', i) + 1;
            case '(':
                for (var parens = 1; parens > 0 && ++i < body.Length;)
                {
                    if (body[i] == '\\') i++;
                    else if (body[i] == '(') parens++;
                    else if (body[i] == ')') parens--;
                }

                return i + 1;
            case '[':
                for (var depth = 1; depth > 0 && ++i < body.Length;)
                {
                    if (body[i] == '[') depth++;
                    else if (body[i] == ']') depth--;
                }

                return i + 1;
            case '/':
                i++;
                while (i < body.Length && !IsDelimiter(body[i])) i++;
                return i;
            default: // number, bool, null, or "n g R"
                var m = ValueRegex().Match(body, i);
                return i + m.Length;
        }
    }

    private static bool IsDelimiter(char c) => char.IsWhiteSpace(c) || "()<>[]{}/%".Contains(c);

    // Text strings as UTF-16BE with BOM, in hex: no escaping needed, any character works.
    private static string TextHex(string value) =>
        "<FEFF" + Convert.ToHexString(Encoding.BigEndianUnicode.GetBytes(value)) + ">";

    private static string AsciiHex(string value) => "<" + Convert.ToHexString(Encoding.ASCII.GetBytes(value)) + ">";

    private static Regex RefRegex(string key) => new($@"/{key}\s+(\d+)\s+(\d+)\s+R");

    [GeneratedRegex(@"startxref\s+(\d+)\s+%%EOF\s*$")]
    private static partial Regex StartXrefRegex();

    [GeneratedRegex(@"/Size\s+(\d+)")]
    private static partial Regex SizeRegex();

    [GeneratedRegex(@"/ID\s*\[\s*<([0-9A-Fa-f]+)>")]
    private static partial Regex IdRegex();

    [GeneratedRegex(@"\G(\d+\s+\d+\s+R|[^\s()<>\[\]{}/%]+)")]
    private static partial Regex ValueRegex();
}
