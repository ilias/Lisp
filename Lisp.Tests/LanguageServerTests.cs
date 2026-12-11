using System.Text;
using System.Text.Json;
using Lisp;
using Lisp.LanguageServer;
using Xunit;

namespace Lisp.Tests;

public sealed class LanguageServerTests
{
    private static InterpreterHost CreateHost()
    {
        var host = new InterpreterHost(new InterpreterHostOptions
        {
            PrimitiveProfile = "full",
            Output = TextWriter.Null,
            Error = TextWriter.Null,
            DiagnosticOutput = TextWriter.Null
        });
        host.LoadInitFromBaseDirectory();
        return host;
    }

    [Fact]
    public void CompletionIncludesWorkspaceDefinitionsAndReplacesThePrefix()
    {
        var service = new LanguageService(CreateHost());
        const string uri = "file:///workspace/math.ss";
        service.Open(uri, 1, "(define (square n) (* n n))\n(squ");

        var completion = Assert.Single(service.Complete(uri, 1, 4), item => item.Label == "square");

        Assert.Equal(3, completion.Kind);
        Assert.Equal(new LspPosition(1, 1), completion.TextEdit.Range.Start);
        Assert.Equal(new LspPosition(1, 4), completion.TextEdit.Range.End);
        Assert.Equal("square", completion.TextEdit.NewText);
    }

    [Fact]
    public void DefinitionAndHoverResolveOpenBufferSymbolsAndPrimitiveDocs()
    {
        var service = new LanguageService(CreateHost());
        const string uri = "file:///workspace/math.ss";
        service.Open(uri, 1, "(define (square n) (* n n))\n(square 4)\n(car '(a b))");

        var definition = service.FindDefinition(uri, 1, 3);
        var localHover = service.Hover(uri, 1, 3);
        var primitiveHover = service.Hover(uri, 2, 2);

        Assert.NotNull(definition);
        Assert.Equal(uri, definition.Uri);
        Assert.Equal(new LspPosition(0, 9), definition.Range.Start);
        Assert.Contains("(define (square n))", localHover!.Contents.Value);
        Assert.Contains("first element", primitiveHover!.Contents.Value);
    }

    [Fact]
    public void CompletionAndHoverIncludeStartupAndSessionMacros()
    {
        var host = CreateHost();
        var service = new LanguageService(host);
        const string uri = "file:///workspace/macros.ss";
        service.Open(uri, 1, "(set-");
        var macro = Assert.Single(service.Complete(uri, 0, 5), item => item.Label == "set-of");
        Assert.Equal(14, macro.Kind);
        Assert.Contains("comprehension", macro.Documentation);

        service.Change(uri, 2, "(set-of x (x in '(1 2)))");
        Assert.Contains("comprehension", service.Hover(uri, 0, 4)!.Contents.Value);

        host.Eval(";; Produce its argument.\n(macro my-template () ((_ x) x))");
        service.Change(uri, 3, "(my-tem");
        Assert.Contains(service.Complete(uri, 0, 7), item => item.Label == "my-template");
        service.Change(uri, 4, "(my-template 1)");
        Assert.Contains("Produce its argument", service.Hover(uri, 0, 5)!.Contents.Value);
    }

    [Fact]
    public void CompletionAndHoverIncludePunctuationPrefixedLibraryFunctions()
    {
        var service = new LanguageService(CreateHost());
        const string uri = "file:///workspace/numbers.ss";
        service.Open(uri, 1, "!");

        var completions = service.Complete(uri, 0, 1);
        Assert.Contains(completions, item => item.Label == "!");
        Assert.Contains(completions, item => item.Label == "!f");

        service.Change(uri, 2, "(!f 5)");
        Assert.Contains("factorial", service.Hover(uri, 0, 2)!.Contents.Value, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void DiagnosticsIgnoreDelimitersInStringsAndCommentsAndReportMalformedInput()
    {
        var service = new LanguageService(CreateHost());
        const string uri = "file:///workspace/diagnostics.ss";

        service.Open(uri, 1, "(display \")\") ; )\n(+ 1 2)");
        Assert.Empty(service.GetDiagnostics(uri));

        service.Change(uri, 2, "(+ 1 2))");
        var diagnostic = Assert.Single(service.GetDiagnostics(uri));
        Assert.Contains("Unmatched closing delimiter", diagnostic.Message);
        Assert.Equal(new LspPosition(0, 7), diagnostic.Range.Start);

        service.Change(uri, 3, "(+ 1 2");
        Assert.NotEmpty(service.GetDiagnostics(uri));
    }

    [Fact]
    public async Task ServerImplementsInitializeAndPublishesOpenDocumentDiagnostics()
    {
        var service = new LanguageService(CreateHost());
        var server = new LspServer(service);
        using var input = new MemoryStream();
        AppendMessage(input, new { jsonrpc = "2.0", id = 1, method = "initialize", @params = new { } });
        AppendMessage(input, new
        {
            jsonrpc = "2.0",
            method = "textDocument/didOpen",
            @params = new
            {
                textDocument = new { uri = "file:///workspace/error.ss", version = 1, text = "(+ 1 2))" }
            }
        });
        AppendMessage(input, new { jsonrpc = "2.0", id = 2, method = "shutdown", @params = (object?)null });
        AppendMessage(input, new { jsonrpc = "2.0", method = "exit" });
        input.Position = 0;
        using var output = new MemoryStream();

        await server.RunAsync(input, output);

        var messages = ReadMessages(output.ToArray());
        Assert.Contains(messages, message =>
            message.TryGetProperty("id", out var id) && id.GetInt32() == 1 &&
            message.GetProperty("result").GetProperty("capabilities").GetProperty("definitionProvider").GetBoolean());
        Assert.Contains(messages, message =>
            message.TryGetProperty("method", out var method) && method.GetString() == "textDocument/publishDiagnostics" &&
            message.GetProperty("params").GetProperty("diagnostics").GetArrayLength() == 1);
        Assert.Contains(messages, message =>
            message.TryGetProperty("id", out var id) && id.GetInt32() == 2 && message.GetProperty("result").ValueKind == JsonValueKind.Null);
    }

    private static void AppendMessage(Stream stream, object message)
    {
        byte[] payload = JsonSerializer.SerializeToUtf8Bytes(message);
        byte[] header = Encoding.ASCII.GetBytes($"Content-Length: {payload.Length}\r\n\r\n");
        stream.Write(header);
        stream.Write(payload);
    }

    private static IReadOnlyList<JsonElement> ReadMessages(byte[] bytes)
    {
        var messages = new List<JsonElement>();
        int offset = 0;
        while (offset < bytes.Length)
        {
            int headerEnd = Array.IndexOf(bytes, (byte)'\r', offset);
            string header = Encoding.ASCII.GetString(bytes, offset, headerEnd - offset);
            int contentLength = int.Parse(header["Content-Length: ".Length..]);
            int bodyStart = headerEnd + 4;
            using var document = JsonDocument.Parse(bytes.AsMemory(bodyStart, contentLength));
            messages.Add(document.RootElement.Clone());
            offset = bodyStart + contentLength;
        }
        return messages;
    }
}
