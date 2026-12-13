using System.Text.Json;

namespace SqlServerMcp.Server.Tests.Support;

/// <summary>
/// The error of a JSON-RPC response (no "result"), read from the response body as the client would read it.
/// Used when the server rejects a request at the protocol level, e.g. a tools/call for a tool that does not exist.
/// </summary>
/// <param name="Code">The JSON-RPC error code, e.g. -32602 (invalid params).</param>
/// <param name="Message">The error message.</param>
internal sealed record JsonRpcErrorResponse(int Code, string Message)
{
    /// <summary>
    /// Parses the body of a JSON-RPC error response sent as Server-Sent Events (event: message / data: …).
    /// </summary>
    /// <remarks>
    /// A response with a "result" instead of an "error" fails the test, with a message that says so.
    /// </remarks>
    internal static JsonRpcErrorResponse Parse(string body)
    {
        // The stateless transport sends one event per request: a single "data:" line with the JSON-RPC error response.
        var dataLine = body.Split('\n').Single(line => line.StartsWith("data:", StringComparison.Ordinal));

        var json = dataLine["data:".Length..];

        using var jsonDoc = JsonDocument.Parse(json);

        Assert.True(jsonDoc.RootElement.TryGetProperty("error", out var error), "The response has no 'error' property.");

        var code = error.GetProperty("code").GetInt32();
        var message = error.GetProperty("message").GetString() ?? throw new InvalidOperationException("The 'message' property is null.");

        return new JsonRpcErrorResponse(code, message);
    }
}
