using System.Text.Json;

namespace SqlServerMcp.Server.Tests.Support;

/// <summary>
/// The result of a tools/call request, read from the response body as the agent would read it.
/// Compare <see cref="Text"/> with <see cref="Assert.Equal{T}(T, T)"/>: the raw body escapes characters
/// such as apostrophes (\u0027), so searching it for a message does not work.
/// </summary>
/// <param name="IsError"><see langword="true"/> if the tool reported an error (isError in the MCP result).</param>
/// <param name="Text">The text of the single content block.</param>
internal sealed record ToolCallResponse(bool IsError, string Text)
{
    /// <summary>
    /// Parses the body of a tools/call response sent as Server-Sent Events (event: message / data: …).
    /// </summary>
    /// <remarks>
    /// Fails the test if the result does not contain exactly one content block.
    /// A JSON-RPC error (e.g. an unknown tool) has no "result" and throws <see cref="KeyNotFoundException"/>.
    /// </remarks>
    internal static ToolCallResponse Parse(string body)
    {
        // The stateless transport sends one event per request: a single "data:" line with the JSON-RPC response.
        var dataLine = body.Split('\n').Single(line => line.StartsWith("data:", StringComparison.Ordinal));

        var json = dataLine["data:".Length..];

        using var jsonDoc = JsonDocument.Parse(json);

        var result = jsonDoc.RootElement.GetProperty("result");

        var block = Assert.Single(result.GetProperty("content").EnumerateArray());
        var text = block.GetProperty("text").GetString() ?? throw new InvalidOperationException("The 'text' property is null.");

        // The SDK may omit isError on success: missing means false.
        var isError = result.TryGetProperty("isError", out var isErrorProp) && isErrorProp.GetBoolean();
        return new ToolCallResponse(isError, text);
    }
}
