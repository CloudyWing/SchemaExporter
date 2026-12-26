using System.IO.Compression;
using System.Xml.Linq;

namespace CloudyWing.SchemaExporter.Core.Tests.Exporting;

/// <summary>
/// 直接讀取 xlsx 內的 XML，供檢查函式庫讀回時看不出來的屬性是否寫入檔案。
/// </summary>
internal static class ExcelPackageReader {
    private static readonly XNamespace Main = "http://schemas.openxmlformats.org/spreadsheetml/2006/main";
    private static readonly XNamespace RelationshipId = "http://schemas.openxmlformats.org/officeDocument/2006/relationships";
    private static readonly XNamespace PackageRelationship = "http://schemas.openxmlformats.org/package/2006/relationships";

    public static (string Name, double Size) ReadNormalFont(string path) {
        using ZipArchive archive = ZipFile.OpenRead(path);
        XElement font = Load(archive, "xl/styles.xml").Root!.Element(Main + "fonts")!.Elements(Main + "font").First();

        return (
            (string)font.Element(Main + "name")!.Attribute("val")!,
            (double)font.Element(Main + "sz")!.Attribute("val")!
        );
    }

    /// <summary>
    /// 依工作表名稱取得各工作表的 XML。
    /// </summary>
    public static IReadOnlyDictionary<string, XElement> ReadSheets(string path) {
        using ZipArchive archive = ZipFile.OpenRead(path);
        Dictionary<string, string> targets = Load(archive, "xl/_rels/workbook.xml.rels").Root!
            .Elements(PackageRelationship + "Relationship")
            .ToDictionary(x => (string)x.Attribute("Id")!, x => (string)x.Attribute("Target")!);

        return Load(archive, "xl/workbook.xml").Root!
            .Element(Main + "sheets")!
            .Elements(Main + "sheet")
            .ToDictionary(
                x => (string)x.Attribute("name")!,
                x => {
                    string target = targets[(string)x.Attribute(RelationshipId + "id")!].TrimStart('/');
                    string entry = target.StartsWith("xl/", StringComparison.Ordinal) ? target : "xl/" + target;
                    return Load(archive, entry).Root!;
                }
            );
    }

    public static IEnumerable<XElement> Rows(XElement sheet) {
        return sheet.Element(Main + "sheetData")!.Elements(Main + "row");
    }

    public static XElement? SheetFormat(XElement sheet) {
        return sheet.Element(Main + "sheetFormatPr");
    }

    public static IEnumerable<string> ColumnWidths(XElement sheet) {
        return sheet.Elements(Main + "cols")
            .Elements(Main + "col")
            .Select(x => $"{x.Attribute("min")?.Value}-{x.Attribute("max")?.Value}:{x.Attribute("width")?.Value}");
    }

    public static XElement? PageSetup(XElement sheet) {
        return sheet.Element(Main + "pageSetup");
    }

    public static XElement? PageSetupProperties(XElement sheet) {
        return sheet.Element(Main + "sheetPr")?.Element(Main + "pageSetUpPr");
    }

    private static XDocument Load(ZipArchive archive, string entryName) {
        using Stream stream = archive.GetEntry(entryName)!.Open();
        return XDocument.Load(stream);
    }
}
