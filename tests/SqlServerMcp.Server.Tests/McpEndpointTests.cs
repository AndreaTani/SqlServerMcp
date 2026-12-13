using System.Net;

using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.ApplicationParts;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;

using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Testing;

using ModelContextProtocol;

using Moq;

using SqlServerMcp.Core.Abstractions;
using SqlServerMcp.Core.Models;
using SqlServerMcp.Core.Security;
using SqlServerMcp.Server.Filters;
using SqlServerMcp.Server.Security;
using SqlServerMcp.Server.Tests.Support;
using SqlServerMcp.Server.Tools;

namespace SqlServerMcp.Server.Tests;

/// <summary>
/// Hosts the real ASP.NET Core pipeline in memory, with the database replaced by a mock.
/// Verifies the HTTP-level security (health is public, /mcp requires the API key), calls the tools end to end and checks their security logs.
/// </summary>
[Trait(TestTraits.Category, TestCategories.Integration)]
public sealed class McpEndpointTests : IClassFixture<McpEndpointTests.Factory>
{
    private const string TestApiKey = "test-key-123";
    private const string WrongApiKey = "wrong-key-7f3a9c";
    private const string UnknownToolName = "drop_table"; // A tool the server does not have: the filter must reject it before the SDK handles the call.
    private const string DescribeTableArgument = "tableName"; // The required argument of describe_table, as named in its input schema (the C# parameter name of DescribeTableAsync).
    private readonly Factory _factory;
    private readonly FakeLogCollector _logs;

    public McpEndpointTests(Factory factory)
    {
        _factory = factory;
        _logs = _factory.Services.GetFakeLogCollector();

        // The factory, and so its log collector, is shared by all the tests in the class: start each test empty.
        _logs.Clear();
    }

    /// <summary>
    /// One table name for each family of malicious input; every one must stop at <see cref="TableName.TryParse"/> (case A, InvalidName).
    /// The full list of invalid names is in TableNameTests: here the point is the whole path through the server, not the rule.
    /// </summary>
    public static TheoryData<string> MaliciousTableNames => [
        // SQL syntax: a statement separator, a second statement and a comment.
        "SalesLT.Product; DROP TABLE SalesLT.Product; --",
        // Line break in the middle: a forged log line if the raw value were ever logged. A trailing line break would be trimmed, making the name valid.
        "SalesLT.Product\nWARN forged log line",
        // Very long input (100,000 characters): rejected by the length limit, and only its length is logged.
        new string('A', 100_000),
        // Control character: NUL, which some libraries and log viewers treat as the end of the string.
        "SalesLT.Product\0",
        // Look-alike Unicode: the 'o' in Product is the Cyrillic letter U+043E. Identifiers are ASCII only.
        "SalesLT.Pr\u043Educt",
        // Four-part name: a probe for linked servers and other databases.
        "OtherServer.OtherDb.SalesLT.Product",
    ];


    [Fact]
    public async Task Health_WithoutApiKey_ReturnsOk()
    {
        using var client = _factory.CreateClient();

        var response = await client.GetAsync(new Uri("/health", UriKind.Relative));

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    }

    [Fact]
    public async Task Mcp_WithoutApiKey_ReturnsUnauthorized()
    {
        using var client = _factory.CreateMcpClient(apiKey: null);

        var response = await client.PostAsync(new Uri("/mcp", UriKind.Relative), JsonRpcRequest.ToolsList());

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    [Fact]
    public async Task Mcp_WithWrongApiKey_ReturnsUnauthorized()
    {
        using var client = _factory.CreateMcpClient(WrongApiKey);

        var response = await client.PostAsync(new Uri("/mcp", UriKind.Relative), JsonRpcRequest.ToolsList());
        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    [Fact]
    public async Task Mcp_WithApiKey_ListsTheListTablesTool()
    {
        using var client = _factory.CreateMcpClient(TestApiKey);

        var response = await client.PostAsync(new Uri("/mcp", UriKind.Relative), JsonRpcRequest.ToolsList());
        var body = await response.Content.ReadAsStringAsync();

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Contains(ToolNames.ListTables, body, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Mcp_CallListTables_ReturnsOnlyAllowedTables()
    {
        using var client = _factory.CreateMcpClient(TestApiKey);

        var response = await client.PostAsync(new Uri("/mcp", UriKind.Relative), JsonRpcRequest.ToolsCall(ToolNames.ListTables));
        var body = await response.Content.ReadAsStringAsync();

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Contains("Product", body, StringComparison.Ordinal);
        Assert.DoesNotContain("Customer", body, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Mcp_CallDescribeTable_ReturnsTableDetails()
    {
        using var client = _factory.CreateMcpClient(TestApiKey);

        var response = await client.PostAsync(new Uri("/mcp", UriKind.Relative), JsonRpcRequest.ToolsCall(ToolNames.DescribeTable, new { tableName = "SalesLT.Product" }));
        var body = await response.Content.ReadAsStringAsync();

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.DoesNotContain("\"isError\":true", body, StringComparison.Ordinal);
        // The mock returns "nvarchar" with 100 bytes: "NVARCHAR(50)" proves the call went through
        // SchemaService and SqlTypeFormatter, not straight from the repository to the agent.
        Assert.Contains("NVARCHAR(50)", body, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Mcp_CallDescribeTable_InvalidName_ReturnsFormatError()
    {
        using var client = _factory.CreateMcpClient(TestApiKey);

        // A hyphen is not allowed in an identifier: TableName.TryParse fails (case A, InvalidName).
        var response = await client.PostAsync(new Uri("/mcp", UriKind.Relative), JsonRpcRequest.ToolsCall(ToolNames.DescribeTable, new { tableName = "Sales-LT.Product" }));
        var body = await response.Content.ReadAsStringAsync();

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var toolResponse = ToolCallResponse.Parse(body);
        Assert.True(toolResponse.IsError);
        Assert.Equal(TableLookupFailures.InvalidNameMessage, toolResponse.Text);
    }

    [Fact]
    public async Task Mcp_CallDescribeTable_NotAllowedTable_ReturnsNotAvailableError()
    {
        using var client = _factory.CreateMcpClient(TestApiKey);

        // A valid name that is not in the allow-list (case B, NotAllowed): Core rejects it before calling the repository.
        var response = await client.PostAsync(new Uri("/mcp", UriKind.Relative), JsonRpcRequest.ToolsCall(ToolNames.DescribeTable, new { tableName = "SalesLT.Customer" }));
        var body = await response.Content.ReadAsStringAsync();

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var toolResponse = ToolCallResponse.Parse(body);
        Assert.True(toolResponse.IsError);
        Assert.Equal(TableLookupFailures.TableNotAvailableMessage, toolResponse.Text);
    }

    [Fact]
    public async Task Mcp_CallDescribeTable_TableMissingFromDatabase_ReturnsNotAvailableError()
    {
        using var client = _factory.CreateMcpClient(TestApiKey);

        // In the allow-list, but the mock has no Setup for it: a loose mock returns null,
        // as the database does for a table that is missing or invisible to the login (case C, NotFound).
        var response = await client.PostAsync(new Uri("/mcp", UriKind.Relative), JsonRpcRequest.ToolsCall(ToolNames.DescribeTable, new { tableName = "SalesLT.ProductModel" }));
        var body = await response.Content.ReadAsStringAsync();

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var toolResponse = ToolCallResponse.Parse(body);
        Assert.True(toolResponse.IsError);
        Assert.Equal(TableLookupFailures.TableNotAvailableMessage, toolResponse.Text);
    }

    [Fact]
    public async Task Mcp_CallDescribeTable_InvalidName_LogsLengthAtInformation()
    {
        using var client = _factory.CreateMcpClient(TestApiKey);

        const string tableName = "Sales-LT.Product";
        _ = await client.PostAsync(new Uri("/mcp", UriKind.Relative), JsonRpcRequest.ToolsCall(ToolNames.DescribeTable, new { tableName }));
        var invalidNameRecords = _logs.GetSnapshot().Where(l => l.Id == SecurityLogEvents.InvalidTableName);

        var record = Assert.Single(invalidNameRecords);
        Assert.Equal(LogLevel.Information, record.Level);
        Assert.Contains($"({tableName.Length} characters)", record.Message, StringComparison.Ordinal);
        // The raw value can contain line breaks or very long text: only its length is logged.
        Assert.DoesNotContain(tableName, record.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Mcp_CallDescribeTable_NotAllowedTable_LogsTableAtInformation()
    {
        using var client = _factory.CreateMcpClient(TestApiKey);

        const string tableName = "SalesLT.Customer";
        _ = await client.PostAsync(new Uri("/mcp", UriKind.Relative), JsonRpcRequest.ToolsCall(ToolNames.DescribeTable, new { tableName }));
        var notAllowedRecords = _logs.GetSnapshot().Where(l => l.Id == SecurityLogEvents.TableNotAllowed);

        var record = Assert.Single(notAllowedRecords);
        Assert.Equal(LogLevel.Information, record.Level);
        Assert.Contains(tableName, record.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Mcp_CallDescribeTable_TableMissingFromDatabase_LogsTableAtWarning()
    {
        using var client = _factory.CreateMcpClient(TestApiKey);

        const string tableName = "SalesLT.ProductModel";
        _ = await client.PostAsync(new Uri("/mcp", UriKind.Relative), JsonRpcRequest.ToolsCall(ToolNames.DescribeTable, new { tableName }));
        var missingTableRecords = _logs.GetSnapshot().Where(l => l.Id == SecurityLogEvents.AllowedTableNotFound);

        var record = Assert.Single(missingTableRecords);
        Assert.Equal(LogLevel.Warning, record.Level);
        Assert.Contains(tableName, record.Message, StringComparison.Ordinal);
    }

    [Theory]
    [MemberData(nameof(MaliciousTableNames))]
    public async Task Mcp_CallDescribeTable_MaliciousName_ReturnsFormatErrorAndKeepsWorking(string tableName)
    {
        using var client = _factory.CreateMcpClient(TestApiKey);

        var response = await client.PostAsync(new Uri("/mcp", UriKind.Relative), JsonRpcRequest.ToolsCall(ToolNames.DescribeTable, new { tableName }));
        var body = await response.Content.ReadAsStringAsync();

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var toolResponse = ToolCallResponse.Parse(body);
        Assert.True(toolResponse.IsError);
        Assert.Equal(TableLookupFailures.InvalidNameMessage, toolResponse.Text);

        // Same client, same server: a malicious request must leave nothing behind that breaks the next one.
        response = await client.PostAsync(new Uri("/mcp", UriKind.Relative), JsonRpcRequest.ToolsCall(ToolNames.DescribeTable, new { tableName = "SalesLT.Product" }));
        body = await response.Content.ReadAsStringAsync();

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        toolResponse = ToolCallResponse.Parse(body);
        Assert.False(toolResponse.IsError);

        // An exception escaping the tool would make the SDK log an Error (ToolCallError): expected failures never do.
        var logErrorRecords = _logs.GetSnapshot().Where(l => l.Level >= LogLevel.Error);
        Assert.Empty(logErrorRecords);
    }

    [Fact]
    public async Task Mcp_CallUnknownTool_ReturnsInvalidParamsError()
    {
        using var client = _factory.CreateMcpClient(TestApiKey);

        var response = await client.PostAsync(new Uri("/mcp", UriKind.Relative), JsonRpcRequest.ToolsCall(UnknownToolName));
        var body = await response.Content.ReadAsStringAsync();

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        // A protocol error (JSON-RPC), not a tool result: there is no tool to report it.
        // The SDK alone answers -32602 too, but its message repeats the name sent by the client.
        var errorResponse = JsonRpcErrorResponse.Parse(body);
        
        Assert.Equal((int)McpErrorCode.InvalidParams, errorResponse.Code);
        Assert.Equal(McpRequestFilters.UnknownToolMessage, errorResponse.Message);
    }

    [Fact]
    public async Task Mcp_CallUnknownTool_LogsLengthAtWarning()
    {
        using var client = _factory.CreateMcpClient(TestApiKey);

        _ = await client.PostAsync(new Uri("/mcp", UriKind.Relative), JsonRpcRequest.ToolsCall(UnknownToolName));
        var unknownToolRecords = _logs.GetSnapshot().Where(l => l.Id == SecurityLogEvents.UnknownTool);

        var record = Assert.Single(unknownToolRecords);
        Assert.Equal(LogLevel.Warning, record.Level);
        // The client can send any text as the tool name: only its length is logged, as for invalid table names.
        Assert.Contains($"({UnknownToolName.Length} characters)", record.Message, StringComparison.Ordinal);
        Assert.DoesNotContain(UnknownToolName, record.Message, StringComparison.Ordinal);
        
        // The SDK alone logs an Error (ToolCallError) for every unknown tool: anyone with the API key could trigger it at will.
        var logErrorRecords = _logs.GetSnapshot().Where(l => l.Level >= LogLevel.Error);
        Assert.Empty(logErrorRecords);
    }

    [Fact]
    public async Task Mcp_CallToolWithNonStringName_ReturnsInvalidParamsError()
    {
        using var client = _factory.CreateMcpClient(TestApiKey);

        // A number as the tool name: the filter reads the name with TryGetValue, so it is an unknown tool.
        // With GetValue the filter would throw, and the client would get -32603 with nothing in the logs.
        var response = await client.PostAsync(new Uri("/mcp", UriKind.Relative), JsonRpcRequest.ToolsCallWithName(42));
        var body = await response.Content.ReadAsStringAsync();

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        // A protocol error (JSON-RPC), not a tool result: there is no tool to report it.
        // The SDK alone answers -32602 too, but its message repeats the name sent by the client.
        var errorResponse = JsonRpcErrorResponse.Parse(body);

        Assert.Equal((int)McpErrorCode.InvalidParams, errorResponse.Code);
        Assert.Equal(McpRequestFilters.UnknownToolMessage, errorResponse.Message);
    }

    [Fact]
    public async Task Mcp_CallDescribeTable_MissingArgument_ReturnsMissingArgumentsError()
    {
        using var client = _factory.CreateMcpClient(TestApiKey);

        // ToolsCall without arguments sends an empty "arguments" object: tableName is missing.
        var response = await client.PostAsync(new Uri("/mcp", UriKind.Relative), JsonRpcRequest.ToolsCall(ToolNames.DescribeTable));
        var body = await response.Content.ReadAsStringAsync();

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        // An execution error (isError), as the MCP specification asks for invalid input: the agent can read it and fix the call.
        var toolResponse = ToolCallResponse.Parse(body);

        var isError = toolResponse.IsError;
        var text = toolResponse.Text;

        Assert.True(isError);
        Assert.Equal(McpRequestFilters.MissingArgumentsMessage(ToolNames.DescribeTable, [DescribeTableArgument]), text);
    }

    [Fact]
    public async Task Mcp_CallDescribeTable_MissingArgument_LogsToolAndArgumentAtWarning()
    {
        using var client = _factory.CreateMcpClient(TestApiKey);

        _ = await client.PostAsync(new Uri("/mcp", UriKind.Relative), JsonRpcRequest.ToolsCall(ToolNames.DescribeTable));
        var missingArgumentRecords = _logs.GetSnapshot().Where(l => l.Id == SecurityLogEvents.MissingRequiredArgument);

        var record = Assert.Single(missingArgumentRecords);
        Assert.Equal(LogLevel.Warning, record.Level);
        // The tool and argument names come from the input schema, not from the request: they are safe to log.
        Assert.Contains(ToolNames.DescribeTable, record.Message, StringComparison.Ordinal);
        Assert.Contains(DescribeTableArgument, record.Message, StringComparison.Ordinal);

        // The SDK alone logs an Error (ToolCallError) when a required argument is missing.
        var logErrorRecords = _logs.GetSnapshot().Where(l => l.Level >= LogLevel.Error);
        Assert.Empty(logErrorRecords);
    }

    public sealed class Factory : WebApplicationFactory<Program>
    {
        protected override void ConfigureWebHost(IWebHostBuilder builder)
        {
            builder.UseEnvironment("Testing");
            builder.UseSetting("ConnectionStrings:Sql", "Server=unused;Database=unused");
            builder.UseSetting("ApiKey:Enabled", "true");
            builder.UseSetting("ApiKey:Key", TestApiKey);

            builder.ConfigureTestServices(services =>
            {
                // Collects the logs in memory, next to the usual providers, so the tests can check the security events.
                services.AddFakeLogging();

                IReadOnlyList<TableInfo> tables =
                [
                    new TableInfo("SalesLT", "Product", null),
                    new TableInfo("SalesLT", "Customer", null),
                ];

                // Raw rows as the database returns them: lower-case type names, lengths in bytes.
                var productSchema = new TableSchemaRows(
                    Description: null,
                    Columns:
                    [
                        new ColumnRow(ColumnId: 1, Name: "ProductID", TypeName: "int", MaxLength: 4, Precision: 10, Scale: 0, IsNullable: false, Description: null),
                        new ColumnRow(ColumnId: 2, Name: "Name", TypeName: "nvarchar", MaxLength: 100, Precision: 0, Scale: 0, IsNullable: false, Description: null),
                    ],
                    PrimaryKeyColumns: [new PrimaryKeyColumnRow(ColumnName: "ProductID", KeyOrdinal: 1)],
                    ForeignKeyColumns: []);

                var repository = new Mock<ISchemaRepository>();
                repository
                    .Setup(r => r.GetTablesAsync(It.IsAny<CancellationToken>()))
                    .ReturnsAsync(tables);
                repository
                    .Setup(r => r.GetTableSchemaAsync(TableName.Parse("SalesLT.Product"), It.IsAny<CancellationToken>()))
                    .ReturnsAsync(productSchema);

                services.AddScoped(_ => repository.Object);
            });
        }
    }
}
