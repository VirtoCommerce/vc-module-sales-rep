using System.Linq;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.Unicode;
using VirtoCommerce.SalesRep.Core.Models.Assistant;
using AssistantConstants = VirtoCommerce.SalesRep.Core.ModuleConstants.Assistant;

namespace VirtoCommerce.SalesRep.Data.Assistant;

public static class SalesRepAssistantJson
{
    // Every script readable as itself (far fewer tokens than \u escapes); quotes, control and HTML characters stay escaped.
    public static JsonSerializerOptions SnapshotOptions { get; } = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        Encoder = JavaScriptEncoder.Create(UnicodeRanges.All),
        WriteIndented = false,
    };

    public static JsonSerializerOptions AnswerOptions { get; } = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        PropertyNameCaseInsensitive = true,
    };

    public static string SerializeSnapshot(SalesRepAssistantSnapshot snapshot)
    {
        return JsonSerializer.Serialize(snapshot, SnapshotOptions);
    }

    public static SalesRepAssistantAnswer DeserializeAnswer(string json)
    {
        return JsonSerializer.Deserialize<SalesRepAssistantAnswer>(json, AnswerOptions);
    }

    /// <summary>The answer's JSON schema for structured output: every property required, no others allowed.</summary>
    public static string CreateAnswerSchema()
    {
        var evidence = Object(
            ("metric", Enum(AssistantConstants.Metrics.All)),
            ("value", Type("string")),
            ("period", NullableString()));

        var step = Object(
            ("title", Type("string")),
            ("action", Type("string")),
            ("reason", Type("string")),
            ("confidence", Enum(AssistantConstants.Confidence.All)),
            ("customerRef", NullableString()),
            ("evidence", Array(evidence)),
            ("rules", Array(Type("string"))));

        var answer = Object(
            ("summary", Type("string")),
            ("recommendations", Array(step)),
            ("missingData", Array(Type("string"))));

        return answer.ToJsonString();
    }

    private static JsonObject Object(params (string Name, JsonNode Schema)[] properties)
    {
        var props = new JsonObject();
        foreach (var (name, schema) in properties)
        {
            props[name] = schema;
        }

        return new JsonObject
        {
            ["type"] = "object",
            ["properties"] = props,
            ["required"] = new JsonArray(properties.Select(x => (JsonNode)JsonValue.Create(x.Name)).ToArray()),
            ["additionalProperties"] = false,
        };
    }

    private static JsonObject Type(string type) => new() { ["type"] = type };

    private static JsonObject NullableString() => new()
    {
        ["anyOf"] = new JsonArray(Type("string"), Type("null")),
    };

    private static JsonObject Enum(string[] values) => new()
    {
        ["type"] = "string",
        ["enum"] = new JsonArray(values.Select(x => (JsonNode)JsonValue.Create(x)).ToArray()),
    };

    private static JsonObject Array(JsonNode items) => new() { ["type"] = "array", ["items"] = items };
}
