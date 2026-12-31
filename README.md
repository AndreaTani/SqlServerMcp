# SqlServerMcp

![.NET 10](https://img.shields.io/badge/.NET-10-512BD4)
[![License: MIT](https://img.shields.io/badge/license-MIT-blue)](LICENSE)

An MCP (Model Context Protocol) server in C# that gives AI agents **safe, read-only access to SQL Server**.
Built on .NET 10, ASP.NET Core and the official MCP C# SDK; CI/CD on Azure Pipelines and deployment to Azure Container Apps and Azure SQL are planned.

> Status: version 0.1.0. The three tools, `list_tables`, `describe_table` and `query_table`, work end to end and have been checked with Claude Code against a real SQL Server. The server runs locally with Docker Compose; next is the deployment to Azure.

## Why

Agents are useful on business data, but a model that writes arbitrary SQL against a production database is a risk.
This server lets an agent explore and query data **only through a small set of tools, only on approved tables, and only for reading**.

## Architecture
Target architecture. Today the server runs locally with Docker Compose (SQL Server and the MCP server); the Azure deployment and the Azure DevOps pipeline are planned.
```mermaid
flowchart LR
    Agent["AI agent<br/>(Claude, VS Code Copilot, ...)"] -- "MCP over HTTPS<br/>X-API-Key" --> ACA

    subgraph Azure
        ACA["Azure Container Apps<br/>SqlServerMcp.Server"] -- "Managed Identity<br/>SELECT only" --> SQL[("Azure SQL<br/>AdventureWorksLT")]
        ACR["Azure Container Registry"] -. image .-> ACA
    end

    subgraph AzureDevOps["Azure DevOps"]
        Boards["Boards<br/>backlog, sprints"]
        Pipelines["Pipelines<br/>build, test, image, deploy"]
    end

    GitHub["GitHub repo"] --> Pipelines --> ACR
```

| Project | Responsibility |
|---|---|
| `SqlServerMcp.Core` | Security rules (table names, allow-list, limits) and services. No database dependency, fully unit-tested. |
| `SqlServerMcp.Infrastructure` | SQL Server access with Microsoft.Data.SqlClient and Dapper. Parameterized SQL only: the catalog queries are fixed, and the `query_table` statement is written by Core from the validated request. |
| `SqlServerMcp.Server` | ASP.NET Core host: MCP tools over Streamable HTTP, API key, health check. |
| `tests/*` | xUnit + Moq. Core rules in isolation; the HTTP pipeline in memory with WebApplicationFactory; the Infrastructure queries against a real SQL Server, as the read-only user. |

## Tools

| Tool | Status | What it does |
|---|---|---|
| `list_tables` | ✅ | Lists the tables the agent may use, with their `MS_Description`. |
| `describe_table` | ✅ | Columns in definition order with their SQL type (for example `NVARCHAR(50)`; `UNKNOWN` if the database user cannot see the type), nullability and description; the primary key in key order; outgoing foreign keys to allowed tables. |
| `query_table` | ✅ | Reads rows from one table: the agent names the columns, filters, order and number of rows, and the server writes a parameterized `SELECT TOP (n)`. The agent never sends SQL. |

A `query_table` request is data, not SQL. This one asks for the five most expensive black products:

```json
{
  "tableName": "SalesLT.Product",
  "columns": ["Name", "ProductNumber", "ListPrice"],
  "filters": [[{ "column": "Color", "operator": "Equal", "value": "Black" }]],
  "orderBy": [{ "column": "ListPrice", "direction": "Desc" }],
  "top": 5
}
```

- **Filters** are groups of conditions: AND inside a group, OR between the groups. Operators: `Equal`, `NotEqual`, `LessThan`, `LessThanOrEqual`, `GreaterThan`, `GreaterThanOrEqual`, `Like`, `In`, `IsNull`, `IsNotNull`.
- **Order**: the primary key is always added at the end, so rows with equal values come in the same order every time.
- **Result**: the column names once, then one list of values per row. `truncated` says when there are more matching rows, and `warnings` lists the columns left out.
- **Never returned**: binary columns (such as photos) and texts without a length limit (`NVARCHAR(MAX)`, `XML`). They are left out of the `SELECT`, so their values never leave the database.
- **No joins**: to combine tables, the agent reads one and filters the next with `In` on the key values.

## Security model

Defense in depth: each layer assumes the one before it could fail.

1. **Database permissions.** A dedicated user with `SELECT` granted table by table, explicit `DENY` on writes, `EXECUTE` and sensitive tables (`SalesLT.Customer` holds password hashes). On Azure it is the Container App's managed identity, so there is no password to leak. SQL Server's metadata visibility adds a second effect: tables and user-defined types the user has no permission on do not appear in the catalog views, so `describe_table` treats such a table as not found and drops foreign keys that point to it. See [`db/create-readonly-user.sql`](db/create-readonly-user.sql).
2. **Table allow-list.** Configured in `SqlMcp:AllowedTables` and matched ignoring case. Anything not listed is invisible to the agent, even if the database user could read it: `list_tables` filters it out, `describe_table` omits foreign keys that point to it, and `query_table` refuses it before any access to the database.
3. **Validated identifiers.** Table names (`Schema.Table`) and column names from the agent must match `^[A-Za-z_][A-Za-z0-9_]*\z`. A table must also be on the allow-list, and a column must exist in the table's metadata. The names written in the SQL are the ones from the allow-list and the database, always quoted.
4. **Parameters, never concatenation.** Values are always sent as SQL parameters.
5. **Limits.** At most `MaxRows` rows (100 by default) and `CommandTimeoutSeconds` seconds (15 by default) per query, a maximum size for each part of a request, and `ApplicationIntent=ReadOnly`.
6. **Authentication.** The `/mcp` endpoint requires an `X-API-Key` header, compared in constant time. The server will not start outside Development without a key.

The status of each layer, the rules the code follows and the security log events are described in [SECURITY.md](SECURITY.md).

Out of scope for the MVP, planned: Microsoft Entra ID (OAuth) as the MCP authorization spec recommends, audit log of every tool call, and handling of prompt-injection content stored in the data itself.

## Run locally

Prerequisites: .NET 10 SDK, Docker.

```bash
cp .env.example .env            # then edit the values
# Download AdventureWorksLT2022.bak from the Microsoft sql-server-samples releases into db/backup/
docker compose up -d sqlserver
# Run db/restore-adventureworkslt.sql, then section A of db/create-readonly-user.sql
docker compose up -d --build mcp-server
curl http://localhost:8080/health
```

Or run from source against your own SQL Server:

```bash
dotnet user-secrets --project src/SqlServerMcp.Server set "ConnectionStrings:Sql" "<connection string>"
dotnet run --project src/SqlServerMcp.Server
```

### Connect an MCP client

With [MCP Inspector](https://github.com/modelcontextprotocol/inspector): `npx @modelcontextprotocol/inspector`, transport *Streamable HTTP*, URL `http://localhost:8080/mcp`, header `X-API-Key`.

In VS Code (`.vscode/mcp.json`):

```json
{
  "servers": {
    "sqlserver-mcp": {
      "type": "http",
      "url": "http://localhost:8080/mcp",
      "headers": { "X-API-Key": "${input:mcpApiKey}" }
    }
  },
  "inputs": [
    { "id": "mcpApiKey", "type": "promptString", "description": "SqlServerMcp API key", "password": true }
  ]
}
```

## Tests

```bash
dotnet test                                 # all tests
dotnet test --filter Category=Unit          # Core rules in isolation, no database
dotnet test --filter Category=Integration   # HTTP pipeline in memory (WebApplicationFactory), database mocked
dotnet test --filter Category=Database      # Infrastructure queries against a real SQL Server
```

`Unit` and `Integration` tests need no database. `Database` tests run against AdventureWorksLT as the read-only user (`mcp_reader`, see [`db/create-readonly-user.sql`](db/create-readonly-user.sql)), so they see exactly what the server sees. Set the connection string in an environment variable; when it is not set, these tests are reported as skipped:

```bash
export SQLSERVERMCP_TEST_CONNECTION_STRING="Server=localhost,1433;Database=AdventureWorksLT;User ID=mcp_reader;Password=<password>;TrustServerCertificate=True"
```

## CI/CD

Planned. [`azure-pipelines.yml`](azure-pipelines.yml) is written: build and test on every push and pull request; on `main`, build the Docker image, push it to Azure Container Registry and deploy it to Azure Container Apps. The Azure DevOps project and its service connections are not set up yet, so the pipeline does not run today.

## License

MIT
