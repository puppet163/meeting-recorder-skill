using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Imaging;
using System.Globalization;
using System.IO;
using System.IO.Compression;
using System.Text;
using System.Xml;

public static class Documents
{
    private const string Word = "http://schemas.openxmlformats.org/wordprocessingml/2006/main";
    private const string Relationships = "http://schemas.openxmlformats.org/officeDocument/2006/relationships";
    private const string PackageRelationships = "http://schemas.openxmlformats.org/package/2006/relationships";
    private const string ContentTypes = "http://schemas.openxmlformats.org/package/2006/content-types";
    private const string ChineseFont = "Microsoft YaHei";
    private const string Gold = "B79A61";
    private const string Lavender = "F1EEF5";
    private const string Ink = "312C3B";
    private const string Muted = "665D72";

    public static void Write(string path, string title, string body)
    {
        if (path == null)
            throw new ArgumentNullException("path");
        string extension = Path.GetExtension(path);
        bool docx = string.Equals(extension, ".docx", StringComparison.OrdinalIgnoreCase);
        if (!docx && !string.Equals(extension, ".pdf", StringComparison.OrdinalIgnoreCase))
            throw new ArgumentException("Expected a .docx or .pdf extension.", "path");

        title = Normalize(title);
        body = Normalize(body);
        using (var output = new FileStream(path, FileMode.CreateNew, FileAccess.Write, FileShare.None))
        {
            if (docx)
                WriteDocx(output, title, body);
            else
                WritePdf(output, title, body);
        }
    }

    private static string Normalize(string value)
    {
        if (string.IsNullOrEmpty(value))
            return string.Empty;

        value = value.Replace("\r\n", "\n").Replace('\r', '\n');
        var clean = new StringBuilder(value.Length);
        for (int index = 0; index < value.Length; index++)
        {
            if (char.IsSurrogatePair(value, index))
            {
                clean.Append(value, index, 2);
                index++;
            }
            else
                clean.Append(XmlConvert.IsXmlChar(value[index]) ? value[index] : '\uFFFD');
        }
        return clean.ToString();
    }

    private static void WriteDocx(Stream output, string title, string body)
    {
        using (var zip = new ZipArchive(output, ZipArchiveMode.Create, true))
        {
            using (var xml = OpenPart(zip, "[Content_Types].xml"))
            {
                xml.WriteStartElement("Types", ContentTypes);
                Attributes(xml, "Default", ContentTypes, "Extension", "rels", "ContentType",
                    "application/vnd.openxmlformats-package.relationships+xml");
                Attributes(xml, "Override", ContentTypes, "PartName", "/word/document.xml", "ContentType",
                    "application/vnd.openxmlformats-officedocument.wordprocessingml.document.main+xml");
                Attributes(xml, "Override", ContentTypes, "PartName", "/word/footer.xml", "ContentType",
                    "application/vnd.openxmlformats-officedocument.wordprocessingml.footer+xml");
                xml.WriteEndElement();
            }
            WriteRelationship(zip, "_rels/.rels", "officeDocument", "word/document.xml");
            WriteRelationship(zip, "word/_rels/document.xml.rels", "footer", "footer.xml");

            using (var xml = OpenPart(zip, "word/document.xml"))
            {
                xml.WriteStartElement("w", "document", Word);
                xml.WriteAttributeString("xmlns", "r", null, Relationships);
                xml.WriteStartElement("w", "body", Word);
                if (title.Length > 0)
                    WriteParagraph(xml, title, true);
                foreach (string paragraph in body.Split('\n'))
                    WriteParagraph(xml, paragraph, false);

                xml.WriteStartElement("w", "sectPr", Word);
                xml.WriteStartElement("w", "footerReference", Word);
                xml.WriteAttributeString("w", "type", Word, "default");
                xml.WriteAttributeString("r", "id", Relationships, "rId1");
                xml.WriteEndElement();
                WordElement(xml, "pgSz", "w", "11906", "h", "16838");
                WordElement(xml, "pgMar", "top", "1280", "right", "1200", "bottom", "1420",
                    "left", "1200", "header", "600", "footer", "660", "gutter", "0");
                xml.WriteEndElement();
                xml.WriteEndElement();
                xml.WriteEndElement();
            }

            using (var xml = OpenPart(zip, "word/footer.xml"))
            {
                xml.WriteStartElement("w", "ftr", Word);
                xml.WriteStartElement("w", "p", Word);
                xml.WriteStartElement("w", "pPr", Word);
                ParagraphBorder(xml, "top");
                WordElement(xml, "jc", "val", "center");
                xml.WriteEndElement();
                xml.WriteStartElement("w", "fldSimple", Word);
                xml.WriteAttributeString("w", "instr", Word, " PAGE ");
                xml.WriteStartElement("w", "r", Word);
                RunProperties(xml, "18", Muted, false);
                WriteWordText(xml, "1");
                xml.WriteEndElement();
                xml.WriteEndElement();
                xml.WriteEndElement();
                xml.WriteEndElement();
            }
        }
    }

    private static XmlWriter OpenPart(ZipArchive zip, string name)
    {
        return XmlWriter.Create(zip.CreateEntry(name).Open(),
            new XmlWriterSettings { Encoding = new UTF8Encoding(false), CloseOutput = true });
    }

    private static void WriteRelationship(ZipArchive zip, string name, string type, string target)
    {
        using (var xml = OpenPart(zip, name))
        {
            xml.WriteStartElement("Relationships", PackageRelationships);
            Attributes(xml, "Relationship", PackageRelationships,
                "Id", "rId1", "Type", Relationships + "/" + type, "Target", target);
            xml.WriteEndElement();
        }
    }

    private static void Attributes(XmlWriter xml, string name, string ns, params string[] attributes)
    {
        xml.WriteStartElement(name, ns);
        for (int index = 0; index < attributes.Length; index += 2)
            xml.WriteAttributeString(attributes[index], attributes[index + 1]);
        xml.WriteEndElement();
    }

    private static void WordElement(XmlWriter xml, string name, params string[] attributes)
    {
        xml.WriteStartElement("w", name, Word);
        for (int index = 0; index < attributes.Length; index += 2)
            xml.WriteAttributeString("w", attributes[index], Word, attributes[index + 1]);
        xml.WriteEndElement();
    }

    private static void ParagraphBorder(XmlWriter xml, string edge)
    {
        xml.WriteStartElement("w", "pBdr", Word);
        WordElement(xml, edge, "val", "single", "sz", "6", "space", "6", "color", Gold);
        xml.WriteEndElement();
    }

    private static bool Section(string text){return text.Length<32 && (System.Text.RegularExpressions.Regex.IsMatch(text, @"^0[1-9]   ") || text=="核对记录" || text=="原话摘录" || text=="逐字稿");}
    private static void WriteParagraph(XmlWriter xml, string text, bool title)
    {
        xml.WriteStartElement("w", "p", Word);
        xml.WriteStartElement("w", "pPr", Word);
        bool sec=!title && Section(text);bool item=text.StartsWith("负责人  ");
        if (sec||item)WordElement(xml,"keepNext");
        if (title)
        {
            ParagraphBorder(xml, "bottom");
            WordElement(xml, "shd", "val", "clear", "fill", Lavender);
        }
        WordElement(xml, "spacing", "before", sec?"120":"0","after", title ? "340" : sec?"120":"90",
            "line", title ? "600" : "400", "lineRule", "atLeast");
        if (title)
            WordElement(xml, "ind", "left", "200", "right", "200");
        xml.WriteStartElement("w", "rPr", Word);
        WriteFont(xml, title ? "39" : sec?"28":item?"21":"23",sec?"654A7A":item?"246657":Ink,title||sec||item);
        xml.WriteEndElement();
        xml.WriteEndElement();

        xml.WriteStartElement("w", "r", Word);
        RunProperties(xml, title ? "39" : sec?"28":item?"21":"23",sec?"654A7A":item?"246657":Ink,title||sec||item);
        int start = 0;
        for (int index = 0; index < text.Length; index++)
        {
            if (text[index] != '\t' && text[index] != '\n')
                continue;
            if (index > start)
                WriteWordText(xml, text.Substring(start, index - start));
            WordElement(xml, text[index] == '\t' ? "tab" : "br");
            start = index + 1;
        }
        if (start < text.Length)
            WriteWordText(xml, text.Substring(start));
        xml.WriteEndElement();
        xml.WriteEndElement();
    }

    private static void WriteWordText(XmlWriter xml, string text)
    {
        xml.WriteStartElement("w", "t", Word);
        xml.WriteAttributeString("xml", "space", "http://www.w3.org/XML/1998/namespace", "preserve");
        xml.WriteString(text);
        xml.WriteEndElement();
    }

    private static void RunProperties(XmlWriter xml, string size, string color, bool bold)
    {
        xml.WriteStartElement("w", "rPr", Word);
        WriteFont(xml, size, color, bold);
        xml.WriteEndElement();
    }

    private static void WriteFont(XmlWriter xml, string size, string color, bool bold)
    {
        WordElement(xml, "rFonts", "ascii", ChineseFont, "hAnsi", ChineseFont,
            "eastAsia", ChineseFont, "cs", ChineseFont);
        if (bold)
            WordElement(xml, "b");
        WordElement(xml, "color", "val", color);
        WordElement(xml, "sz", "val", size);
        WordElement(xml, "szCs", "val", size);
    }

    private const int PageWidth = 595;
    private const int PageHeight = 842;
    private const int Margin = 60;
    private const int ContentWidth = PageWidth - 2 * Margin;
    private const int TextTop = 70;
    private const int TextBottom = 767;
    private const int ImageScale = 2;

    private static void WritePdf(Stream output, string title, string body)
    {
        using (var bitmap = new Bitmap(PageWidth * ImageScale, PageHeight * ImageScale))
        using (var graphics = Graphics.FromImage(bitmap))
        using (var titleFont = new Font(ChineseFont, 20, FontStyle.Bold, GraphicsUnit.Pixel))
        using (var bodyFont = new Font(ChineseFont, 11.5f, FontStyle.Regular, GraphicsUnit.Pixel))
        using (var sectionFont=new Font(ChineseFont,14,FontStyle.Bold,GraphicsUnit.Pixel))
        using (var taskFont=new Font(ChineseFont,10.5f,FontStyle.Bold,GraphicsUnit.Pixel))
        using (var plum=new SolidBrush(ColorTranslator.FromHtml("#654A7A")))
        using (var teal=new SolidBrush(ColorTranslator.FromHtml("#246657")))
        using (var footerFont = new Font(ChineseFont, 9, FontStyle.Regular, GraphicsUnit.Pixel))
        using (var format = (StringFormat)StringFormat.GenericTypographic.Clone())
        using (var ink = new SolidBrush(ColorTranslator.FromHtml("#" + Ink)))
        using (var lavender = new SolidBrush(ColorTranslator.FromHtml("#" + Lavender)))
        using (var muted = new SolidBrush(ColorTranslator.FromHtml("#" + Muted)))
        using (var gold = new Pen(ColorTranslator.FromHtml("#" + Gold), 0.65f))
        {
            graphics.ScaleTransform(ImageScale, ImageScale);
            graphics.TextRenderingHint = System.Drawing.Text.TextRenderingHint.AntiAliasGridFit;
            format.FormatFlags |= StringFormatFlags.MeasureTrailingSpaces;

            var pdf = new PdfFile(output);
            int pageTree = pdf.Reserve();
            var pages = new List<int>();
            var textLayer = new PdfTextLayer(pdf);
            var pageText = new StringBuilder();
            StartPage(graphics, gold);
            float y = TextTop;
            bool inTitle = title.Length > 0;
            foreach (string text in WrapDocument(graphics, format, titleFont, bodyFont, title, body))
            {
                if (text == null)
                {
                    y += 14;
                    inTitle = false;
                    continue;
                }

                bool sec=!inTitle&&Section(text);bool task=!inTitle&&text.StartsWith("负责人  ")&&text.Length<35;
                Font font = inTitle ? titleFont : sec?sectionFont:task?taskFont:bodyFont;
                float rowHeight = inTitle ? 32 : sec ? 30 : text==""?10:22;
                if (y + rowHeight+(sec?48:task?22:0) > TextBottom)
                {
                    FinishPage(pdf, pageTree, pages, textLayer, pageText, bitmap, graphics, format, footerFont, muted);
                    StartPage(graphics, gold);
                    y = TextTop;
                }

                float x = Margin;
                float textY = y + 1;
                if (inTitle)
                {
                    graphics.FillRectangle(lavender, Margin, y, ContentWidth, rowHeight);
                    x += 10;
                    textY += 3;
                }

                graphics.DrawString(text, font, sec?plum:task?teal:ink, new PointF(x, textY), format);
                textLayer.Add(pageText, text, x, textY, font.Size, Measure(graphics, format, font, text));
                y += rowHeight;
            }

            FinishPage(pdf, pageTree, pages, textLayer, pageText, bitmap, graphics, format, footerFont, muted);
            textLayer.WriteFonts();
            var kids = new StringBuilder();
            foreach (int page in pages)
                kids.Append(Number(page)).Append(" 0 R ");
            pdf.Object(pageTree, "<< /Type /Pages /Kids [" + kids + "] /Count " + Number(pages.Count) + " >>");
            int catalog = pdf.Reserve();
            pdf.Object(catalog, "<< /Type /Catalog /Pages " + Reference(pageTree) + " >>");
            pdf.Close(catalog);
        }
    }

    private static IEnumerable<string> WrapDocument(Graphics graphics, StringFormat format, Font titleFont,
        Font bodyFont, string title, string body)
    {
        if (title.Length > 0)
        {
            foreach (string row in Wrap(graphics, format, titleFont, title, ContentWidth - 20))
                yield return row;
            yield return null;
        }
        foreach (string row in Wrap(graphics, format, bodyFont, body, ContentWidth))
            yield return row;
    }

    private static IEnumerable<string> Wrap(Graphics graphics, StringFormat format, Font font, string text, int width)
    {
        foreach (string paragraph in text.Split('\n'))
        {
            string line = paragraph.Replace("\t", "    ");
            if (line.Length == 0)
            {
                yield return string.Empty;
                continue;
            }

            int[] elements = StringInfo.ParseCombiningCharacters(line);
            for (int start = 0; start < elements.Length;)
            {
                int remaining = elements.Length - start;
                int high = Math.Min(96, remaining);
                while (high < remaining && Fits(graphics, format, font, line, elements, start, high, width))
                    high = high > remaining / 2 ? remaining : high * 2;

                int low = 1;
                while (low < high)
                {
                    int middle = low + (high - low + 1) / 2;
                    if (Fits(graphics, format, font, line, elements, start, middle, width))
                        low = middle;
                    else
                        high = middle - 1;
                }

                yield return Slice(line, elements, start, low);
                start += low;
            }
        }
    }

    private static bool Fits(Graphics graphics, StringFormat format, Font font, string line, int[] elements,
        int start, int count, int width)
    {
        return Measure(graphics, format, font, Slice(line, elements, start, count)) <= width;
    }

    private static string Slice(string line, int[] elements, int start, int count)
    {
        int next = start + count;
        int end = next == elements.Length ? line.Length : elements[next];
        return line.Substring(elements[start], end - elements[start]);
    }

    private static float Measure(Graphics graphics, StringFormat format, Font font, string text)
    {
        return graphics.MeasureString(text, font, PointF.Empty, format).Width;
    }

    private static void StartPage(Graphics graphics, Pen gold)
    {
        graphics.Clear(Color.White);
        graphics.DrawLine(gold, Margin, 53, PageWidth - Margin, 53);
        graphics.DrawLine(gold, Margin, 783, PageWidth - Margin, 783);
    }

    private static void FinishPage(PdfFile pdf, int parent, List<int> pages, PdfTextLayer textLayer,
        StringBuilder pageText, Bitmap bitmap, Graphics graphics, StringFormat format, Font font, Brush brush)
    {
        string label = Number(pages.Count + 1);
        float width = Measure(graphics, format, font, label);
        float x = (PageWidth - width) / 2;
        graphics.DrawString(label, font, brush, new PointF(x, 793), format);
        textLayer.Add(pageText, label, x, 793, font.Size, width);

        int image = pdf.Reserve();
        using (var jpeg = new MemoryStream())
        {
            bitmap.Save(jpeg, ImageFormat.Jpeg);
            pdf.Stream(image, "/Type /XObject /Subtype /Image /Width " + Number(bitmap.Width) +
                " /Height " + Number(bitmap.Height) + " /ColorSpace /DeviceRGB /BitsPerComponent 8 /Filter /DCTDecode",
                jpeg.ToArray());
        }

        int contents = pdf.Reserve();
        pdf.Stream(contents, "", Encoding.ASCII.GetBytes("q\n595 0 0 842 0 0 cm\n/Im Do\nQ\n" + pageText));
        int page = pdf.Reserve();
        pdf.Object(page, "<< /Type /Page /Parent " + Reference(parent) + " /MediaBox [0 0 595 842]" +
            " /Resources << /XObject << /Im " + Reference(image) + " >> /Font " + textLayer.PageFonts() +
            " >> /Contents " + Reference(contents) + " >>");
        pages.Add(page);
        pageText.Clear();
    }

    private static string Number(double value)
    {
        return value.ToString("0.###", CultureInfo.InvariantCulture);
    }

    private static string Reference(int objectId)
    {
        return Number(objectId) + " 0 R";
    }

    // The page image provides glyph shapes. Empty Type 3 glyphs and ToUnicode
    // provide selectable text without distributing a system font.
    private sealed class PdfTextLayer
    {
        private sealed class TextFont
        {
            internal readonly int Id;
            internal readonly List<string> Characters = new List<string>();

            internal TextFont(int id)
            {
                Id = id;
            }
        }

        private struct Glyph
        {
            internal int FontIndex;
            internal int Code;
        }

        private readonly PdfFile pdf;
        private readonly List<TextFont> fonts = new List<TextFont>();
        private readonly Dictionary<string, Glyph> glyphs = new Dictionary<string, Glyph>(StringComparer.Ordinal);
        private readonly SortedSet<int> usedFonts = new SortedSet<int>();

        internal PdfTextLayer(PdfFile pdf)
        {
            this.pdf = pdf;
        }

        private Glyph FindGlyph(string character)
        {
            Glyph glyph;
            if (glyphs.TryGetValue(character, out glyph))
                return glyph;

            if (fonts.Count == 0 || fonts[fonts.Count - 1].Characters.Count == 255)
                fonts.Add(new TextFont(pdf.Reserve()));
            TextFont font = fonts[fonts.Count - 1];
            font.Characters.Add(character);
            glyph = new Glyph { FontIndex = fonts.Count - 1, Code = font.Characters.Count };
            glyphs.Add(character, glyph);
            return glyph;
        }

        internal void Add(StringBuilder commands, string text, float x, float y, float size, float width)
        {
            if (text.Length == 0)
                return;

            // Map Unicode scalars separately so every CMap destination is one or two UTF-16 units.
            var row = new List<Glyph>();
            for (int index = 0; index < text.Length;)
            {
                int length = char.IsSurrogatePair(text, index) ? 2 : 1;
                row.Add(FindGlyph(text.Substring(index, length)));
                index += length;
            }

            commands.Append("BT\n3 Tr\n1 0 0 1 ").Append(Number(x)).Append(' ')
                .Append(Number(PageHeight - y - size * 0.85f)).Append(" Tm\n")
                .Append(Number(100.0 * Math.Max(width, 0.5f) / (size * row.Count))).Append(" Tz\n");

            for (int start = 0; start < row.Count;)
            {
                int fontIndex = row[start].FontIndex;
                usedFonts.Add(fontIndex);
                commands.Append("/F").Append(Number(fontIndex)).Append(' ').Append(Number(size)).Append(" Tf <");
                int end = start;
                while (end < row.Count && row[end].FontIndex == fontIndex)
                {
                    commands.Append(row[end].Code.ToString("X2", CultureInfo.InvariantCulture));
                    end++;
                }
                commands.Append("> Tj\n");
                start = end;
            }
            commands.Append("ET\n");
        }

        internal string PageFonts()
        {
            var resources = new StringBuilder("<< ");
            foreach (int index in usedFonts)
                resources.Append("/F").Append(Number(index)).Append(' ').Append(Reference(fonts[index].Id)).Append(' ');
            usedFonts.Clear();
            return resources.Append(">>").ToString();
        }

        internal void WriteFonts()
        {
            int emptyGlyph = pdf.Reserve();
            pdf.Stream(emptyGlyph, "", Encoding.ASCII.GetBytes("1000 0 d0\n"));
            foreach (TextFont font in fonts)
            {
                int unicode = pdf.Reserve();
                var cmap = new StringBuilder("/CIDInit /ProcSet findresource begin\n12 dict begin\nbegincmap\n" +
                    "/CIDSystemInfo << /Registry (Adobe) /Ordering (UCS) /Supplement 0 >> def\n" +
                    "/CMapName /DocumentUnicode def\n/CMapType 2 def\n1 begincodespacerange\n<01> <FF>\nendcodespacerange\n");
                var names = new StringBuilder("1 ");
                var procedures = new StringBuilder();
                var widths = new StringBuilder();
                for (int start = 0; start < font.Characters.Count; start += 100)
                {
                    int end = Math.Min(start + 100, font.Characters.Count);
                    cmap.Append(Number(end - start)).Append(" beginbfchar\n");
                    for (int index = start; index < end; index++)
                    {
                        string code = (index + 1).ToString("X2", CultureInfo.InvariantCulture);
                        string unicodeHex = BitConverter.ToString(Encoding.BigEndianUnicode.GetBytes(font.Characters[index]))
                            .Replace("-", "");
                        cmap.Append('<').Append(code).Append("> <").Append(unicodeHex).Append(">\n");
                        names.Append("/g").Append(code).Append(' ');
                        procedures.Append("/g").Append(code).Append(' ').Append(Reference(emptyGlyph)).Append(' ');
                        widths.Append("1000 ");
                    }
                    cmap.Append("endbfchar\n");
                }
                cmap.Append("endcmap\nCMapName currentdict /CMap defineresource pop\nend\nend\n");
                pdf.Stream(unicode, "", Encoding.ASCII.GetBytes(cmap.ToString()));
                pdf.Object(font.Id, "<< /Type /Font /Subtype /Type3 /FontBBox [0 -200 1000 850]" +
                    " /FontMatrix [0.001 0 0 0.001 0 0] /CharProcs << " + procedures +
                    ">> /Encoding << /Type /Encoding /Differences [" + names + "] >>" +
                    " /FirstChar 1 /LastChar " + Number(font.Characters.Count) + " /Widths [" + widths +
                    "] /Resources << >> /ToUnicode " + Reference(unicode) + " >>");
            }
        }
    }

    private sealed class PdfFile
    {
        private readonly Stream output;
        private readonly List<long> offsets = new List<long> { 0 };

        internal PdfFile(Stream output)
        {
            this.output = output;
            Ascii("%PDF-1.4\n");
            byte[] signature = { 37, 226, 227, 207, 211, 10 };
            output.Write(signature, 0, signature.Length);
        }

        internal int Reserve()
        {
            offsets.Add(0);
            return offsets.Count - 1;
        }

        private void Begin(int id)
        {
            offsets[id] = output.Position;
            Ascii(Number(id) + " 0 obj\n");
        }

        internal void Object(int id, string data)
        {
            Begin(id);
            Ascii(data + "\nendobj\n");
        }

        internal void Stream(int id, string dictionary, byte[] data)
        {
            Begin(id);
            Ascii("<< " + dictionary + " /Length " + Number(data.Length) + " >>\nstream\n");
            output.Write(data, 0, data.Length);
            Ascii("\nendstream\nendobj\n");
        }

        internal void Close(int catalog)
        {
            long xref = output.Position;
            Ascii("xref\n0 " + Number(offsets.Count) + "\n0000000000 65535 f \n");
            for (int id = 1; id < offsets.Count; id++)
                Ascii(offsets[id].ToString("D10", CultureInfo.InvariantCulture) + " 00000 n \n");
            Ascii("trailer\n<< /Size " + Number(offsets.Count) + " /Root " + Reference(catalog) +
                " >>\nstartxref\n" + Number(xref) + "\n%%EOF\n");
        }

        private void Ascii(string text)
        {
            byte[] data = Encoding.ASCII.GetBytes(text);
            output.Write(data, 0, data.Length);
        }
    }
}