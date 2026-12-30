using System.Net;
using System.Text.Json;

using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Testing;

using Moq;

using SqlServerMcp.Core.Abstractions;
using SqlServerMcp.Core.Security;
using SqlServerMcp.Core.Services;
using SqlServerMcp.Server.Filters;
using SqlServerMcp.Server.Security;
using SqlServerMcp.Server.Tests.Support;
using SqlServerMcp.Server.Tools;

namespace SqlServerMcp.Server.Tests;

/// <summary>
/// Calls query_table end to end, from the HTTP request to the SQL text, with the database replaced by mocks.
/// </summary>
[Trait(TestTraits.Category, TestCategories.Integration)]
public sealed class QueryTableEndpointTests : IClassFixture<QueryTableEndpointTests.Factory>
{
    private const string TestApiKey = "test-key-123";
    private const string Product = "SalesLT.Product";

    private static readonly string[] _nameOnly = ["Name"];

    private readonly Factory _factory;
    private readonly FakeLogCollector _logs;

    public QueryTableEndpointTests(Factory factory)
    {
        _factory = factory;
        _logs = _factory.Services.GetFakeLogCollector();

        // The factory is shared by all the tests in the class: start each test empty.
        _logs.Clear();
        _factory.Queries.Clear();
        _factory.QueryFailure = null;
    }

    [Fact]
    public async Task Mcp_CallQueryTable_ReturnsColumnsAndRows()
    {
        // The JSON is written by hand, as an agent sends it: names and values of the enums are part of the contract.
        var response = await CallAsync("""
            {
              "tableName": "saleslt.product",
              "columns": ["Name", "ListPrice", "SellStartDate", "Color"],
              "filters": [[{ "column": "Color", "operator": "In", "value": ["Black", "Red"] }, { "column": "ListPrice", "operator": "LessThan", "value": 30 }],
                          [{ "column": "Color", "operator": "IsNull" }]],
              "orderBy": [{ "column": "ListPrice", "direction": "Desc" }],
              "top": 2
            }
            """);

        Assert.False(response.IsError, response.Text);
        Assert.Equal(
            """{"schema":"SalesLT","table":"Product","columns":["Name","ListPrice","SellStartDate","Color"],"rows":[["Bike",1431.50,"2002-06-01T00:00:00",null],["Helmet",34.99,"2005-07-01T00:00:00","Red"]],"truncated":false}""",
            response.Text);

        var query = Assert.Single(_factory.Queries);
        Assert.Equal(
            """
            SELECT TOP (@p0) [Name], [ListPrice], [SellStartDate], [Color]
            FROM [SalesLT].[Product]
            WHERE ([Color] IN (@p1, @p2) AND [ListPrice] < @p3) OR ([Color] IS NULL)
            ORDER BY [ListPrice] DESC, [ProductID] ASC;
            """.ReplaceLineEndings("\n"),
            query.Text);
        Assert.Equal([3, "Black", "Red", 30m], query.Parameters.Select(parameter => parameter.Value));
    }

    [Fact]
    public async Task Mcp_CallQueryTable_MoreRowsThanTop_ReturnsTruncatedAndWarning()
    {
        var response = await CallAsync("""{ "tableName": "SalesLT.Product", "columns": ["Name", "ListPrice", "SellStartDate", "Color"], "top": 1 }""");

        using var json = JsonDocument.Parse(response.Text);
        Assert.True(json.RootElement.GetProperty("truncated").GetBoolean());
        Assert.Equal(1, json.RootElement.GetProperty("rows").GetArrayLength());
        Assert.Contains("maximum 100", Assert.Single(json.RootElement.GetProperty("warnings").EnumerateArray()).GetString(), StringComparison.Ordinal);
    }

    [Fact]
    public async Task Mcp_CallQueryTable_BinaryColumn_IsNeverReadAndLogsItsName()
    {
        var response = await CallAsync("""{ "tableName": "SalesLT.Product", "columns": ["ThumbNailPhoto", "Name", "ListPrice", "SellStartDate", "Color"] }""");

        Assert.False(response.IsError, response.Text);
        Assert.Contains("ThumbNailPhoto", response.Text, StringComparison.Ordinal);
        Assert.DoesNotContain("ThumbNailPhoto", Assert.Single(_factory.Queries).Text, StringComparison.Ordinal);

        var record = SingleRecord(SecurityLogEvents.ColumnsOmitted);
        Assert.Equal(LogLevel.Information, record.Level);
        Assert.Contains("SalesLT.Product", record.Message, StringComparison.Ordinal);
        Assert.Contains("ThumbNailPhoto", record.Message, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("Sales-LT.Product", TableLookupFailures.InvalidNameMessage, SecurityLogEvents.InvalidTableName)]
    [InlineData("SalesLT.Customer", TableLookupFailures.TableNotAvailableMessage, SecurityLogEvents.TableNotAllowed)]
    [InlineData("SalesLT.ProductModel", TableLookupFailures.TableNotAvailableMessage, SecurityLogEvents.AllowedTableNotFound)]
    public async Task Mcp_CallQueryTable_WrongTable_ReturnsSameErrorsAsDescribeTable(string tableName, string expected, int eventId)
    {
        var response = await CallAsync(JsonSerializer.Serialize(new { tableName, columns = _nameOnly }));

        Assert.True(response.IsError);
        Assert.Equal(expected, response.Text);
        SingleRecord(eventId);
        Assert.Empty(_factory.Queries);
    }

    [Fact]
    public async Task Mcp_CallQueryTable_MaliciousNamesAndValues_ReturnsPositionsAndNeverTheValues()
    {
        const string malicious = "x]; DROP TABLE SalesLT.Product; --\nforged log line";

        var response = await CallAsync(JsonSerializer.Serialize(new
        {
            tableName = Product,
            columns = new[] { malicious },
            filters = new[] { new[] { new { column = malicious, @operator = "Equal", value = malicious } } },
            orderBy = new[] { new { column = malicious } }
        }));

        Assert.True(response.IsError);
        Assert.Contains("columns[0]: ", response.Text, StringComparison.Ordinal);
        Assert.Contains("filters[0][0].column: ", response.Text, StringComparison.Ordinal);
        Assert.Contains("orderBy[0].column: ", response.Text, StringComparison.Ordinal);
        Assert.DoesNotContain("DROP", response.Text, StringComparison.Ordinal);
        Assert.Empty(_factory.Queries);

        var record = SingleRecord(SecurityLogEvents.InvalidQueryRequest);
        Assert.Equal(LogLevel.Information, record.Level);
        Assert.Contains("InvalidColumnName at columns[0]", record.Message, StringComparison.Ordinal);
        Assert.DoesNotContain("DROP", record.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Mcp_CallQueryTable_SqlInValue_ReachesTheDatabaseOnlyAsParameter()
    {
        const string malicious = "x'; DROP TABLE SalesLT.Product; --";

        await CallAsync(JsonSerializer.Serialize(new
        {
            tableName = Product,
            columns = _nameOnly,
            filters = new[] { new[] { new { column = "Name", @operator = "Equal", value = malicious } } }
        }));

        var query = Assert.Single(_factory.Queries);
        Assert.DoesNotContain("DROP", query.Text, StringComparison.Ordinal);
        Assert.Contains(query.Parameters, parameter => malicious.Equals(parameter.Value));
    }

    [Theory]
    [InlineData("""{ "tableName": "SalesLT.Product", "columns": ["Name"], "top": "abc" }""", "top")]
    [InlineData("""{ "tableName": "SalesLT.Product", "columns": "Name" }""", "columns")]
    [InlineData("""{ "tableName": "SalesLT.Product", "columns": ["Name", 42] }""", "columns[1]")]
    [InlineData("""{ "tableName": "SalesLT.Product", "columns": ["Name"], "filters": [{ "column": "Name", "operator": "IsNull" }] }""", "filters[0]")]
    [InlineData("""{ "tableName": "SalesLT.Product", "columns": ["Name"], "filters": [[{ "column": "Name", "operator": "DROP TABLE" }]] }""", "filters[0][0].operator")]
    [InlineData("""{ "tableName": "SalesLT.Product", "columns": ["Name"], "orderBy": [{ "column": "Name", "direction": null }] }""", "orderBy[0].direction")]
    public async Task Mcp_CallQueryTable_WrongType_ReturnsAndLogsItsPosition(string arguments, string position)
    {
        // CallAsync also checks that nothing was logged at Error: the SDK alone would throw and log one.
        var response = await CallAsync(arguments);

        Assert.True(response.IsError);
        Assert.Equal(McpRequestFilters.WrongArgumentMessage(ToolNames.QueryTable, new ArgumentMismatch(position)), response.Text);
        Assert.Empty(_factory.Queries);

        var record = SingleRecord(SecurityLogEvents.WrongArgument);
        Assert.Equal(LogLevel.Information, record.Level);
        Assert.Contains($"in {position},", record.Message, StringComparison.Ordinal);
        Assert.DoesNotContain("DROP", record.Message, StringComparison.Ordinal);
    }

    [Theory]
    // Ignored by the SDK: the query would return unfiltered rows.
    [InlineData("""{ "tableName": "SalesLT.Product", "columns": ["Name"], "filter": [[{ "column": "Name", "operator": "IsNull" }]] }""", "arguments", "tableName, columns, filters, orderBy, top")]
    [InlineData("""{ "tableName": "SalesLT.Product", "columns": ["Name"], "orderBy": [{ "column": "Name", "sort": "Desc" }] }""", "orderBy[0]", "column, direction")]
    // The SDK would read this one, ignoring case, and then throw: the check must not be skipped by changing a letter.
    [InlineData("""{ "tableName": "SalesLT.Product", "columns": ["Name"], "orderBy": [{ "column": "Name", "Direction": "DROP" }] }""", "orderBy[0]", "column, direction")]
    public async Task Mcp_CallQueryTable_UnknownName_ReturnsValidNamesWithoutRunningTheQuery(string arguments, string position, string validNames)
    {
        var response = await CallAsync(arguments);

        Assert.True(response.IsError);
        Assert.Equal($"Wrong argument for query_table: {position} contains an unknown name. The valid names are: {validNames}.", response.Text);
        Assert.Empty(_factory.Queries);
        SingleRecord(SecurityLogEvents.WrongArgument);
    }

    [Fact]
    public async Task Mcp_ToolsList_SchemasUseOnlyWhatTheCheckerKnows()
    {
        // An alarm: if an update of the SDK writes the schemas in a new way, ArgumentSchemaChecker would silently ignore it.
        using var client = _factory.CreateMcpClient(TestApiKey);
        var response = await client.PostAsync(new Uri("/mcp", UriKind.Relative), JsonRpcRequest.ToolsList());
        var body = await response.Content.ReadAsStringAsync();
        var dataLine = body.Split('\n').Single(line => line.StartsWith("data:", StringComparison.Ordinal));

        using var json = JsonDocument.Parse(dataLine["data:".Length..]);
        var tools = json.RootElement.GetProperty("result").GetProperty("tools").EnumerateArray().ToList();

        Assert.Equal(3, tools.Count);
        Assert.All(tools, tool => AssertKnownSchema(tool.GetProperty("inputSchema")));
    }

    [Fact]
    public async Task Mcp_CallQueryTable_QueryTimesOut_ReturnsAdviceAndLogsWarning()
    {
        _factory.QueryFailure = new TimeoutException();

        var response = await CallAsync("""{ "tableName": "SalesLT.Product", "columns": ["Name"] }""");

        Assert.True(response.IsError);
        Assert.Equal(QueryTools.TimedOutMessage, response.Text);

        var record = SingleRecord(SecurityLogEvents.QueryTimedOut);
        Assert.Equal(LogLevel.Warning, record.Level);
        Assert.Contains(Product, record.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Mcp_ToolsList_QueryTableDescriptionsMatchTheLimits()
    {
        // The descriptions are constants and cannot use the limits of Core: this test fails if one of them changes alone.
        using var client = _factory.CreateMcpClient(TestApiKey);
        var response = await client.PostAsync(new Uri("/mcp", UriKind.Relative), JsonRpcRequest.ToolsList());
        var body = await response.Content.ReadAsStringAsync();

        Assert.Contains($"at most {QueryRequestLimits.MaxColumns}. Ask only", body, StringComparison.Ordinal);
        Assert.Contains($"At most {QueryRequestLimits.MaxConditions} conditions", body, StringComparison.Ordinal);
        Assert.Contains($"a list of values, at most {QueryRequestLimits.MaxInValues}", body, StringComparison.Ordinal);
        Assert.Contains($"At most {QueryRequestLimits.MaxSortColumns} columns to sort", body, StringComparison.Ordinal);
        Assert.Contains($"{QueryRequestLimits.DefaultRows} when missing", body, StringComparison.Ordinal);
    }

    /// <summary>Calls the tool with the given JSON arguments. No test may make the server log an error.</summary>
    private async Task<ToolCallResponse> CallAsync(string arguments)
    {
        using var client = _factory.CreateMcpClient(TestApiKey);
        using var json = JsonDocument.Parse(arguments);

        var response = await client.PostAsync(new Uri("/mcp", UriKind.Relative), JsonRpcRequest.ToolsCall(ToolNames.QueryTable, json.RootElement));

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var errors = _logs.GetSnapshot().Where(record => record.Level >= LogLevel.Error);
        Assert.Empty(errors);

        return ToolCallResponse.Parse(await response.Content.ReadAsStringAsync());
    }

    /// <summary>Checks the keywords and the types of a schema, then of the schemas inside it.</summary>
    private static void AssertKnownSchema(JsonElement schema)
    {
        foreach (var keyword in schema.EnumerateObject())
        {
            Assert.Contains(keyword.Name, ArgumentSchemaChecker.KnownKeywords);
        }

        if (schema.TryGetProperty("type", out var type))
        {
            var types = type.ValueKind == JsonValueKind.Array ? type.EnumerateArray().ToList() : [type];
            Assert.All(types, item => Assert.Contains(item.GetString()!, ArgumentSchemaChecker.KnownTypes));
        }

        if (schema.TryGetProperty("items", out var items))
        {
            AssertKnownSchema(items);
        }

        if (schema.TryGetProperty("properties", out var properties))
        {
            Assert.All(properties.EnumerateObject(), property => AssertKnownSchema(property.Value));
        }
    }

    private FakeLogRecord SingleRecord(int eventId)
    {
        var records = _logs.GetSnapshot().Where(record => record.Id == eventId);
        return Assert.Single(records);
    }

    public sealed class Factory : WebApplicationFactory<Program>
    {
        /// <summary>The queries that reached the repository, with their parameters.</summary>
        public List<SqlQuery> Queries { get; } = [];

        /// <summary>When set, the repository throws it instead of returning rows.</summary>
        public Exception? QueryFailure { get; set; }

        protected override void ConfigureWebHost(IWebHostBuilder builder)
        {
            builder.UseEnvironment("Testing");
            builder.UseSetting("ConnectionStrings:Sql", "Server=unused;Database=unused");
            builder.UseSetting("ApiKey:Enabled", "true");
            builder.UseSetting("ApiKey:Key", TestApiKey);

            builder.ConfigureTestServices(services =>
            {
                services.AddFakeLogging();

                var productSchema = new TableSchemaRows(
                    Description: null,
                    Columns:
                    [
                        new(1, "ProductID", "int", 4, 10, 0, IsNullable: false, Description: null),
                        new(2, "Name", "nvarchar", 100, 0, 0, IsNullable: false, Description: null),
                        new(3, "Color", "nvarchar", 30, 0, 0, IsNullable: true, Description: null),
                        new(4, "ListPrice", "money", 8, 19, 4, IsNullable: false, Description: null),
                        new(5, "SellStartDate", "datetime", 8, 23, 3, IsNullable: false, Description: null),
                        new(6, "ThumbNailPhoto", "varbinary", -1, 0, 0, IsNullable: true, Description: null)
                    ],
                    PrimaryKeyColumns: [new("ProductID", 1)],
                    ForeignKeyColumns: []);

                var schemaRepository = new Mock<ISchemaRepository>();
                schemaRepository
                    .Setup(repository => repository.GetTableSchemaAsync(TableName.Parse(Product), It.IsAny<CancellationToken>()))
                    .ReturnsAsync(productSchema);

                // Always the same two rows, for the columns Name, ListPrice, SellStartDate and Color.
                var queryRepository = new Mock<IQueryRepository>();
                queryRepository
                    .Setup(repository => repository.GetRowsAsync(It.IsAny<SqlQuery>(), It.IsAny<CancellationToken>()))
                    .Callback((SqlQuery query, CancellationToken _) =>
                    {
                        Queries.Add(query);

                        if (QueryFailure is not null)
                        {
                            throw QueryFailure;
                        }
                    })
                    .ReturnsAsync(
                    [
                        ["Bike", 1431.50m, new DateTime(2002, 6, 1), null],
                        ["Helmet", 34.99m, new DateTime(2005, 7, 1), "Red"]
                    ]);

                services.AddScoped(_ => schemaRepository.Object);
                services.AddScoped(_ => queryRepository.Object);
            });
        }
    }
}
