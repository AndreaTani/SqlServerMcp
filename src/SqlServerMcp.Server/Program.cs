using Microsoft.Extensions.Options;

using SqlServerMcp.Core.Abstractions;
using SqlServerMcp.Core.Options;
using SqlServerMcp.Core.Security;
using SqlServerMcp.Core.Services;
using SqlServerMcp.Infrastructure;
using SqlServerMcp.Server.Filters;
using SqlServerMcp.Server.Security;

var builder = WebApplication.CreateBuilder(args);

// Configuration, validated at startup: a misconfigured server should not start at all.
builder.Services
    .AddOptions<SqlMcpOptions>()
    .Bind(builder.Configuration.GetSection(SqlMcpOptions.SectionName))
    .Validate(o => o.AllowedTables.All(t => TableName.TryParse(t, out _)), "SqlMcp:AllowedTables contains an invalid name. Expected 'Schema.Table' using only letters, digits and underscores.")
    .ValidateDataAnnotations()
    .ValidateOnStart();

builder.Services
    .AddOptions<ApiKeyOptions>()
    .Bind(builder.Configuration.GetSection(ApiKeyOptions.SectionName))
    .Validate(o => !o.Enabled || !string.IsNullOrWhiteSpace(o.Key), "ApiKey:Key is required when ApiKey:Enabled is true.")
    .Validate(o => o.Enabled || builder.Environment.IsDevelopment(), "ApiKey:Enabled can be false only in Development.")
    .ValidateOnStart();

// Core and infrastructure.
builder.Services.AddSingleton(sp =>
    new TableAllowList(sp.GetRequiredService<IOptions<SqlMcpOptions>>().Value.AllowedTables));
builder.Services.AddScoped<SchemaService>();
builder.Services.AddScoped(sp => new QueryService(
    sp.GetRequiredService<ISchemaRepository>(),
    sp.GetRequiredService<IQueryRepository>(),
    sp.GetRequiredService<TableAllowList>(),
    sp.GetRequiredService<IOptions<SqlMcpOptions>>().Value));
builder.Services.AddSqlServerInfrastructure(builder.Configuration);

// MCP over Streamable HTTP. SDK v2 is stateless by default, which suits
// Azure Container Apps: any replica can serve any request, no sticky sessions.
builder.Services
    .AddMcpServer()
    .WithHttpTransport()
    .WithToolsFromAssembly()
    // Wrong tool calls (unknown tool, missing argument, argument that does not match the schema) are rejected before the SDK handles them.
    .WithRequestValidation();

builder.Services.AddHealthChecks();

// Lets the tools and the MCP request filters read the caller's IP address and User-Agent for the security logs.
builder.Services.AddHttpContextAccessor();

var app = builder.Build();

// Liveness probe for Container Apps. Deliberately outside the API key check.
app.MapHealthChecks("/health");

// Everything under /mcp requires the API key.
app.UseWhen(
    ctx => ctx.Request.Path.StartsWithSegments("/mcp"),
    branch => branch.UseMiddleware<ApiKeyMiddleware>());

app.MapMcp("/mcp");

await app.RunAsync();

// No "public partial class Program" needed: since .NET 10 a source generator makes
// Program public, so WebApplicationFactory<Program> works out of the box.
