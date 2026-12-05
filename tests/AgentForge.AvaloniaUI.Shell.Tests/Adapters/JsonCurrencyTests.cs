using Bennewitz.Ninja.AgentForge.AvaloniaUI.Shell.Adapters;

namespace Bennewitz.Ninja.AgentForge.AvaloniaUI.Shell.Tests.Adapters;

/// <summary>
/// Direct tests for <see cref="JsonCurrency"/>, ported from ClaudeForge.Tests (plans/00008 step 15)
/// and extended to every scalar branch: the conversion is the contract between the editor library
/// and the settings engine, and nothing about it is a product's.
/// </summary>
public sealed class JsonCurrencyTests
{
    // ── ToJsonNode (currency → JsonNode) ──────────────────────────────

    [Fact]
    public void ToJsonNode_Null_ReturnsNull()
    {
        Assert.Null(JsonCurrency.ToJsonNode(null));
    }

    [Theory]
    [InlineData(true, "true")]
    [InlineData(false, "false")]
    public void ToJsonNode_Bool_ProducesJsonBoolean(bool input, string expectedJson)
    {
        Assert.Equal(expectedJson, JsonCurrency.ToJsonNode(input)!.ToJsonString());
    }

    [Fact]
    public void ToJsonNode_Numbers_ProduceJsonNumbers_IntAndFloatWidened()
    {
        Assert.Equal("42", JsonCurrency.ToJsonNode(42L)!.ToJsonString());
        Assert.Equal("42", JsonCurrency.ToJsonNode(42)!.ToJsonString());
        Assert.Equal("1.5", JsonCurrency.ToJsonNode(1.5d)!.ToJsonString());
        Assert.Equal("2.5", JsonCurrency.ToJsonNode(2.5f)!.ToJsonString());
        MessageAssert.Equal(42L, JsonCurrency.ToJsonNode(42)!.GetValue<long>(),
            "An int is widened to long, the currency's integer type.");
        Assert.Equal(2.5d, JsonCurrency.ToJsonNode(2.5f)!.GetValue<double>());
    }

    [Fact]
    public void ToJsonNode_String_ProducesJsonString()
    {
        Assert.Equal("\"hello\"", JsonCurrency.ToJsonNode("hello")!.ToJsonString());
    }

    [Fact]
    public void ToJsonNode_NonCurrencyType_IsStringified()
    {
        Guid id = Guid.Parse("01234567-89ab-cdef-0123-456789abcdef");

        MessageAssert.Equal("\"01234567-89ab-cdef-0123-456789abcdef\"", JsonCurrency.ToJsonNode(id)!.ToJsonString(),
            "A value outside the currency set is written as its ToString(), never dropped.");
    }

    [Fact]
    public void ToJsonNode_List_ProducesJsonArray()
    {
        IReadOnlyList<object?> input = ["a", 1L, true, null];
        JsonNode? node = JsonCurrency.ToJsonNode(input);
        Assert.IsType<JsonArray>(node);
        Assert.Equal("[\"a\",1,true,null]", node.ToJsonString());
    }

    [Fact]
    public void ToJsonNode_Dict_ProducesJsonObject_InTheMapsOrder()
    {
        IReadOnlyDictionary<string, object?> input = new Dictionary<string, object?> { ["a"] = 1L, ["b"] = "x" };
        JsonNode? node = JsonCurrency.ToJsonNode(input);
        Assert.IsType<JsonObject>(node);
        Assert.Equal("{\"a\":1,\"b\":\"x\"}", node.ToJsonString());
    }

    [Fact]
    public void ToJsonNode_NestedShapes_RoundTripStructure()
    {
        IReadOnlyDictionary<string, object?> nested = new Dictionary<string, object?>
        {
            ["inner"] = (IReadOnlyList<object?>)[1L, 2L, 3L],
        };
        Assert.Equal("{\"inner\":[1,2,3]}", JsonCurrency.ToJsonNode(nested)!.ToJsonString());
    }

    // ── FromJsonNode (JsonNode → currency) ────────────────────────────

    [Fact]
    public void FromJsonNode_Null_ReturnsNull()
    {
        Assert.Null(JsonCurrency.FromJsonNode(null));
    }

    [Fact]
    public void FromJsonNode_JsonBool_ReturnsBool()
    {
        Assert.Equal(true, JsonCurrency.FromJsonNode(JsonValue.Create(true)));
        Assert.Equal(false, JsonCurrency.FromJsonNode(JsonValue.Create(false)));
    }

    [Fact]
    public void FromJsonNode_EveryIntegerClrType_WidensToLong()
    {
        Assert.Equal(42L, JsonCurrency.FromJsonNode(JsonValue.Create(42L)));
        Assert.Equal(42L, JsonCurrency.FromJsonNode(JsonValue.Create(42)));
        Assert.Equal(42L, JsonCurrency.FromJsonNode(JsonValue.Create((short)42)));
        Assert.Equal(42L, JsonCurrency.FromJsonNode(JsonValue.Create((byte)42)));
    }

    [Fact]
    public void FromJsonNode_FloatingClrTypes_ReturnDouble()
    {
        Assert.Equal(1.5d, JsonCurrency.FromJsonNode(JsonValue.Create(1.5d)));
        Assert.Equal(2.5d, JsonCurrency.FromJsonNode(JsonValue.Create(2.5f)));
    }

    [Fact]
    public void FromJsonNode_JsonString_ReturnsString()
    {
        Assert.Equal("hello", JsonCurrency.FromJsonNode(JsonValue.Create("hello")));
    }

    [Fact]
    public void FromJsonNode_ParsedScalars_ReturnCurrency()
    {
        Assert.Equal(true, JsonCurrency.FromJsonNode(JsonNode.Parse("true")));
        Assert.Equal(7L, JsonCurrency.FromJsonNode(JsonNode.Parse("7")));
        Assert.Equal(0.25d, JsonCurrency.FromJsonNode(JsonNode.Parse("0.25")));
        Assert.Equal("s", JsonCurrency.FromJsonNode(JsonNode.Parse("\"s\"")));
    }

    [Fact]
    public void FromJsonNode_ScalarOutsideTheCurrency_IsReturnedAsText()
    {
        // A Guid-backed value is none of the currency's CLR types and is not JsonElement-backed, so
        // the converter falls back to the value's JSON text, quotes included.
        object? result = JsonCurrency.FromJsonNode(JsonValue.Create(Guid.Empty));

        MessageAssert.Equal("\"00000000-0000-0000-0000-000000000000\"", result,
            "A value no currency type can hold is surfaced as its text, not lost.");
    }

    [Fact]
    public void FromJsonNode_JsonArray_ReturnsListOfCurrency()
    {
        JsonArray arr = new("a", 1, true);
        IReadOnlyList<object?> result = Assert.IsAssignableFrom<IReadOnlyList<object?>>(JsonCurrency.FromJsonNode(arr));
        Assert.Equal(new object?[] { "a", 1L, true }, result);
    }

    [Fact]
    public void FromJsonNode_JsonObject_ReturnsAnOrderedMapOfCurrency()
    {
        JsonObject obj = new() { ["z"] = "v", ["a"] = 7 };
        IReadOnlyDictionary<string, object?> result =
            Assert.IsAssignableFrom<IReadOnlyDictionary<string, object?>>(JsonCurrency.FromJsonNode(obj));
        Assert.Equal("v", result["z"]);
        Assert.Equal(7L, result["a"]);
        MessageAssert.SequenceEqual(new[] { "z", "a" }, result.Keys,
            "Key order is the document's, not sorted and not hash order.");
    }

    // ── Round-trip ────────────────────────────────────────────────────

    [Fact]
    public void RoundTrip_NestedStructure_PreservesShape()
    {
        IReadOnlyDictionary<string, object?> original = new Dictionary<string, object?>
        {
            ["s"] = "x",
            ["n"] = 42L,
            ["b"] = true,
            ["arr"] = (IReadOnlyList<object?>)["a", 1L, false],
        };

        IReadOnlyDictionary<string, object?> roundTripped = Assert.IsAssignableFrom<IReadOnlyDictionary<string, object?>>(
            JsonCurrency.FromJsonNode(JsonCurrency.ToJsonNode(original)));
        Assert.Equal("x", roundTripped["s"]);
        Assert.Equal(42L, roundTripped["n"]);
        Assert.Equal(true, roundTripped["b"]);
        Assert.Equal(new object?[] { "a", 1L, false },
            Assert.IsAssignableFrom<IReadOnlyList<object?>>(roundTripped["arr"]));
    }
}
