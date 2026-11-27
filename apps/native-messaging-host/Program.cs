using System.Buffers.Binary;
using System.IO.Pipes;
using System.Security.Principal;
using System.Text;
using System.Text.Json;
using FocusForge.Contracts;

const string pipeName = "FocusForge.Service.v1";
const int maxMessageBytes = 64 * 1024;
var jsonOptions = new JsonSerializerOptions(JsonSerializerDefaults.Web);
using var input = Console.OpenStandardInput();
using var output = Console.OpenStandardOutput();

while (true)
{
    var lengthBuffer = new byte[4];
    if (!await ReadExactlyOrEofAsync(input, lengthBuffer)) break;
    var length = BinaryPrimitives.ReadInt32LittleEndian(lengthBuffer);
    if (length is <= 0 or > maxMessageBytes)
    {
        await WriteNativeAsync(output, new NativeResponse(false, null, "Invalid native message length."));
        break;
    }

    var messageBuffer = new byte[length];
    if (!await ReadExactlyOrEofAsync(input, messageBuffer)) break;
    NativeResponse response;
    try
    {
        using var message = JsonDocument.Parse(messageBuffer);
        response = await HandleMessageAsync(message.RootElement);
    }
    catch (JsonException)
    {
        response = new(false, null, "The extension sent malformed JSON.");
    }
    catch (Exception exception) when (exception is IOException or TimeoutException or InvalidOperationException)
    {
        response = new(false, null, exception.Message);
    }
    await WriteNativeAsync(output, response);
}

async Task<NativeResponse> HandleMessageAsync(JsonElement message)
{
    if (message.ValueKind != JsonValueKind.Object
        || !message.TryGetProperty("version", out var version)
        || version.GetInt32() != 1
        || !message.TryGetProperty("type", out var typeElement))
    {
        return new(false, null, "Unsupported native message.");
    }

    var type = typeElement.GetString();
    PipeRequest request;
    switch (type)
    {
        case "getPolicy":
            request = new(1, "extension.getPolicy");
            break;
        case "recordBlockedWebsite":
            var domain = RequiredString(message, "domain", 253);
            string? ruleId = null;
            if (message.TryGetProperty("ruleId", out var ruleIdElement)
                && ruleIdElement.ValueKind == JsonValueKind.String)
            {
                ruleId = ruleIdElement.GetString();
            }
            request = new(1, "attempt.recordWebsite", JsonSerializer.SerializeToElement(new { domain, ruleId }, jsonOptions));
            break;
        case "recordWebsiteUsage":
            var usageDomain = RequiredString(message, "domain", 253);
            if (!message.TryGetProperty("activeSeconds", out var secondsElement)
                || !secondsElement.TryGetInt32(out var activeSeconds)
                || activeSeconds is < 1 or > 300)
                return new(false, null, "activeSeconds is invalid.");
            request = new(1, "usage.recordWebsite", JsonSerializer.SerializeToElement(
                new { domain = usageDomain, activeSeconds }, jsonOptions));
            break;
        default:
            return new(false, null, "Native message type is not allowed.");
    }

    using var pipe = new NamedPipeClientStream(
        ".", pipeName, PipeDirection.InOut, PipeOptions.Asynchronous,
        TokenImpersonationLevel.Impersonation);
    using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(5));
    await pipe.ConnectAsync(timeout.Token);
    await using var writer = new StreamWriter(pipe, new UTF8Encoding(false), 4096, leaveOpen: true) { AutoFlush = true };
    using var reader = new StreamReader(pipe, Encoding.UTF8, false, 4096, leaveOpen: true);
    await writer.WriteLineAsync(JsonSerializer.Serialize(request, jsonOptions));
    var responseLine = await reader.ReadLineAsync(timeout.Token)
        ?? throw new InvalidOperationException("FocusForgeService returned no response.");
    using var responseDocument = JsonDocument.Parse(responseLine);
    var root = responseDocument.RootElement;
    if (!root.TryGetProperty("success", out var success) || !success.GetBoolean())
    {
        var error = root.TryGetProperty("error", out var errorElement)
            ? errorElement.GetString()
            : "FocusForgeService rejected the request.";
        return new(false, null, error);
    }
    return new(true, root.GetProperty("data").Clone(), null);
}

async Task<bool> ReadExactlyOrEofAsync(Stream stream, Memory<byte> buffer)
{
    var offset = 0;
    while (offset < buffer.Length)
    {
        var read = await stream.ReadAsync(buffer[offset..]);
        if (read == 0) return false;
        offset += read;
    }
    return true;
}

async Task WriteNativeAsync(Stream stream, NativeResponse response)
{
    var payload = JsonSerializer.SerializeToUtf8Bytes(response, jsonOptions);
    var header = new byte[4];
    BinaryPrimitives.WriteInt32LittleEndian(header, payload.Length);
    await stream.WriteAsync(header);
    await stream.WriteAsync(payload);
    await stream.FlushAsync();
}

static string RequiredString(JsonElement message, string propertyName, int maxLength)
{
    if (!message.TryGetProperty(propertyName, out var element) || element.ValueKind != JsonValueKind.String)
        throw new InvalidOperationException($"{propertyName} is required.");
    var value = element.GetString()?.Trim();
    if (string.IsNullOrWhiteSpace(value) || value.Length > maxLength)
        throw new InvalidOperationException($"{propertyName} is invalid.");
    return value;
}

internal sealed record NativeResponse(bool Success, JsonElement? Data, string? Error);
