using System.Text.Json;

namespace SqlServerMcp.Server.Filters;

/// <summary>
/// Compares the arguments of a tool call with the tool's input schema, to find the values the SDK could not read:
/// for those it would throw, log an Error and answer with a generic text.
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
    /// Returns the position of the first argument that does not match, e.g. "filters[0][1].operator", or <see langword="null"/> if all match.
    /// The names in it come from the schema and the numbers from this method, never from the client.
    /// </summary>
    /// <param name="inputSchema">The input schema of the tool.</param>
    /// <param name="arguments">The arguments sent by the client. The ones that are not in the schema are ignored, as the SDK does.</param>
    public static string? FindMismatch(JsonElement inputSchema, IEnumerable<KeyValuePair<string, JsonElement>> arguments)
    {
        if (!inputSchema.TryGetProperty("properties", out var properties))
        {
            return null;
        }

        foreach (var (name, value) in arguments)
        {
            if (properties.TryGetProperty(name, out var schema) && FindMismatch(schema, value, name) is { } mismatch)
            {
                return mismatch;
            }
        }

        return null;
    }

    private static string? FindMismatch(JsonElement schema, JsonElement value, string position)
    {
        // No "type" means that any value is allowed (the value of a filter).
        if (schema.ValueKind != JsonValueKind.Object || !schema.TryGetProperty("type", out var type))
        {
            return null;
        }

        var hasEnum = schema.TryGetProperty("enum", out var allowedValues);

        if (value.ValueKind == JsonValueKind.Null)
        {
            return AcceptsNull(type, hasEnum) ? null : position;
        }

        if (!Types(type).Any(typeName => HasType(value, typeName)) || (hasEnum && !IsInEnum(value, allowedValues)))
        {
            return position;
        }

        return value.ValueKind switch
        {
            JsonValueKind.Array => FindMismatchInItems(schema, value, position),
            JsonValueKind.Object => FindMismatchInProperties(schema, value, position),
            _ => null
        };
    }

    private static string? FindMismatchInItems(JsonElement schema, JsonElement array, string position)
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

    private static string? FindMismatchInProperties(JsonElement schema, JsonElement value, string position)
    {
        // The SDK does not report a missing property inside an object: it silently uses the default of its type.
        if (schema.TryGetProperty("required", out var required))
        {
            foreach (var name in required.EnumerateArray().Select(item => item.GetString()!))
            {
                if (!value.TryGetProperty(name, out _))
                {
                    return $"{position}.{name}";
                }
            }
        }

        if (!schema.TryGetProperty("properties", out var properties))
        {
            return null;
        }

        foreach (var property in properties.EnumerateObject())
        {
            if (value.TryGetProperty(property.Name, out var propertyValue)
                && FindMismatch(property.Value, propertyValue, $"{position}.{property.Name}") is { } mismatch)
            {
                return mismatch;
            }
        }

        return null;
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
