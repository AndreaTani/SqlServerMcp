using System.Text.Json;

using SqlServerMcp.Server.Filters;

namespace SqlServerMcp.Server.Tests;

/// <summary>
/// Unit tests for <see cref="ArgumentSchemaChecker"/>, with a small schema written like the ones the SDK builds.
/// </summary>
[Trait(TestTraits.Category, TestCategories.Unit)]
public sealed class ArgumentSchemaCheckerTests
{
    private const string Schema = """
        {
          "type": "object",
          "properties": {
            "name": { "type": "string" },
            "count": { "type": "integer" },
            "top": { "type": ["integer", "null"], "default": null },
            "flag": { "type": "boolean" },
            "ratio": { "type": "number" },
            "direction": { "type": "string", "enum": ["Asc", "Desc"] },
            "groups": {
              "type": "array",
              "items": {
                "type": ["array", "null"],
                "items": {
                  "type": ["object", "null"],
                  "properties": {
                    "operator": { "type": ["string", "null"], "enum": ["Equal", "In", null] },
                    "value": { "default": null }
                  },
                  "required": ["operator"]
                }
              }
            }
          },
          "required": ["name"]
        }
        """;

    [Theory]
    [InlineData("""{ "name": "x", "count": 5, "top": null, "flag": true, "ratio": 1.5 }""")]
    // Null for a text, a list or an object reaches the tool: Core has a more precise message.
    [InlineData("""{ "name": null, "groups": null }""")]
    // The SDK ignores case when it reads an enum.
    [InlineData("""{ "direction": "DESC", "groups": [[{ "operator": "in", "value": [1, 2] }]] }""")]
    [InlineData("""{ "groups": [null, [], [null, { "operator": null }]] }""")]
    // No type in the schema: any value.
    [InlineData("""{ "groups": [[{ "operator": "Equal", "value": { "a": 1 } }]] }""")]
    [InlineData("{}")]
    public void FindMismatch_MatchingArguments_ReturnsNull(string arguments)
    {
        Assert.Null(FindMismatch(arguments));
    }

    [Theory]
    [InlineData("""{ "name": 42 }""", "name")]
    [InlineData("""{ "count": "10" }""", "count")]
    [InlineData("""{ "count": 1.5 }""", "count")]
    // A valid integer for JSON Schema, but too large for an int.
    [InlineData("""{ "count": 5000000000 }""", "count")]
    [InlineData("""{ "count": null }""", "count")]
    [InlineData("""{ "top": "abc" }""", "top")]
    [InlineData("""{ "flag": "true" }""", "flag")]
    [InlineData("""{ "ratio": "1.5" }""", "ratio")]
    [InlineData("""{ "direction": "Up" }""", "direction")]
    [InlineData("""{ "direction": null }""", "direction")]
    [InlineData("""{ "groups": {} }""", "groups")]
    // The conditions without their groups: the most likely mistake of an agent.
    [InlineData("""{ "groups": [{ "operator": "Equal" }] }""", "groups[0]")]
    [InlineData("""{ "groups": [[], [{ "operator": "Equal" }, { "operator": "LIKES" }]] }""", "groups[1][1].operator")]
    [InlineData("""{ "groups": [[{ "operator": 42 }]] }""", "groups[0][0].operator")]
    [InlineData("""{ "groups": [[{ "value": 1 }]] }""", "groups[0][0].operator")]
    public void FindMismatch_WrongArgument_ReturnsItsPosition(string arguments, string expected)
    {
        // The record compares the names by reference: null means that the value is wrong, not a name.
        Assert.Equal(new ArgumentMismatch(expected), FindMismatch(arguments));
    }

    [Theory]
    [InlineData("""{ "Name": "x" }""", "arguments", "name, count, top, flag, ratio, direction, groups")]
    [InlineData("""{ "name": "x", "group": [] }""", "arguments", "name, count, top, flag, ratio, direction, groups")]
    [InlineData("""{ "groups": [[{ "operator": "Equal" }, { "operator": "Equal", "val": 1 }]] }""", "groups[0][1]", "operator, value")]
    public void FindMismatch_UnknownName_ReturnsValidNames(string arguments, string expectedPosition, string expectedNames)
    {
        var mismatch = FindMismatch(arguments);

        Assert.NotNull(mismatch);
        Assert.Equal(expectedPosition, mismatch.Position);
        Assert.Equal(expectedNames, string.Join(", ", mismatch.ValidNames ?? []));
    }

    [Fact]
    public void FindMismatch_NameWrittenTwice_ChecksBothValues()
    {
        // The SDK reads both values and throws on the first, even if the second is right.
        var mismatch = FindMismatch("""{ "groups": [[{ "operator": "LIKES", "operator": "Equal" }]] }""");

        Assert.Equal(new ArgumentMismatch("groups[0][0].operator"), mismatch);
    }

    [Fact]
    public void FindMismatch_ToolWithoutArguments_AcceptsAnything()
    {
        var schema = JsonElement.Parse("""{ "type": "object", "properties": {} }""");
        var arguments = new Dictionary<string, JsonElement> { ["dummy"] = JsonElement.Parse("1") };

        Assert.Null(ArgumentSchemaChecker.FindMismatch(schema, arguments));
    }

    private static ArgumentMismatch? FindMismatch(string arguments)
    {
        var parsed = JsonElement.Parse(arguments).EnumerateObject().ToDictionary(property => property.Name, property => property.Value);

        return ArgumentSchemaChecker.FindMismatch(JsonElement.Parse(Schema), parsed);
    }
}
