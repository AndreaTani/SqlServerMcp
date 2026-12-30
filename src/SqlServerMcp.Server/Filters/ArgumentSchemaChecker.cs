using System.Text.Json;

namespace SqlServerMcp.Server.Filters;

/// <summary>
/// Compares the arguments of a tool call with the tool's input schema, to find the values the SDK could not read:
/// for those it would throw, log an Error and answer with a generic text. It also finds the names that are not in the schema,
/// which the SDK would silently ignore: with "filter" instead of "filters", the agent would get unfiltered rows without knowing it.
/// </summary>
/// <remarks>
/// It knows only the part of JSON Schema that the SDK writes for our tools (<see cref="KnownKeywords"/>, <see cref="KnownTypes"/>).
/// A test reads the real schemas and fails if a new keyword or type appears, for example after an update of the SDK.
/// </remarks>
internal static class ArgumentSchemaChecker
{
    /// <summary>The schema keywords this class handles, or can safely ignore (description, default).</summary>
    public static readonly IReadOnlySet<string> KnownKeywords = new HashSet<string>(StringComparer.Ordinal)
    {
        "type", "properties", "items", "required", "enum", "description", "default"
    };

    /// <summary>The values of "type" this class handles.</summary>
    public static readonly IReadOnlySet<string> KnownTypes = new HashSet<string>(StringComparer.Ordinal)
    {
        "string", "integer", "number", "boolean", "array", "object", "null"
    };

    /// <summary>
    /// Returns the first argument that does not match, or <see langword="null"/> if all match.
    /// </summary>
    /// <param name="inputSchema">The input schema of the tool.</param>
    /// <param name="arguments">The arguments sent by the client.</param>
    public static ArgumentMismatch? FindMismatch(JsonElement inputSchema, IEnumerable<KeyValuePair<string, JsonElement>> arguments)
    {
        // A tool without arguments (list_tables) has nothing to misread, and some clients send it a dummy argument: accept anything.
        if (!inputSchema.TryGetProperty("properties", out var properties) || !properties.EnumerateObject().Any())
        {
            return null;
        }

        return FindMismatchInNames(properties, arguments, parentPosition: null);
    }

    /// <summary>
    /// Checks each name sent by the client, then its value. The comparison is case-sensitive, as the names in the schema are.
    /// It goes through what the client sent, not through the schema: a name written twice is checked twice, because the SDK reads both.
    /// </summary>
    private static ArgumentMismatch? FindMismatchInNames(JsonElement properties, IEnumerable<KeyValuePair<string, JsonElement>> values, string? parentPosition)
    {
        foreach (var (name, value) in values)
        {
            if (!properties.TryGetProperty(name, out var schema))
            {
                return new ArgumentMismatch(parentPosition ?? "arguments", [.. properties.EnumerateObject().Select(property => property.Name)]);
            }

            // From here on the name is one of ours: it is safe to repeat.
            var position = parentPosition is null ? name : $"{parentPosition}.{name}";

            if (FindMismatch(schema, value, position) is { } mismatch)
            {
                return mismatch;
            }
        }

        return null;
    }

    private static ArgumentMismatch? FindMismatch(JsonElement schema, JsonElement value, string position)
    {
        // No "type" means that any value is allowed (the value of a filter).
        if (schema.ValueKind != JsonValueKind.Object || !schema.TryGetProperty("type", out var type))
        {
            return null;
        }

        var hasEnum = schema.TryGetProperty("enum", out var allowedValues);

        if (value.ValueKind == JsonValueKind.Null)
        {
            return AcceptsNull(type, hasEnum) ? null : new ArgumentMismatch(position);
        }

        if (!Types(type).Any(typeName => HasType(value, typeName)) || (hasEnum && !IsInEnum(value, allowedValues)))
        {
            return new ArgumentMismatch(position);
        }

        return value.ValueKind switch
        {
            JsonValueKind.Array => FindMismatchInItems(schema, value, position),
            JsonValueKind.Object => FindMismatchInProperties(schema, value, position),
            _ => null
        };
    }

    private static ArgumentMismatch? FindMismatchInItems(JsonElement schema, JsonElement array, string position)
    {
        if (!schema.TryGetProperty("items", out var itemSchema))
        {
            return null;
        }

        var index = 0;

        foreach (var item in array.EnumerateArray())
        {
            if (FindMismatch(itemSchema, item, $"{position}[{index}]") is { } mismatch)
            {
                return mismatch;
            }

            index++;
        }

        return null;
    }

    private static ArgumentMismatch? FindMismatchInProperties(JsonElement schema, JsonElement value, string position)
    {
        // The SDK does not report a missing property inside an object: it silently uses the default of its type.
        if (schema.TryGetProperty("required", out var required))
        {
            foreach (var name in required.EnumerateArray().Select(item => item.GetString()!))
            {
                if (!value.TryGetProperty(name, out _))
                {
                    return new ArgumentMismatch($"{position}.{name}");
                }
            }
        }

        return schema.TryGetProperty("properties", out var properties)
            ? FindMismatchInNames(properties, value.EnumerateObject().Select(property => KeyValuePair.Create(property.Name, property.Value)), position)
            : null;
    }

    /// <summary>
    /// The SDK can read null where the schema says so, and also as a text, a list or an object: there the tool receives null
    /// and Core answers with a more precise message. It cannot read null as a number, a boolean or an enum.
    /// </summary>
    private static bool AcceptsNull(JsonElement type, bool hasEnum)
    {
        var types = Types(type).ToList();

        return types.Contains("null") || (!hasEnum && types.TrueForAll(name => name is "string" or "array" or "object"));
    }

    /// <summary>"type" is a single name, or a list of names when more than one is allowed.</summary>
    private static IEnumerable<string> Types(JsonElement type)
    {
        return type.ValueKind == JsonValueKind.Array
            ? type.EnumerateArray().Select(item => item.GetString()!)
            : [type.GetString()!];
    }

    private static bool HasType(JsonElement value, string typeName)
    {
        return typeName switch
        {
            "string" => value.ValueKind == JsonValueKind.String,
            // Stricter than JSON Schema: a larger number is a valid integer, but the SDK could not read it as an int.
            "integer" => value.ValueKind == JsonValueKind.Number && value.TryGetInt32(out _),
            "number" => value.ValueKind == JsonValueKind.Number,
            "boolean" => value.ValueKind is JsonValueKind.True or JsonValueKind.False,
            "array" => value.ValueKind == JsonValueKind.Array,
            "object" => value.ValueKind == JsonValueKind.Object,
            _ => false
        };
    }

    /// <summary>Ignores case, as the SDK does when it reads an enum.</summary>
    private static bool IsInEnum(JsonElement value, JsonElement allowedValues)
    {
        return value.ValueKind == JsonValueKind.String
            && allowedValues.EnumerateArray().Any(allowed =>
                allowed.ValueKind == JsonValueKind.String && string.Equals(allowed.GetString(), value.GetString(), StringComparison.OrdinalIgnoreCase));
    }
}

/// <summary>
/// The first argument of a tool call that does not match the input schema.
/// </summary>
/// <param name="Position">Where it is, e.g. "filters[0][1].operator". Its names come from the schema and its numbers from the checker, never from the client.</param>
/// <param name="ValidNames">When the client used a name that is not in the schema: the names it can use there. The wrong name is never repeated. Otherwise <see langword="null"/>.</param>
internal sealed record ArgumentMismatch(string Position, IReadOnlyList<string>? ValidNames = null);
