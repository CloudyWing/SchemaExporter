using System.Net.Http;
using System.Net.WebSockets;
using System.Text;
using System.Text.Json.Nodes;

namespace CloudyWing.SchemaExporter.Desktop.UITests;

/// <summary>
/// 經由 WebView2 的遠端偵錯介面在受測程式的網頁內執行指令碼。
/// </summary>
/// <remarks>
/// 只用於 UI Automation 無法做到或無法觀察的情況：<c>settings#updates</c> 在畫面上只有更新就緒提示這一個入口，
/// 測試環境不會有可套用的更新，因此直接呼叫 Blazor 的導覽；另用於確認網頁有沒有收到 click。
/// </remarks>
internal static class WebViewNavigator {
    public static Task NavigateAsync(int port, string uri) {
        return EvaluateAsync(port, $"Blazor.navigateTo('{uri}')");
    }

    public static async Task<JsonNode?> EvaluateAsync(int port, string expression) {
        using CancellationTokenSource timeout = new(TimeSpan.FromSeconds(30));
        using HttpClient client = new();
        string targets = await client.GetStringAsync(new Uri($"http://127.0.0.1:{port}/json/list"), timeout.Token);
        string socketUrl = JsonNode.Parse(targets)!.AsArray()
            .First(x => x!["type"]!.GetValue<string>() == "page")!["webSocketDebuggerUrl"]!.GetValue<string>();

        using ClientWebSocket socket = new();
        await socket.ConnectAsync(new Uri(socketUrl), timeout.Token);
        JsonObject command = new() {
            ["id"] = 1,
            ["method"] = "Runtime.evaluate",
            ["params"] = new JsonObject { ["expression"] = expression, ["returnByValue"] = true }
        };
        await socket.SendAsync(Encoding.UTF8.GetBytes(command.ToJsonString()), WebSocketMessageType.Text, true, timeout.Token);

        byte[] buffer = new byte[4096];
        using MemoryStream message = new();
        ValueWebSocketReceiveResult received;
        do {
            received = await socket.ReceiveAsync(buffer.AsMemory(), timeout.Token);
            message.Write(buffer, 0, received.Count);
        } while (!received.EndOfMessage);

        JsonNode response = JsonNode.Parse(message.ToArray())!;
        Assert.That(response["result"]?["exceptionDetails"], Is.Null, response.ToJsonString());
        return response["result"]?["result"]?["value"];
    }
}
