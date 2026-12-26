using System.IO;
using System.Text;
using CloudyWing.DesktopKit.MudBlazor;

namespace CloudyWing.SchemaExporter.Desktop.Models;

/// <summary>
/// 代表第三方授權清單中的一個套件。
/// </summary>
/// <param name="Name">套件識別碼。</param>
/// <param name="Version">套件版本；由發佈時 SDK 決定的執行階段項目為萬用版本。</param>
internal sealed record ThirdPartyPackage(string Name, string Version);

/// <summary>
/// 代表共用同一份授權全文的套件群組。
/// </summary>
/// <param name="Name">群組名稱。</param>
/// <param name="License">授權名稱。</param>
/// <param name="Packages">群組內的套件。</param>
/// <param name="Text">授權全文與隨附聲明。</param>
internal sealed record ThirdPartyNoticeGroup(
    string Name, string License, IReadOnlyList<ThirdPartyPackage> Packages, string Text
) {
    /// <summary>
    /// 轉為「關於」頁顯示用的授權項目。
    /// </summary>
    /// <returns>以套件清單開頭、之後接授權全文的授權項目。</returns>
    public ThirdPartyNotice ToNotice() {
        string packageList = string.Join('\n', Packages.Select(x => $"{x.Name} {x.Version}"));

        return new ThirdPartyNotice {
            Name = Name,
            Version = Packages.Count == 1 ? Packages[0].Version : null,
            License = License,
            NoticeText = $"{packageList}\n\n{Text}"
        };
    }
}

/// <summary>
/// 讀取隨程式散布的第三方授權清單。
/// </summary>
internal static class ThirdPartyNoticeCatalog {
    private const string ResourceName = "THIRD-PARTY-NOTICES.md";
    private const string GroupPrefix = "## ";
    private const string LicensePrefix = "- License: ";
    private const string PackagesLine = "- Packages:";
    private const string PackagePrefix = "  - ";
    private const string FenceStart = "~~~~text";
    private const string FenceEnd = "~~~~";

    /// <summary>
    /// 讀取內嵌於組件的授權清單。
    /// </summary>
    /// <returns>清單中的所有群組。</returns>
    /// <exception cref="InvalidOperationException">組件中沒有授權清單資源時。</exception>
    /// <exception cref="InvalidDataException">清單格式不正確時。</exception>
    public static IReadOnlyList<ThirdPartyNoticeGroup> Load() {
        using Stream stream = typeof(ThirdPartyNoticeCatalog).Assembly.GetManifestResourceStream(ResourceName)
            ?? throw new InvalidOperationException($"找不到內嵌資源 {ResourceName}。");
        using StreamReader reader = new(stream, Encoding.UTF8);

        return Parse(reader.ReadToEnd());
    }

    /// <summary>
    /// 解析授權清單內容。
    /// </summary>
    /// <param name="content">清單的 Markdown 內容。</param>
    /// <returns>清單中的所有群組。</returns>
    /// <exception cref="InvalidDataException">缺少欄位、圍欄未關閉、群組沒有套件或清單沒有任何群組時。</exception>
    internal static IReadOnlyList<ThirdPartyNoticeGroup> Parse(string content) {
        string[] lines = content.ReplaceLineEndings("\n").Split('\n');
        List<ThirdPartyNoticeGroup> groups = [];
        int index = 0;

        // 第一個群組之前的標題與說明不屬於任何群組。
        while (index < lines.Length && !IsGroupHeading(lines[index])) {
            index++;
        }

        while (index < lines.Length) {
            groups.Add(ParseGroup(lines, ref index));
        }

        return groups.Count > 0
            ? groups
            : throw new InvalidDataException("授權清單沒有任何群組。");
    }

    private static ThirdPartyNoticeGroup ParseGroup(string[] lines, ref int index) {
        string name = lines[index++][GroupPrefix.Length..].Trim();

        SkipBlankLines(lines, ref index);
        if (index >= lines.Length || !lines[index].StartsWith(LicensePrefix, StringComparison.Ordinal)) {
            throw new InvalidDataException($"群組 {name} 缺少 License。");
        }

        string license = lines[index++][LicensePrefix.Length..].Trim();
        if (index >= lines.Length || lines[index] != PackagesLine) {
            throw new InvalidDataException($"群組 {name} 缺少 Packages。");
        }

        index++;
        List<ThirdPartyPackage> packages = [];
        while (index < lines.Length && lines[index].StartsWith(PackagePrefix, StringComparison.Ordinal)) {
            string[] parts = lines[index++][PackagePrefix.Length..].Split(' ', StringSplitOptions.RemoveEmptyEntries);
            if (parts.Length != 2) {
                throw new InvalidDataException($"群組 {name} 的套件項目格式應為「識別碼 版本」。");
            }

            packages.Add(new ThirdPartyPackage(parts[0], parts[1]));
        }

        if (packages.Count == 0) {
            throw new InvalidDataException($"群組 {name} 沒有任何套件。");
        }

        SkipBlankLines(lines, ref index);
        if (index >= lines.Length || lines[index] != FenceStart) {
            throw new InvalidDataException($"群組 {name} 缺少授權全文。");
        }

        int textStart = ++index;
        while (index < lines.Length && lines[index] != FenceEnd) {
            index++;
        }

        if (index >= lines.Length) {
            throw new InvalidDataException($"群組 {name} 的授權全文圍欄未關閉。");
        }

        string text = string.Join('\n', lines[textStart..index]);
        index++;
        if (string.IsNullOrWhiteSpace(license) || string.IsNullOrWhiteSpace(text)) {
            throw new InvalidDataException($"群組 {name} 的 License 或授權全文是空的。");
        }

        SkipBlankLines(lines, ref index);
        if (index < lines.Length && !IsGroupHeading(lines[index])) {
            throw new InvalidDataException($"群組 {name} 之後有無法辨識的內容。");
        }

        return new ThirdPartyNoticeGroup(name, license, packages, text);
    }

    private static bool IsGroupHeading(string line) {
        return line.StartsWith(GroupPrefix, StringComparison.Ordinal);
    }

    private static void SkipBlankLines(string[] lines, ref int index) {
        while (index < lines.Length && string.IsNullOrWhiteSpace(lines[index])) {
            index++;
        }
    }
}
