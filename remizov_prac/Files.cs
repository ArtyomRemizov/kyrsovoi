using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Text;
using System.Xml.Linq;
using Microsoft.VisualBasic.FileIO;

namespace remizov_prac
{
    internal static class Csv
    {
        public static readonly string[] CategoryHeader = { "Категория" };
        public static readonly string[] ProductHeader = { "Артикул", "Наименование", "Категория", "Размер", "Описание", "Остаток", "Цена" };

        public static void Write(string path, string[] header, IEnumerable<string[]> lines)
        {
            using (var writer = new StreamWriter(path, false, new UTF8Encoding(true)))
            {
                writer.WriteLine(string.Join(";", header));
                foreach (var row in lines)
                    writer.WriteLine(string.Join(";", row.Select(Quote)));
            }
        }

        public static List<string[]> Read(string path, string[] expected)
        {
            using (var parser = new TextFieldParser(path, new UTF8Encoding(true, true), true))
            {
                parser.SetDelimiters(";");
                parser.HasFieldsEnclosedInQuotes = true;
                parser.TrimWhiteSpace = false;
                string[] header = parser.ReadFields();
                if (header == null || !header.SequenceEqual(expected))
                    throw new ArgumentException("Ожидаются столбцы: " + string.Join("; ", expected) + ".");
                var rows = new List<string[]>();
                while (!parser.EndOfData)
                    rows.Add(parser.ReadFields().Select(Unescape).ToArray());
                return rows;
            }
        }

        private static bool Formula(string value) => value.Length > 0 && "=+-@\t\r\n'".Contains(value[0]);
        private static string Quote(string value) => "\"" + (Formula(value) ? "'" : "") + value.Replace("\"", "\"\"") + "\"";
        private static string Unescape(string value) => value.StartsWith("'") && Formula(value.Substring(1)) ? value.Substring(1) : value;
    }

    internal sealed class SalesReport
    {
        public static readonly string[] Columns = { "№ заказа", "Дата", "Статус", "Позиций", "Скидка, %", "Итого, ₽" };
        public string Period { get; }
        public List<object[]> Lines { get; }
        public decimal Revenue { get; }

        public SalesReport(IEnumerable<Row> orders, DateTime first, DateTime last)
        {
            if (first.Date > last.Date) throw new ArgumentException("Начальная дата должна быть не позже конечной.");
            string start = Store.Iso(first);
            string end = Store.Iso(last);
            bool Within(string date) => string.CompareOrdinal(date, start) >= 0 && string.CompareOrdinal(date, end) <= 0;
            Period = first.ToString("dd.MM.yyyy") + " — " + last.ToString("dd.MM.yyyy");
            var list = orders.ToList();
            Lines = list.Where(row => Within(row.Text("order_date"))).OrderBy(row => row.Text("order_date")).ThenBy(row => row.Number("id"))
                .Select(row => new object[] { row.Number("id"), Store.Date(row.Text("order_date")), Store.StatusName(row.Number("status")),
                    row.Number("items"), row.Number("discount"), Store.Rubles(Convert.ToInt64(row["total"])) }).ToList();
            Revenue = Store.Rubles(list.Where(row => (row.Number("status") == (int)OrderStatus.Paid || row.Number("status") == (int)OrderStatus.Issued)
                && Within(row.Text("paid_date"))).Sum(row => Convert.ToInt64(row["total"])));
        }
    }

    internal static class OfficeFiles
    {
        private static readonly XNamespace Types = "http://schemas.openxmlformats.org/package/2006/content-types";
        private static readonly XNamespace Rel = "http://schemas.openxmlformats.org/package/2006/relationships";
        private static readonly XNamespace OfficeRel = "http://schemas.openxmlformats.org/officeDocument/2006/relationships";
        private static readonly XNamespace W = "http://schemas.openxmlformats.org/wordprocessingml/2006/main";
        private static readonly XNamespace S = "http://schemas.openxmlformats.org/spreadsheetml/2006/main";

        public static void Word(string file, SalesReport report) => Package(file, archive =>
        {
            Contents(archive, Override("/word/document.xml", "wordprocessingml.document.main"));
            Relationships(archive, "_rels/.rels", ("rId1", "officeDocument", "word/document.xml"));
            var table = new XElement(W + "tbl",
                new XElement(W + "tblPr", new XElement(W + "tblW", new XAttribute(W + "w", 9360), new XAttribute(W + "type", "dxa")),
                    new XElement(W + "tblBorders", new XElement(W + "insideH", new XAttribute(W + "val", "single"),
                        new XAttribute(W + "color", "DCE6E9"), new XAttribute(W + "sz", 4)))),
                new XElement(W + "tblGrid", new[] { 1050, 1560, 2150, 1150, 1450, 2000 }.Select(width =>
                    new XElement(W + "gridCol", new XAttribute(W + "w", width)))),
                WordRow(SalesReport.Columns, true),
                report.Lines.Select(row => WordRow(row.Select(value => value is decimal amount ? amount.ToString("N2", Ui.Russian) : value.ToString()), false)));
            var body = new XElement(W + "body",
                Paragraph("Отчёт по заказам · " + Ui.AppName, true, 36, "143643"),
                Paragraph("Период: " + report.Period), Paragraph("Заказов в периоде: " + report.Lines.Count),
                Paragraph("Выручка по дате оплаты: " + Ui.Money(report.Revenue), true),
                Paragraph("Автор АИС: " + Ui.Author), table,
                new XElement(W + "sectPr",
                    new XElement(W + "pgSz", new XAttribute(W + "w", 11906), new XAttribute(W + "h", 16838)),
                    new XElement(W + "pgMar", new XAttribute(W + "top", 1000), new XAttribute(W + "bottom", 1000),
                        new XAttribute(W + "left", 1100), new XAttribute(W + "right", 1100),
                        new XAttribute(W + "header", 480), new XAttribute(W + "footer", 480), new XAttribute(W + "gutter", 0))));
            Write(archive, "word/document.xml", new XElement(W + "document", new XAttribute(XNamespace.Xmlns + "w", W), body));
        });

        public static void Excel(string file, SalesReport report) => Package(file, archive =>
        {
            Contents(archive, Override("/xl/workbook.xml", "spreadsheetml.sheet.main"),
                Override("/xl/worksheets/sheet1.xml", "spreadsheetml.worksheet"), Override("/xl/styles.xml", "spreadsheetml.styles"));
            Relationships(archive, "_rels/.rels", ("rId1", "officeDocument", "xl/workbook.xml"));
            Relationships(archive, "xl/_rels/workbook.xml.rels", ("rId1", "worksheet", "worksheets/sheet1.xml"), ("rId2", "styles", "styles.xml"));
            Write(archive, "xl/workbook.xml", new XElement(S + "workbook", new XAttribute(XNamespace.Xmlns + "r", OfficeRel),
                new XElement(S + "bookViews", new XElement(S + "workbookView")),
                new XElement(S + "sheets", new XElement(S + "sheet", new XAttribute("name", "Заказы"), new XAttribute("sheetId", 1), new XAttribute(OfficeRel + "id", "rId1")))));
            var data = new XElement(S + "sheetData",
                SheetRow(1, new object[] { "Отчёт по заказам · " + Ui.AppName }, 1),
                SheetRow(2, new object[] { "Период", report.Period }),
                SheetRow(3, new object[] { "Заказов", report.Lines.Count }),
                SheetRow(4, new object[] { "Выручка по дате оплаты, ₽", report.Revenue }, moneyColumn: 1),
                SheetRow(5, new object[] { "Автор АИС", Ui.Author }),
                SheetRow(7, SalesReport.Columns, 1));
            for (int i = 0; i < report.Lines.Count; i++) data.Add(SheetRow(i + 8, report.Lines[i], moneyColumn: 5));
            Write(archive, "xl/worksheets/sheet1.xml", new XElement(S + "worksheet",
                new XElement(S + "sheetViews", new XElement(S + "sheetView", new XAttribute("workbookViewId", 0),
                    new XElement(S + "pane", new XAttribute("ySplit", 7), new XAttribute("topLeftCell", "A8"), new XAttribute("activePane", "bottomLeft"), new XAttribute("state", "frozen")))),
                new XElement(S + "cols", new[] { 32, 29, 22, 14, 14, 17 }.Select((width, i) =>
                    new XElement(S + "col", new XAttribute("min", i + 1), new XAttribute("max", i + 1), new XAttribute("width", width), new XAttribute("customWidth", 1)))),
                data, new XElement(S + "autoFilter", new XAttribute("ref", "A7:F" + (report.Lines.Count + 7)))));
            Write(archive, "xl/styles.xml", Styles());
        });

        private static XElement WordRow(IEnumerable<string> cells, bool header)
        {
            return new XElement(W + "tr", header ? new XElement(W + "trPr", new XElement(W + "tblHeader")) : null,
                cells.Select(value => new XElement(W + "tc",
                    header ? new XElement(W + "tcPr", new XElement(W + "shd", new XAttribute(W + "val", "clear"), new XAttribute(W + "fill", "E1F1EF"))) : null,
                    Paragraph(value, header))));
        }

        private static XElement Paragraph(string content, bool bold = false, int size = 21, string color = "1A303E") =>
            new XElement(W + "p", new XElement(W + "r",
                new XElement(W + "rPr", new XElement(W + "rFonts", new XAttribute(W + "ascii", "Calibri"), new XAttribute(W + "hAnsi", "Calibri")),
                    bold ? new XElement(W + "b") : null, new XElement(W + "color", new XAttribute(W + "val", color)),
                    new XElement(W + "sz", new XAttribute(W + "val", size))),
                new XElement(W + "t", new XAttribute(XNamespace.Xml + "space", "preserve"), content)));

        private static XElement SheetRow(int index, IEnumerable<object> values, int style = 0, int moneyColumn = -1)
        {
            return new XElement(S + "row", new XAttribute("r", index), values.Select((value, i) =>
            {
                var cell = new XElement(S + "c", new XAttribute("r", ((char)('A' + i)).ToString() + index),
                    new XAttribute("s", i == moneyColumn ? 2 : style));
                if (value is string text)
                    cell.Add(new XAttribute("t", "inlineStr"), new XElement(S + "is", new XElement(S + "t", text)));
                else
                    cell.Add(new XElement(S + "v", Convert.ToString(value, CultureInfo.InvariantCulture)));
                return cell;
            }));
        }

        private static XElement Styles()
        {
            XElement Font(bool bold) => new XElement(S + "font", bold ? new XElement(S + "b") : null,
                new XElement(S + "sz", new XAttribute("val", 11)), new XElement(S + "name", new XAttribute("val", "Calibri")));
            XElement Fill(string pattern) => new XElement(S + "fill", new XElement(S + "patternFill", new XAttribute("patternType", pattern),
                pattern == "solid" ? new XElement(S + "fgColor", new XAttribute("rgb", "FFE1F1EF")) : null,
                pattern == "solid" ? new XElement(S + "bgColor", new XAttribute("indexed", 64)) : null));
            XElement Format(int num, int font, int fill, bool baseFormat = false) => new XElement(S + "xf",
                new XAttribute("numFmtId", num), new XAttribute("fontId", font), new XAttribute("fillId", fill), new XAttribute("borderId", 0),
                baseFormat ? null : new XAttribute("xfId", 0), num != 0 ? new XAttribute("applyNumberFormat", 1) : null,
                font != 0 ? new XAttribute("applyFont", 1) : null, fill != 0 ? new XAttribute("applyFill", 1) : null);
            return new XElement(S + "styleSheet",
                new XElement(S + "fonts", new XAttribute("count", 2), Font(false), Font(true)),
                new XElement(S + "fills", new XAttribute("count", 3), Fill("none"), Fill("gray125"), Fill("solid")),
                new XElement(S + "borders", new XAttribute("count", 1), new XElement(S + "border")),
                new XElement(S + "cellStyleXfs", new XAttribute("count", 1), Format(0, 0, 0, true)),
                new XElement(S + "cellXfs", new XAttribute("count", 3), Format(0, 0, 0), Format(0, 1, 2), Format(4, 0, 0)),
                new XElement(S + "cellStyles", new XAttribute("count", 1), new XElement(S + "cellStyle",
                    new XAttribute("name", "Normal"), new XAttribute("xfId", 0), new XAttribute("builtinId", 0))));
        }

        private static void Contents(ZipArchive zip, params XElement[] parts) =>
            Write(zip, "[Content_Types].xml", new XElement(Types + "Types",
                new XElement(Types + "Default", new XAttribute("Extension", "rels"), new XAttribute("ContentType", "application/vnd.openxmlformats-package.relationships+xml")),
                new XElement(Types + "Default", new XAttribute("Extension", "xml"), new XAttribute("ContentType", "application/xml")), parts));

        private static XElement Override(string part, string type) =>
            new XElement(Types + "Override", new XAttribute("PartName", part), new XAttribute("ContentType", "application/vnd.openxmlformats-officedocument." + type + "+xml"));

        private static void Relationships(ZipArchive zip, string file, params (string id, string type, string target)[] entries) =>
            Write(zip, file, new XElement(Rel + "Relationships", entries.Select(entry => new XElement(Rel + "Relationship",
                new XAttribute("Id", entry.id), new XAttribute("Type", OfficeRel.NamespaceName + "/" + entry.type), new XAttribute("Target", entry.target)))));

        private static void Write(ZipArchive archive, string entry, XElement document)
        {
            using (var stream = archive.CreateEntry(entry).Open()) document.Save(stream);
        }

        private static void Package(string path, Action<ZipArchive> fill)
        {
            string temporary = path + "." + Guid.NewGuid().ToString("N") + ".tmp";
            try
            {
                using (var archive = ZipFile.Open(temporary, ZipArchiveMode.Create)) fill(archive);
                if (File.Exists(path)) File.Replace(temporary, path, null);
                else File.Move(temporary, path);
            }
            finally
            {
                if (File.Exists(temporary)) File.Delete(temporary);
            }
        }
    }
}
