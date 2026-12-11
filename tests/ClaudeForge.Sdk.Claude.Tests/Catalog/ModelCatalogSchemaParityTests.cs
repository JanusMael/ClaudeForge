using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using Bennewitz.Ninja.AgentForge.Core;
using Bennewitz.Ninja.ClaudeForge.Sdk.Claude.Catalog;
using Json.Schema;
using SchemaRegistry = Bennewitz.Ninja.AgentForge.Core.Schema.SchemaRegistry;

namespace Bennewitz.Ninja.ClaudeForge.Sdk.Claude.Tests.Catalog;

/// <summary>
/// Keeps the model catalog and the bundled JSON schema in lockstep. The catalog
/// is the source of truth for the value lists; this test fails CI if the schema's
/// <c>effortLevel</c> / <c>permissions.defaultMode</c> enums drift away from it
/// (e.g. after a schema refresh adds a mode the catalog doesn't know). Also
/// validates <c>model-catalog.json</c> against its own schema.
/// </summary>
/// <remarks>
/// The <c>effortLevel</c> comparison is against the catalog's <b>persistable</b>
/// effort ids, not every effort the catalog knows. Upstream deliberately excludes
/// the session-only level (<c>max</c>) from the persisted-setting
/// <c>effortLevel</c> enum — they're set via <c>CLAUDE_CODE_EFFORT_LEVEL</c> / <c>/effort</c>,
/// never written to settings.json — and the catalog mirrors that with
/// <c>EffortLevelInfo.Persists=false</c>. So the invariant is: schema's persisted enum ==
/// catalog's persistable ids.
/// </remarks>
public sealed class ModelCatalogSchemaParityTests
{
    private static JsonNode LoadMergedSchema()
    {
        byte[]? bytes = SchemaRegistry.TryReadBundledBytesMerged(BundledProduct.Named("claude-code-settings.json"));
        MessageAssert.NotNull(bytes, "Bundled claude-code-settings.json must be present.");
        return JsonNode.Parse(bytes)!;
    }

    private static HashSet<string> EnumAt(JsonNode node)
        => node.AsArray().Select(n => n!.GetValue<string>()).ToHashSet(StringComparer.Ordinal);

    [Fact]
    public void EffortLevelEnum_MatchesCatalog()
    {
        JsonNode schema = LoadMergedSchema();
        HashSet<string> schemaEnum = EnumAt(schema["properties"]!["effortLevel"]!["enum"]!);
        // Persisted-setting enum ↔ persistable catalog ids. The session-only level
        // (max, Persists=false) is intentionally absent from the schema's
        // effortLevel enum, so they're excluded here too — see class remarks.
        HashSet<string> catalog = ModelCatalogLoader.Load().PersistableEffortIds.ToHashSet(StringComparer.Ordinal);

        Assert.True(schemaEnum.SetEquals(catalog),
            $"effortLevel enum drift. schema=[{string.Join(",", schemaEnum)}] persistable-catalog=[{string.Join(",", catalog)}]");
    }

    [Fact]
    public void DefaultModeEnum_MatchesCatalog()
    {
        JsonNode schema = LoadMergedSchema();
        HashSet<string> schemaEnum = EnumAt(schema["properties"]!["permissions"]!["properties"]!["defaultMode"]!["enum"]!);
        HashSet<string> catalog = ModelCatalogLoader.Load().DefaultModes.Select(d => d.Id).ToHashSet(StringComparer.Ordinal);

        Assert.True(schemaEnum.SetEquals(catalog),
            $"permissions.defaultMode enum drift. schema=[{string.Join(",", schemaEnum)}] catalog=[{string.Join(",", catalog)}]");
    }

    [Fact]
    public void ModelCatalogJson_ValidatesAgainstItsSchema()
    {
        byte[]? catBytes = ClaudeResources.TryReadModelCatalog("model-catalog.json");
        byte[]? schBytes = ClaudeResources.TryReadModelCatalog("model-catalog.schema.json");
        MessageAssert.NotNull(catBytes, "model-catalog.json must be embedded.");
        MessageAssert.NotNull(schBytes, "model-catalog.schema.json must be embedded.");

        // A registry of its own, so the parse never touches Json.Schema's global one.
        JsonSchema schema = JsonSchema.FromText(
            Encoding.UTF8.GetString(schBytes),
            new BuildOptions { SchemaRegistry = new Json.Schema.SchemaRegistry() });
        using JsonDocument doc = JsonDocument.Parse(catBytes);
        EvaluationResults results = schema.Evaluate(
            doc.RootElement,
            new EvaluationOptions { OutputFormat = OutputFormat.List });

        Assert.True(results.IsValid, "model-catalog.json must validate against model-catalog.schema.json.");
    }

    [Fact]
    public void EveryAlias_ResolvesToARealModel()
    {
        ModelCatalog c = ModelCatalogLoader.Load();
        foreach (KeyValuePair<string, string> kv in c.Aliases)
        {
            Assert.True(c.Models.Any(m => m.Id == kv.Value),
                $"Alias '{kv.Key}' points at unknown model id '{kv.Value}'.");
        }
    }

    [Fact]
    public void EveryModel_DefaultEffort_IsSupportedOrNull()
    {
        ModelCatalog c = ModelCatalogLoader.Load();
        foreach (ModelInfo m in c.Models)
        {
            if (m.DefaultEffortLevel is null)
            {
                continue;
            }

            MessageAssert.Contains(
                m.DefaultEffortLevel,
                m.SupportedEffortLevels.ToList(),
                $"Model '{m.Id}' default effort '{m.DefaultEffortLevel}' is not in its supported set.");
        }
    }
}
