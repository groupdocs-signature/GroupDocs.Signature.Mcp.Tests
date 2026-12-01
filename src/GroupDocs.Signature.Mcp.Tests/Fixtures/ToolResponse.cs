using System.Text.Json;
using ModelContextProtocol.Protocol;

namespace GroupDocs.Signature.Mcp.IntegrationTests.Fixtures;

/// Helpers for reading `CallToolResult` contents. GroupDocs.Signature.Mcp tools
/// return a single `TextContentBlock`, sometimes carrying a JSON document and
/// sometimes a plain message.
internal static class ToolResponse
{
    public static string Text(CallToolResult result)
    {
        var block = result.Content
            .OfType<TextContentBlock>()
            .FirstOrDefault()
            ?? throw new InvalidOperationException(
                "Tool response contained no TextContentBlock.");

        return block.Text ?? string.Empty;
    }

    /// Unlicensed servers put "[Evaluation mode] Results may be limited." (and a blank line) in
    /// front of the JSON of the search tools and, since 26.12.0, of `verify`. Returns the body
    /// from the first '{' on when the text starts with that notice; otherwise the text unchanged.
    public static string WithoutEvaluationNotice(string text)
    {
        if (!text.StartsWith("[Evaluation mode]", StringComparison.Ordinal))
            return text;
        var brace = text.IndexOf('{');
        return brace < 0 ? text : text[brace..];
    }

    public static JsonElement Json(CallToolResult result)
    {
        var text = WithoutEvaluationNotice(Text(result));
        try
        {
            return JsonDocument.Parse(text).RootElement.Clone();
        }
        catch (JsonException ex)
        {
            throw new InvalidOperationException(
                $"Tool response was not valid JSON. Body:\n{text}", ex);
        }
    }
}
