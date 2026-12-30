using System.Net;
using System.Text.Json.Nodes;

using Microsoft.Extensions.Primitives;

using ModelContextProtocol;
using ModelContextProtocol.Protocol;
using ModelContextProtocol.Server;

using SqlServerMcp.Server.Security;

namespace SqlServerMcp.Server.Filters;

/// <summary>
/// Rejects the MCP requests the SDK would answer with an exception, before they reach its error handling: a tools/call for a tool
/// that does not exist, without an argument the tool's input schema marks as required, or with an argument that does not match the schema.
/// Registered in Program.cs with <see cref="WithRequestValidation"/>.
/// </summary>
/// <remarks>
/// Without these filters the SDK answers the same requests itself, but logs an Error (ToolCallError) that anyone with the API key could trigger at will,
/// and repeats the tool name sent by the client. Here the agent gets a clear message and the operator a security event
/// with the IDs in <see cref="SecurityLogEvents"/> (3000–3999), documented in SECURITY.md.
/// The messages may name our tools and their arguments, which are public in tools/list, but never repeat a value sent by the client.
/// </remarks>
internal static partial class McpRequestFilters
{
    /// <summary>
    /// Message of the JSON-RPC error (-32602, invalid params) for a tools/call request naming a tool that does not exist.
    /// Fixed on purpose: the name sent by the client is never repeated.
    /// </summary>
    public const string UnknownToolMessage = "Unknown tool. Call tools/list to see the available tools.";

    /// <summary>Returns the message for a tools/call request without one or more required arguments.</summary>
    /// <param name="toolName">The name of the tool, as registered on the server.</param>
    /// <param name="argumentNames">The missing arguments, as named in the tool's input schema; listed in this order.</param>
    public static string MissingArgumentsMessage(string toolName, IEnumerable<string> argumentNames)
    {
        return $"Missing required argument(s) for {toolName}: {string.Join(", ", argumentNames)}. See the tool's input schema in tools/list.";
    }

    /// <summary>Returns the message for a tools/call request with an argument that does not match the tool's input schema.</summary>
    /// <param name="toolName">The name of the tool, as registered on the server.</param>
    /// <param name="mismatch">What <see cref="ArgumentSchemaChecker"/> found.</param>
    public static string WrongArgumentMessage(string toolName, ArgumentMismatch mismatch)
    {
        var position = mismatch.Position;

        if (mismatch.ValidNames is not null)
        {
            return $"Wrong argument for {toolName}: {position} contains an unknown name. The valid names are: {string.Join(", ", mismatch.ValidNames)}.";
        }

        return $"Wrong argument for {toolName}: {position} is missing, has the wrong type or is not one of the allowed values. See the tool's input schema in tools/list.";
    }

    /// <summary>
    /// Registers the filters that reject the wrong tool calls: an unknown tool (message filter), then a missing required argument
    /// and an argument that does not match the schema (call tool filters, in this order).
    /// </summary>
    /// <param name="builder">The builder returned by AddMcpServer.</param>
    /// <returns>The same builder, so that the calls can be chained.</returns>
    public static IMcpServerBuilder WithRequestValidation(this IMcpServerBuilder builder)
    {
        return builder
            .WithMessageFilters(filters => filters.AddIncomingFilter(RejectUnknownTool))
            .WithRequestFilters(filters => filters.AddCallToolFilter(RejectMissingArguments).AddCallToolFilter(RejectWrongArguments));
    }

    /// <summary>
    /// Message filter: answers a tools/call for a tool that does not exist with a JSON-RPC error (-32602, invalid params),
    /// logs <see cref="SecurityLogEvents.UnknownTool"/> and does not pass the message on.
    /// </summary>
    /// <remarks>
    /// It has to be a message filter: a call tool filter sees unknown tools too, but it cannot answer with a protocol error
    /// without throwing, and an exception makes the SDK log an Error.
    /// The name is read with TryGetValue: a name that is missing or not a string is an unknown tool too.
    /// GetValue would throw instead, and the SDK would answer -32603 without logging anything.
    /// </remarks>
    private static McpMessageHandler RejectUnknownTool(McpMessageHandler next)
    {
        return async (context, cancellationToken) =>
        {
            string? toolName = null;

            // Only tools/call names a tool: every other message goes on unchanged.
            if (context.JsonRpcMessage is not JsonRpcRequest request || request.Method != RequestMethods.ToolsCall)
            {
                await next(context, cancellationToken);
                return;
            }

            if (request.Params?["name"] is JsonValue nameValue)
            {
                // The client can send anything as the name: missing, a number, an object. Only a string can name a tool; anything else leaves toolName null.
                _ = nameValue.TryGetValue(out toolName);
            }

            // A tool the server has: let the SDK run it.
            if (toolName is not null && context.Server.ServerOptions.ToolCollection?.TryGetPrimitive(toolName, out _) == true)
            {
                await next(context, cancellationToken);
                return;
            }

            var (logger, remoteIpAddress, userAgent) = GetLoggerAndCaller(context.Services);

            LogUnknownTool(logger, toolName?.Length ?? 0, remoteIpAddress, userAgent);

            // Answer here and do not call next: the SDK never sees the request, so it logs neither an Error nor the name.
            var error = new JsonRpcError
            {
                Id = request.Id,
                Error = new JsonRpcErrorDetail
                {
                    Code = (int)McpErrorCode.InvalidParams,
                    Message = UnknownToolMessage,
                },
            };
            await context.Server.SendMessageAsync(error, cancellationToken);
        };
    }

    /// <summary>
    /// Call tool filter: answers a tools/call without an argument that the tool's input schema marks as required
    /// with an error result (isError) naming the missing arguments, logs <see cref="SecurityLogEvents.MissingRequiredArgument"/>
    /// and does not run the tool.
    /// </summary>
    /// <remarks>
    /// Generic: it reads the required arguments from the input schema the SDK builds for every tool,
    /// so every tool is covered without code of its own.
    /// An argument sent as null counts as present: its value is for the tool to judge.
    /// An error result and not a protocol error, as the MCP specification asks for invalid input: the agent can read it and fix the call.
    /// </remarks>
    private static McpRequestHandler<CallToolRequestParams, CallToolResult> RejectMissingArguments(McpRequestHandler<CallToolRequestParams, CallToolResult> next)
    {
        return async (context, cancellationToken) =>
        {
            // Only a tool with required arguments has something to check (list_tables has none). Unknown tools never get here: the message filter has already answered them.
            if (context.MatchedPrimitive is not McpServerTool tool || !tool.ProtocolTool.InputSchema.TryGetProperty("required", out var requiredArguments))
            {
                return await next(context, cancellationToken);
            }

            // The input schema is built by the SDK from the tool's C# parameters, not sent by the client: the "required" entries are always strings.
            var missingArguments = new List<string>();

            foreach (var requiredArgument in requiredArguments.EnumerateArray())
            {
                var argumentName = requiredArgument.GetString();

                // Arguments is null when the client sends no "arguments" at all: then every required argument is missing.
                if (argumentName is not null && context.Params?.Arguments?.ContainsKey(argumentName) != true)
                {
                    missingArguments.Add(argumentName);
                }
            }

            // Nothing missing: let the tool run.
            if (missingArguments.Count == 0)
            {
                return await next(context, cancellationToken);
            }

            var (logger, remoteIpAddress, userAgent) = GetLoggerAndCaller(context.Services);

            // The tool and argument names come from the input schema, not from the request: they are safe to log.
            LogMissingRequiredArgument(logger, tool.ProtocolTool.Name, missingArguments, remoteIpAddress, userAgent);

            return ErrorResult(MissingArgumentsMessage(tool.ProtocolTool.Name, missingArguments));
        };
    }

    /// <summary>
    /// Call tool filter: answers a tools/call with an argument that does not match the tool's input schema (a text instead of a number,
    /// an unknown operator, a list without its groups, a name that does not exist) with an error result that says where it is,
    /// logs <see cref="SecurityLogEvents.WrongArgument"/> and does not run the tool.
    /// </summary>
    /// <remarks>
    /// Generic like <see cref="RejectMissingArguments"/>: it covers every tool, also the ones added later.
    /// It stops at the first mismatch: without the right types the rest of the request cannot be trusted.
    /// </remarks>
    private static McpRequestHandler<CallToolRequestParams, CallToolResult> RejectWrongArguments(McpRequestHandler<CallToolRequestParams, CallToolResult> next)
    {
        return async (context, cancellationToken) =>
        {
            if (context.MatchedPrimitive is not McpServerTool tool || context.Params?.Arguments is not { } arguments)
            {
                return await next(context, cancellationToken);
            }

            var mismatch = ArgumentSchemaChecker.FindMismatch(tool.ProtocolTool.InputSchema, arguments);

            // Everything matches: let the tool run.
            if (mismatch is null)
            {
                return await next(context, cancellationToken);
            }

            var (logger, remoteIpAddress, userAgent) = GetLoggerAndCaller(context.Services);

            LogWrongArgument(logger, tool.ProtocolTool.Name, mismatch.Position, remoteIpAddress, userAgent);

            return ErrorResult(WrongArgumentMessage(tool.ProtocolTool.Name, mismatch));
        };
    }

    /// <summary>
    /// What every security event of this class needs: the logger, and the IP address and User-Agent of the caller.
    /// </summary>
    private static (ILogger Logger, IPAddress? RemoteIpAddress, StringValues UserAgent) GetLoggerAndCaller(IServiceProvider? services)
    {
        // Never null over HTTP: if it were, it would be a bug in the SDK, not a wrong request.
        if (services is null)
        {
            throw new InvalidOperationException("The MCP SDK did not provide the services for this request.");
        }

        // CreateLogger with the type: a static class cannot be used in ILogger<T>.
        var logger = services.GetRequiredService<ILoggerFactory>().CreateLogger(typeof(McpRequestFilters));
        var httpContext = services.GetRequiredService<IHttpContextAccessor>().HttpContext;

        return (logger, httpContext?.Connection.RemoteIpAddress, httpContext?.Request.Headers.UserAgent ?? StringValues.Empty);
    }

    /// <summary>An error result instead of running the tool: the SDK sends it to the client as the tool's result.</summary>
    private static CallToolResult ErrorResult(string message)
    {
        return new CallToolResult
        {
            IsError = true,
            Content = [new TextContentBlock { Text = message }],
        };
    }

    [LoggerMessage(
        EventId = SecurityLogEvents.UnknownTool,
        Level = LogLevel.Warning,
        Message = "Unknown tool ({Length} characters) requested from {RemoteIpAddress} ({UserAgent})")]
    private static partial void LogUnknownTool(ILogger logger, int length, IPAddress? remoteIpAddress, StringValues userAgent);

    [LoggerMessage(
        EventId = SecurityLogEvents.MissingRequiredArgument,
        Level = LogLevel.Warning,
        Message = "Tool {ToolName} was called without its required argument(s) {Arguments}, requested from {RemoteIpAddress} ({UserAgent})")]
    private static partial void LogMissingRequiredArgument(ILogger logger, string toolName, IEnumerable<string> arguments, IPAddress? remoteIpAddress, StringValues userAgent);

    [LoggerMessage(
        EventId = SecurityLogEvents.WrongArgument,
        Level = LogLevel.Information,
        Message = "Tool {ToolName} was called with a wrong name or value in {Position}, requested from {RemoteIpAddress} ({UserAgent})")]
    private static partial void LogWrongArgument(ILogger logger, string toolName, string position, IPAddress? remoteIpAddress, StringValues userAgent);
}
