using System.IO.Pipes;
using System.Security.Principal;
using System.Text;
using System.Text.Json;
using FocusForge.Contracts;

namespace FocusForge.TrayAgent;

internal static class ServiceClient
{
    private const string PipeName = "FocusForge.Service.v1";
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);

    public static async Task<JsonElement> RequestAsync(
        string operation,
        object? payload = null,
        CancellationToken cancellationToken = default)
    {
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timeout.CancelAfter(TimeSpan.FromSeconds(4));
        using var pipe = new NamedPipeClientStream(
            ".", PipeName, PipeDirection.InOut, PipeOptions.Asynchronous,
            TokenImpersonationLevel.Impersonation);
        await pipe.ConnectAsync(timeout.Token);
        await using var writer = new StreamWriter(
            pipe, new UTF8Encoding(false), 4096, leaveOpen: true) { AutoFlush = true };
        using var reader = new StreamReader(pipe, Encoding.UTF8, false, 4096, leaveOpen: true);
        JsonElement? payloadElement = payload is null
            ? null
            : JsonSerializer.SerializeToElement(payload, JsonOptions);
        await writer.WriteLineAsync(JsonSerializer.Serialize(
            new PipeRequest(1, operation, payloadElement), JsonOptions));
        var line = await reader.ReadLineAsync(timeout.Token)
            ?? throw new IOException("FocusForgeService returned no response.");
        using var document = JsonDocument.Parse(line);
        var root = document.RootElement;
        if (!root.GetProperty("success").GetBoolean())
            throw new InvalidOperationException(root.GetProperty("error").GetString());
        return root.GetProperty("data").Clone();
    }
}
