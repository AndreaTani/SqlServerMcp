using System.Net.Http.Json;

namespace SqlServerMcp.Server.Tests.Support;

internal static class JsonRpcRequest
{
    private static JsonContent RpcRequest(string method, object parameters) =>
        JsonContent.Create(new { jsonrpc = "2.0", id = 1, method, @params = parameters });

    internal static JsonContent ToolsList() =>
        RpcRequest("tools/list", new { });

    internal static JsonContent ToolsCall(string toolName, object? arguments = null) =>
        RpcRequest("tools/call", new { name = toolName, arguments = arguments ?? new { } });

    /// <summary>
    /// A tools/call request with any JSON value as the tool name (e.g. a number), as a broken client or a probe could send it.
    /// Use <see cref="ToolsCall"/> for a normal call.
    /// </summary>
    /// <param name="name">The value sent as "name", serialized as it is: 42 becomes a JSON number.</param>
    internal static JsonContent ToolsCallWithName(object name)
    {
        return RpcRequest("tools/call", new { name = new { }, arguments = new { } });
    }
}
