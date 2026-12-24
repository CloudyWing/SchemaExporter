namespace CloudyWing.SchemaExporter.Desktop.Hosting;

/// <summary>
/// 判定桌面程式是否接受啟動引數。
/// </summary>
internal static class StartupArguments {
    private const string StartMinimizedArgument = "--start-minimized";
    // 介面當掉後重新啟動自己時，DesktopKit 以這兩個前綴傳遞前一個處理序與觸發原因。
    private const string RestartAfterPrefix = "--desktopkit-restart-after=";
    private const string RestartTriggerPrefix = "--desktopkit-restart-trigger=";

    /// <summary>
    /// 判定所有引數是否都是桌面程式認得的引數。
    /// </summary>
    /// <param name="arguments">啟動引數。</param>
    /// <returns>沒有引數或每一個引數都認得時回傳 <see langword="true" />；否則回傳 <see langword="false" />。</returns>
    public static bool AreSupported(IReadOnlyList<string> arguments) {
        ArgumentNullException.ThrowIfNull(arguments);

        return arguments.All(IsSupported);
    }

    private static bool IsSupported(string argument) {
        return string.Equals(argument, StartMinimizedArgument, StringComparison.Ordinal)
            || argument.StartsWith(RestartAfterPrefix, StringComparison.Ordinal)
            || argument.StartsWith(RestartTriggerPrefix, StringComparison.Ordinal);
    }
}
