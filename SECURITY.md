# Security

SqlServerMcp gives AI agents read-only access to SQL Server. The agent is treated as an **untrusted client**: 
anything it sends may be wrong, malicious, or the result of prompt injection. This document explains how the server limits what an agent can do, which rules the code follows, and what is not covered yet.

> Status: version 0.1.0. The three tools, `list_tables`, `describe_table` and `query_table`, work end to end and have been checked with Claude Code against a real SQL Server. The server runs locally with Docker Compose; next is the deployment to Azure.

## Reporting a vulnerability

Please do not open a public issue. Use GitHub's private vulnerability reporting
(the **Security** tab of this repository, then **Advisories** → **Report a vulnerability**).

Only the latest commit on `main` is supported while the project is at version 0.x.

## Defense in depth

Each layer assumes the one before it could fail.

| # | Layer | Where | Status |
|---|---|---|---|
| 1 | **Database permissions.** A dedicated user with `SELECT` granted table by table, explicit `DENY` on writes, `EXECUTE` and sensitive tables. On Azure, the Container App's managed identity: no password exists. SQL Server's metadata visibility hides tables and user-defined types the user has no permission on: the tools report such a table as not available, and `describe_table` drops foreign keys that point to it, and reports a column type it cannot see as `UNKNOWN`. | [`db/create-readonly-user.sql`](db/create-readonly-user.sql) | ✅ local, 🔜 Azure |
| 2 | **Table allow-list.** Tables not listed in `SqlMcp:AllowedTables` do not exist for the agent, even if the database user could read them: `list_tables` filters them out, `describe_table` omits foreign keys that point to them, and `query_table` refuses them. Every tool that receives a table name goes through `TableLookup`, so none can skip this check. Names are matched ignoring case, and the spelling from the allow-list is the one sent to the database. A table that is not allowed and one the database does not show get the same error message, so the response does not reveal which tables exist. | `TableAllowList`, `TableLookup`, `SchemaService`, `TableLookupFailures` | ✅ |
| 3 | **Validated identifiers.** Table and column names must match `^[A-Za-z_][A-Za-z0-9_]*\z` (max 128 characters), so a validated name cannot carry SQL syntax. The pattern ends with `\z` because in .NET `$` also accepts a line break at the end. A column must also exist in the table's metadata. Quoted with `[ ]` and `]` escaped anyway. | `SqlIdentifier`, `TableName`, `QueryRequestValidator` | ✅ |
| 4 | **No free SQL.** The agent never sends SQL. `query_table` takes a structured request (table, columns, filters, order, top); Core checks all of it, then writes the statement. Operators and sort directions are fixed lists, and values are always SQL parameters. | `QueryService`, `QueryBuilder` | ✅ |
| 5 | **Limits.** Row cap (`SqlMcp:MaxRows`), command timeout (`SqlMcp:CommandTimeoutSeconds`), maximum size of each part of a request, types that are never returned (see [Limits of a query](#limits-of-a-query)), `ApplicationIntent=ReadOnly`. | `SqlMcpOptions`, `QueryRequestLimits`, `SqlColumnTypes`, `SqlConnectionFactory` | ✅ |
| 6 | **Authentication.** `/mcp` requires the `X-API-Key` header, compared in constant time. `/health` is public and returns no data. | `ApiKeyMiddleware` | ✅ (Microsoft Entra ID 🔜 after the MVP) |

## Limits of a query

A `query_table` request that goes over a limit is refused with a message that says where the
problem is. It is never cut in silence, because the agent would take a partial answer for a
complete one.

| Part of the request | Limit |
|---|---|
| Rows (`top`) | 1 to `SqlMcp:MaxRows` (100 by default); 20 when missing, or `MaxRows` if lower |
| Columns | 1 to 50, each listed by name: there is no `SELECT *` |
| Conditions | 10, counting all the groups together |
| Values of `In` | 50 |
| Sort columns | 3 |
| Time | `SqlMcp:CommandTimeoutSeconds` (15 by default) for each statement |

If more rows match than were requested, the result has `truncated: true` and a warning.

### Data that is never returned

`SqlColumnTypes` is an allow-list of column types: numbers, dates and times, `BIT`,
`UNIQUEIDENTIFIER`, and text with a length limit. Everything else stays in the database:

- **binary data** (`BINARY`, `VARBINARY`, `IMAGE`, `ROWVERSION`): a photo can be personal data,
  and an agent could turn the bytes back into an image;
- **text without a length limit** (`VARCHAR(MAX)`, `NVARCHAR(MAX)`, `TEXT`, `NTEXT`, `XML`): one
  value can be up to 2 GB;
- **any other type**, including types added by future versions of SQL Server, until someone
  decides about it.

These columns are left out of the `SELECT`, and a warning in the result names them. In
filters they accept only `IsNull` and `IsNotNull`, and they cannot be used to sort: with `<`
and `>` an agent could work out the value step by step without ever receiving it.

## Rules the code follows

### Wrong configuration stops the server; wrong requests do not

| | Who controls it | What happens when it is wrong |
|---|---|---|
| **Configuration** | Only the operator | The server **refuses to start** (fail fast). |
| **Requests** | Anyone who can reach the endpoint | The request gets an **error response**; the server keeps running. |

A request must never be able to stop the process. In practice:

- `Parse` (throws) is used only on configuration; `TryParse` (returns `false`) is used on
  everything that comes from outside.
- No `async void` and no `Task.Run` without `await`: an unobserved exception must not be
  able to crash the host.

`McpEndpointTests` sends `describe_table` one malicious table name for each family of input
(SQL syntax, a line break inside the name, a NUL character, a look-alike Unicode letter,
100,000 characters, a four-part name). Each one must get the invalid-name error response, a
valid request on the same server right after must still work, and nothing may be logged as
an error.

`QueryTableEndpointTests` sends malicious column names and values to `query_table`: the error
gives their position and never repeats them, and nothing reaches the database. SQL text in
the value of a valid filter reaches the database only as a parameter.

Some requests are never sent by a real MCP client, which reads the tools and their input
schemas from `tools/list`. `McpRequestFilters` rejects them before the MCP SDK handles them:
a `tools/call` for a tool that does not exist gets a JSON-RPC error (-32602) with a fixed
message that never repeats the name sent by the client, and a call without an argument that
the tool's input schema marks as required gets an error result naming the missing arguments,
without running the tool. An argument with the wrong type, or with a name that is not in the
schema, is refused too: the SDK would ignore an unknown name, so a request with `filter`
instead of `filters` would return unfiltered rows. The checks read the input schema, so they
cover every tool without code of their own. (A tool without arguments accepts anything,
because some clients send it a dummy one.) Without these filters the SDK would log an error
for most of these requests, and anyone with the API key could trigger it at will. The tests
check the responses, the events and that nothing is logged as an error.

### Fail fast, with a message that names the setting

At startup the server validates its configuration and stops if any of these is wrong:

- an invalid name in `SqlMcp:AllowedTables`, or an empty list;
- `SqlMcp:MaxRows` or `SqlMcp:CommandTimeoutSeconds` out of range;
- `ApiKey:Enabled` is `true` but `ApiKey:Key` is empty;
- `ApiKey:Enabled` is `false` outside the Development environment;
- `ConnectionStrings:Sql` is missing, empty or whitespace.

Every error message names the configuration key to fix, so an operator reading the logs
of a failed deployment knows what to change. These rules are covered by
`StartupValidationTests`, which also check that each failure is the expected one and only
that one.

### Minimal visibility

Types that are not needed outside their assembly are `internal`. For example,
`ISqlConnectionFactory` is internal to Infrastructure, so the Server project cannot obtain
a raw `SqlConnection` and bypass the allow-list or the structured queries.

This is a **design guardrail, not a security boundary**: it stops developers (or a coding
agent) from taking shortcuts at compile time, but code running in the same process could
still use reflection. Attackers are kept out by the layers above, not by access modifiers.

### Secrets

- No secret is stored in the repository. Locally: `.env` (git-ignored) or `dotnet user-secrets`.
  On Azure: a Container Apps secret for the API key, managed identity for the database. 🔜
- The API key is never written to logs, not even a wrong one: a wrong key is often the
  right key with a typo. ✅

## Security events

| EventId | Meaning | LogLevel |
|---|---|---|
| **1001** | The API key header is missing from the request | Information |
| **1002** | The API key header is present but incorrect | Warning |
| **2001** | A tool received a table name that is not valid. Only its length is logged, never the value (log injection, very long text) | Information |
| **2002** | A tool received a valid table name that is not in the allow-list | Information |
| **2003** | A table in the allow-list was not found in the database, or is not visible to the database user: the allow-list or the user's permissions need fixing | Warning |
| **2004** | A `query_table` request asked for columns whose values are never returned (binary data, text without a length limit, unknown types). The table and the column names are logged | Information |
| **2005** | A `query_table` request on an allowed table was not valid. Only the kind and the position of each error are logged, never the values | Information |
| **2006** | A `query_table` request took longer than `SqlMcp:CommandTimeoutSeconds` and was stopped | Warning |
| **3001** | A tools/call request named a tool that does not exist, or sent a name that is not a string. Only the length of the name is logged, never the value | Warning |
| **3002** | A tools/call request did not send an argument that the tool's input schema marks as required. The tool and argument names come from the schema, not from the request | Warning |
| **3003** | A tools/call request sent an argument with the wrong type, or with a name that is not in the tool's input schema. Only its position is logged, never what was sent | Information |

Numbering: 1000–1999 authentication, 2000–2999 table access, 3000–3999 invalid MCP requests (requests that do not match `tools/list`).

All events record the client IP address and User-Agent. The API key is never logged.
Rejected table names are logged at Information, not Warning: anyone with the API key could otherwise fill the logs with warnings. 2003 is a Warning because it points to a configuration error, not to the client.
2006 is a Warning because the query used the database for the whole time limit: the operator may need an index, a lower limit or fewer allowed tables.
The agent gets the same response for 2002 and 2003, so it cannot tell whether a table exists.
3001 and 3002 are Warnings, unlike rejected table names: an agent can ask for a table it is not allowed to see by mistake, but a real MCP client never sends these requests, so they point to a broken client or a probe. 3003 is at Information because a normal agent can write `"10"` instead of `10`.
Behind a reverse proxy, such as the Azure Container Apps ingress, the recorded IP address is the proxy's until the ForwardedHeaders middleware is configured. 🔜

## Known risks and planned countermeasures

| Risk | Countermeasure | Status |
|---|---|---|
| **Resource exhaustion** (many or heavy requests) | Command timeout; row cap and maximum size of each part of a query; rate limiting on `/mcp` and a request body size limit (Kestrel's default is about 30 MB, an MCP message is a few KB) before the public deployment; Resource Governor for the agent's sessions, classified by `ApplicationName` | ✅ timeout, row cap and query limits, 🔜 the rest |
| **Brute force on the API key** | Logging of failed attempts; rate limiting; Entra ID after the MVP | ✅ logging, 🔜 the rest |
| **Prompt injection from the data** (text stored in the database that tries to instruct the agent) | The server is read-only and the agent cannot run free SQL, so injected instructions cannot write or escalate; data is returned as data, never as instructions | 🔜 documented handling |
| **Configuration drift** between `SqlMcp:AllowedTables` and the database grants | Both lists must be kept in sync; the database layer still blocks anything not granted | Manual |
| **Sensitive columns** inside allowed tables | Column deny-list | 🔜 after the MVP |
| **Table names in descriptions** (`MS_Description` text written by the database owner can name tables outside the allow-list, e.g. "Foreign key to Customer.CustomerID") | Descriptions are returned as written, so their author decides what they reveal. A name alone gives no access: the allow-list and the database permissions still block those tables. Planned: a setting to leave descriptions out of the responses | Known limit, 🔜 setting after the MVP |
