using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.IO.Compression;
using System.Text;

/// <summary>
/// Минимальный экспорт таблиц в .xlsx без внешних библиотек.
/// Требует Api Compatibility Level .NET Standard 2.0/2.1 (стоит по умолчанию в Unity).
/// Строки пишутся как inlineStr, числа — как есть. Открывается Excel, LibreOffice, Google Sheets.
/// </summary>
public static class XlsxExporter
{
    public class Sheet
    {
        public string name;
        public List<string> header;          // первая строка — заголовки
        public List<List<object>> rows;      // остальные строки
    }

    public static void Export(string path, List<Sheet> sheets)
    {
        if (sheets == null || sheets.Count == 0) return;
        string dir = Path.GetDirectoryName(path);
        if (!string.IsNullOrEmpty(dir) && !Directory.Exists(dir)) Directory.CreateDirectory(dir);
        if (File.Exists(path)) File.Delete(path);

        using (var fs = new FileStream(path, FileMode.Create))
        using (var zip = new ZipArchive(fs, ZipArchiveMode.Create))
        {
            // [Content_Types].xml
            var sb = new StringBuilder();
            sb.Append("<?xml version=\"1.0\" encoding=\"UTF-8\" standalone=\"yes\"?>");
            sb.Append("<Types xmlns=\"http://schemas.openxmlformats.org/package/2006/content-types\">");
            sb.Append("<Default Extension=\"rels\" ContentType=\"application/vnd.openxmlformats-package.relationships+xml\"/>");
            sb.Append("<Default Extension=\"xml\" ContentType=\"application/xml\"/>");
            sb.Append("<Override PartName=\"/xl/workbook.xml\" ContentType=\"application/vnd.openxmlformats-officedocument.spreadsheetml.sheet.main+xml\"/>");
            sb.Append("<Override PartName=\"/xl/styles.xml\" ContentType=\"application/vnd.openxmlformats-officedocument.spreadsheetml.styles+xml\"/>");
            for (int i = 0; i < sheets.Count; i++)
                sb.Append("<Override PartName=\"/xl/worksheets/sheet").Append(i + 1)
                  .Append(".xml\" ContentType=\"application/vnd.openxmlformats-officedocument.spreadsheetml.worksheet+xml\"/>");
            sb.Append("</Types>");
            AddEntry(zip, "[Content_Types].xml", sb.ToString());

            // _rels/.rels
            sb.Clear();
            sb.Append("<?xml version=\"1.0\" encoding=\"UTF-8\" standalone=\"yes\"?>");
            sb.Append("<Relationships xmlns=\"http://schemas.openxmlformats.org/package/2006/relationships\">");
            sb.Append("<Relationship Id=\"rId1\" Type=\"http://schemas.openxmlformats.org/officeDocument/2006/relationships/officeDocument\" Target=\"xl/workbook.xml\"/>");
            sb.Append("</Relationships>");
            AddEntry(zip, "_rels/.rels", sb.ToString());

            // xl/workbook.xml
            sb.Clear();
            sb.Append("<?xml version=\"1.0\" encoding=\"UTF-8\" standalone=\"yes\"?>");
            sb.Append("<workbook xmlns=\"http://schemas.openxmlformats.org/spreadsheetml/2006/main\" ");
            sb.Append("xmlns:r=\"http://schemas.openxmlformats.org/officeDocument/2006/relationships\"><sheets>");
            for (int i = 0; i < sheets.Count; i++)
            {
                sb.Append("<sheet name=\"").Append(EscapeAttr(SanitizeName(sheets[i].name)))
                  .Append("\" sheetId=\"").Append(i + 1)
                  .Append("\" r:id=\"rId").Append(i + 1).Append("\"/>");
            }
            sb.Append("</sheets></workbook>");
            AddEntry(zip, "xl/workbook.xml", sb.ToString());

            // xl/_rels/workbook.xml.rels
            sb.Clear();
            sb.Append("<?xml version=\"1.0\" encoding=\"UTF-8\" standalone=\"yes\"?>");
            sb.Append("<Relationships xmlns=\"http://schemas.openxmlformats.org/package/2006/relationships\">");
            for (int i = 0; i < sheets.Count; i++)
            {
                sb.Append("<Relationship Id=\"rId").Append(i + 1)
                  .Append("\" Type=\"http://schemas.openxmlformats.org/officeDocument/2006/relationships/worksheet\" Target=\"worksheets/sheet")
                  .Append(i + 1).Append(".xml\"/>");
            }
            sb.Append("<Relationship Id=\"rId").Append(sheets.Count + 1)
              .Append("\" Type=\"http://schemas.openxmlformats.org/officeDocument/2006/relationships/styles\" Target=\"styles.xml\"/>");
            sb.Append("</Relationships>");
            AddEntry(zip, "xl/_rels/workbook.xml.rels", sb.ToString());

            // xl/styles.xml (минимальный)
            AddEntry(zip, "xl/styles.xml",
                "<?xml version=\"1.0\" encoding=\"UTF-8\" standalone=\"yes\"?>" +
                "<styleSheet xmlns=\"http://schemas.openxmlformats.org/spreadsheetml/2006/main\">" +
                "<fonts count=\"1\"><font><sz val=\"11\"/><name val=\"Calibri\"/></font></fonts>" +
                "<fills count=\"1\"><fill><patternFill patternType=\"none\"/></fill></fills>" +
                "<borders count=\"1\"><border/></borders>" +
                "<cellStyleXfs count=\"1\"><xf/></cellStyleXfs>" +
                "<cellXfs count=\"1\"><xf/></cellXfs></styleSheet>");

            // Листы
            for (int i = 0; i < sheets.Count; i++)
                AddEntry(zip, "xl/worksheets/sheet" + (i + 1) + ".xml", BuildSheet(sheets[i]));
        }
    }

    static string BuildSheet(Sheet sheet)
    {
        var sb = new StringBuilder();
        sb.Append("<?xml version=\"1.0\" encoding=\"UTF-8\" standalone=\"yes\"?>");
        sb.Append("<worksheet xmlns=\"http://schemas.openxmlformats.org/spreadsheetml/2006/main\"><sheetData>");

        int rowIdx = 1;
        AppendRow(sb, rowIdx++, sheet.header);

        foreach (var row in sheet.rows)
            AppendRow(sb, rowIdx++, row);

        sb.Append("</sheetData></worksheet>");
        return sb.ToString();
    }

    static void AppendRow(StringBuilder sb, int rowIdx, IList<object> cells)
    {
        if (cells == null) return;
        sb.Append("<row r=\"").Append(rowIdx).Append("\">");
        for (int c = 0; c < cells.Count; c++)
        {
            object v = cells[c];
            if (v == null) continue;
            string refId = ColumnName(c + 1) + rowIdx;

            if (v is string s)
            {
                sb.Append("<c r=\"").Append(refId).Append("\" t=\"inlineStr\"><is><t>")
                  .Append(EscapeText(s)).Append("</t></is></c>");
            }
            else if (v is bool b)
            {
                sb.Append("<c r=\"").Append(refId).Append("\" t=\"inlineStr\"><is><t>")
                  .Append(b ? "TRUE" : "FALSE").Append("</t></is></c>");
            }
            else
            {
                double d = Convert.ToDouble(v, CultureInfo.InvariantCulture);
                if (double.IsNaN(d) || double.IsInfinity(d))
                {
                    sb.Append("<c r=\"").Append(refId).Append("\" t=\"inlineStr\"><is><t>NaN</t></is></c>");
                }
                else
                {
                    sb.Append("<c r=\"").Append(refId).Append("\"><v>")
                      .Append(d.ToString("G8", CultureInfo.InvariantCulture)).Append("</v></c>");
                }
            }
        }
        sb.Append("</row>");
    }

    static void AppendRow(StringBuilder sb, int rowIdx, IList<string> cells)
    {
        if (cells == null) return;
        var obj = new List<object>(cells.Count);
        foreach (var s in cells) obj.Add(s);
        AppendRow(sb, rowIdx, obj);
    }

    static string ColumnName(int index1Based)
    {
        var sb = new StringBuilder();
        while (index1Based > 0)
        {
            int rem = (index1Based - 1) % 26;
            sb.Insert(0, (char)('A' + rem));
            index1Based = (index1Based - 1) / 26;
        }
        return sb.ToString();
    }

    static string SanitizeName(string name)
    {
        if (string.IsNullOrEmpty(name)) return "Sheet";
        foreach (char c in new[] { ':', '\\', '/', '?', '*', '[', ']' })
            name = name.Replace(c, '_');
        if (name.Length > 31) name = name.Substring(0, 31);
        return name;
    }

    static string EscapeText(string s)
    {
        return s.Replace("&", "&amp;").Replace("<", "&lt;").Replace(">", "&gt;");
    }

    static string EscapeAttr(string s)
    {
        return EscapeText(s).Replace("\"", "&quot;");
    }

    static void AddEntry(ZipArchive zip, string name, string content)
    {
        var entry = zip.CreateEntry(name, CompressionLevel.Optimal);
        using (var writer = new StreamWriter(entry.Open(), new UTF8Encoding(false)))
            writer.Write(content);
    }
}
