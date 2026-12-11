using System.Globalization;
using System.Text;
using System.Text.Json;
using Lisp;

namespace Lisp.LanguageServer;

internal sealed class LspServer(LanguageService languageService)
{
    private const int MaximumMessageLength = 16 * 1024 * 1024;
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);

    public async Task RunAsync(Stream input, Stream output, CancellationToken cancellationToken = default)
    {
        while (await ReadMessageAsync(input, cancellationToken) is { } payload)
        {
            using var document = JsonDocument.Parse(payload);
            var root = document.RootElement;
            if (!root.TryGetProperty("method", out var methodElement))
                continue;

            string method = methodElement.GetString() ?? string.Empty;
            bool hasId = root.TryGetProperty("id", out var idElement);
            JsonElement id = hasId ? idElement.Clone() : default;
            JsonElement parameters = root.TryGetProperty("params", out var paramsElement)
                ? paramsElement
                : default;

            if (method == "exit")
                return;

            object? result = null;
            bool hasResult = true;
            switch (method)
            {
                case "initialize":
                    result = CreateInitializeResult();
                    break;
                case "initialized":
                case "$/cancelRequest":
                    hasResult = false;
                    break;
                case "shutdown":
                    result = null;
                    break;
                case "textDocument/didOpen":
                    string openedUri = HandleDidOpen(parameters);
                    await PublishDiagnosticsAsync(output, openedUri, cancellationToken);
                    hasResult = false;
                    break;
                case "textDocument/didChange":
                    string changedUri = HandleDidChange(parameters);
                    await PublishDiagnosticsAsync(output, changedUri, cancellationToken);
                    hasResult = false;
                    break;
                case "textDocument/didClose":
                    string closedUri = HandleDidClose(parameters);
                    await PublishDiagnosticsAsync(output, closedUri, cancellationToken);
                    hasResult = false;
                    break;
                case "textDocument/completion":
                    result = HandleCompletion(parameters);
                    break;
                case "textDocument/hover":
                    result = HandleHover(parameters);
                    break;
                case "textDocument/definition":
                    result = HandleDefinition(parameters);
                    break;
                default:
                    if (hasId)
                    {
                        await WriteMessageAsync(output, new
                        {
                            jsonrpc = "2.0",
                            id,
                            error = new { code = -32601, message = $"Method not found: {method}" }
                        }, cancellationToken);
                    }
                    continue;
            }

            if (hasId && hasResult)
                await WriteMessageAsync(output, new { jsonrpc = "2.0", id, result }, cancellationToken);
        }
    }

    private static object CreateInitializeResult() => new
    {
        capabilities = new
        {
            textDocumentSync = new { openClose = true, change = 1 },
            completionProvider = new { resolveProvider = false, triggerCharacters = new[] { "(" } },
            hoverProvider = true,
            definitionProvider = true
        },
        serverInfo = new { name = "Lisp Language Server", version = "1.0.0" }
    };

    private string HandleDidOpen(JsonElement parameters)
    {
        var textDocument = parameters.GetProperty("textDocument");
        string uri = textDocument.GetProperty("uri").GetString()!;
        int version = textDocument.TryGetProperty("version", out var versionElement) ? versionElement.GetInt32() : 0;
        string text = textDocument.GetProperty("text").GetString() ?? string.Empty;
        languageService.Open(uri, version, text);
        return uri;
    }

    private string HandleDidChange(JsonElement parameters)
    {
        var textDocument = parameters.GetProperty("textDocument");
        string uri = textDocument.GetProperty("uri").GetString()!;
        int version = textDocument.TryGetProperty("version", out var versionElement) ? versionElement.GetInt32() : 0;
        var changes = parameters.GetProperty("contentChanges");
        if (changes.GetArrayLength() == 0)
            return uri;

        string text = changes[changes.GetArrayLength() - 1].GetProperty("text").GetString() ?? string.Empty;
        languageService.Change(uri, version, text);
        return uri;
    }

    private string HandleDidClose(JsonElement parameters)
    {
        string uri = parameters.GetProperty("textDocument").GetProperty("uri").GetString()!;
        languageService.Close(uri);
        return uri;
    }

    private object HandleCompletion(JsonElement parameters)
    {
        var (uri, line, character) = ReadDocumentPosition(parameters);
        var items = languageService.Complete(uri, line, character);
        return new { isIncomplete = false, items };
    }

    private object? HandleHover(JsonElement parameters)
    {
        var (uri, line, character) = ReadDocumentPosition(parameters);
        return languageService.Hover(uri, line, character);
    }

    private object? HandleDefinition(JsonElement parameters)
    {
        var (uri, line, character) = ReadDocumentPosition(parameters);
        return languageService.FindDefinition(uri, line, character);
    }

    private async Task PublishDiagnosticsAsync(Stream output, string uri, CancellationToken cancellationToken)
    {
        await WriteMessageAsync(output, new
        {
            jsonrpc = "2.0",
            method = "textDocument/publishDiagnostics",
            @params = new { uri, diagnostics = languageService.GetDiagnostics(uri) }
        }, cancellationToken);
    }

    private static (string Uri, int Line, int Character) ReadDocumentPosition(JsonElement parameters)
    {
        string uri = parameters.GetProperty("textDocument").GetProperty("uri").GetString()!;
        var position = parameters.GetProperty("position");
        return (uri, position.GetProperty("line").GetInt32(), position.GetProperty("character").GetInt32());
    }

    private static async Task<byte[]?> ReadMessageAsync(Stream input, CancellationToken cancellationToken)
    {
        var header = new List<byte>(128);
        byte[] oneByte = new byte[1];
        while (true)
        {
            int read = await input.ReadAsync(oneByte.AsMemory(), cancellationToken);
            if (read == 0)
            {
                if (header.Count == 0)
                    return null;
                throw new EndOfStreamException("Unexpected end of stream in an LSP message header.");
            }

            header.Add(oneByte[0]);
            if (header.Count > 8192)
                throw new InvalidDataException("LSP message header exceeds 8192 bytes.");

            int count = header.Count;
            if (count >= 4 &&
                header[count - 4] == '\r' &&
                header[count - 3] == '\n' &&
                header[count - 2] == '\r' &&
                header[count - 1] == '\n')
                break;
        }

        string headerText = Encoding.ASCII.GetString(header.ToArray());
        int contentLength = -1;
        foreach (string line in headerText.Split("\r\n", StringSplitOptions.RemoveEmptyEntries))
        {
            int separator = line.IndexOf(':');
            if (separator <= 0 || !line[..separator].Equals("Content-Length", StringComparison.OrdinalIgnoreCase))
                continue;
            if (!int.TryParse(line[(separator + 1)..].Trim(), NumberStyles.None, CultureInfo.InvariantCulture, out contentLength))
                throw new InvalidDataException("Invalid LSP Content-Length header.");
        }

        if (contentLength < 0 || contentLength > MaximumMessageLength)
            throw new InvalidDataException("LSP Content-Length is missing or exceeds the supported size.");

        byte[] payload = new byte[contentLength];
        await input.ReadExactlyAsync(payload, cancellationToken);
        return payload;
    }

    private static async Task WriteMessageAsync(Stream output, object message, CancellationToken cancellationToken)
    {
        byte[] payload = JsonSerializer.SerializeToUtf8Bytes(message, JsonOptions);
        byte[] header = Encoding.ASCII.GetBytes($"Content-Length: {payload.Length}\r\n\r\n");
        await output.WriteAsync(header, cancellationToken);
        await output.WriteAsync(payload, cancellationToken);
        await output.FlushAsync(cancellationToken);
    }
}
