using Lisp;

internal static class LanguageToolEndpoints
{
    public static void MapLanguageToolEndpoints(this WebApplication app)
    {
        app.MapPost("/api/language/document", (LanguageDocumentRequest request, LispSessionStore store) =>
        {
            if (string.IsNullOrWhiteSpace(request.Uri) || request.Version < 0 || request.Text is null)
                return Results.BadRequest(new { error = "uri, non-negative version, and text are required" });
            if (!store.TryGet(request.SessionId, out var session))
                return Results.NotFound(new { error = "session not found" });

            var diagnostics = session.UpdateLanguageDocument(request.Uri, request.Version, request.Text);
            return diagnostics is null
                ? Results.Conflict(new { error = "session is evaluating" })
                : Results.Ok(new LanguageDocumentResponse(diagnostics));
        }).WithName("UpdateLanguageDocument").WithSummary("Update an open editor buffer and return language diagnostics");

        app.MapPost("/api/language/document/close", (CloseLanguageDocumentRequest request, LispSessionStore store) =>
        {
            if (string.IsNullOrWhiteSpace(request.Uri))
                return Results.BadRequest(new { error = "uri is required" });
            if (!store.TryGet(request.SessionId, out var session))
                return Results.NotFound(new { error = "session not found" });

            return session.CloseLanguageDocument(request.Uri)
                ? Results.Ok(new { closed = true })
                : Results.Conflict(new { error = "session is evaluating" });
        }).WithName("CloseLanguageDocument").WithSummary("Remove an editor buffer from language-service state");

        app.MapPost("/api/language/hover", (LanguagePositionRequest request, LispSessionStore store) =>
        {
            if (!TryValidatePosition(request.Uri, request.Line, request.Character, out var error))
                return Results.BadRequest(new { error });
            if (!store.TryGet(request.SessionId, out var session))
                return Results.NotFound(new { error = "session not found" });

            return session.TryGetLanguageHover(request.Uri!, request.Line, request.Character, out var hover)
                ? Results.Ok(new LanguageHoverResponse(hover))
                : Results.Conflict(new { error = "session is evaluating" });
        }).WithName("GetLanguageHover").WithSummary("Get symbol documentation at an editor position");

        app.MapPost("/api/language/definition", (LanguagePositionRequest request, LispSessionStore store) =>
        {
            if (!TryValidatePosition(request.Uri, request.Line, request.Character, out var error))
                return Results.BadRequest(new { error });
            if (!store.TryGet(request.SessionId, out var session))
                return Results.NotFound(new { error = "session not found" });

            return session.TryFindLanguageDefinition(request.Uri!, request.Line, request.Character, out var definition)
                ? Results.Ok(new LanguageDefinitionResponse(definition))
                : Results.Conflict(new { error = "session is evaluating" });
        }).WithName("FindLanguageDefinition").WithSummary("Find an open-buffer definition at an editor position");
    }

    private static bool TryValidatePosition(string? uri, int line, int character, out string error)
    {
        if (string.IsNullOrWhiteSpace(uri) || line < 0 || character < 0)
        {
            error = "uri and non-negative line and character are required";
            return false;
        }

        error = string.Empty;
        return true;
    }
}

/// <summary>Payload containing the latest text for an editor document.</summary>
internal sealed record LanguageDocumentRequest(string? SessionId, string? Uri, int Version, string Text);

/// <summary>Payload identifying a document to remove from language-service state.</summary>
internal sealed record CloseLanguageDocumentRequest(string? SessionId, string? Uri);

/// <summary>Payload identifying an editor position for hover or definition lookup.</summary>
internal sealed record LanguagePositionRequest(string? SessionId, string? Uri, int Line, int Character);

/// <summary>Reader errors and semantic warnings for an open editor document.</summary>
internal sealed record LanguageDocumentResponse(IReadOnlyList<LspDiagnostic> Diagnostics);

/// <summary>Hover documentation for the symbol at an editor position.</summary>
internal sealed record LanguageHoverResponse(LspHover? Hover);

/// <summary>Open-buffer definition for the symbol at an editor position.</summary>
internal sealed record LanguageDefinitionResponse(LspLocation? Definition);

/// <summary>Completion suggestions and language diagnostics for an editor position.</summary>
internal sealed record LanguageCompletionResult(CompletionItem[] Items, IReadOnlyList<LspDiagnostic> Diagnostics);
