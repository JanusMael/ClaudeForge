namespace Bennewitz.Ninja;

/// <summary>
/// Marks a resource-lookup helper's key parameter: every argument must be one of
/// <see cref="Keys"/>' <c>const string</c> fields.
/// </summary>
/// <remarks>
/// CodeQuality's <c>BNCQ3003</c> and <c>BNCQ1011</c> find this by its full name, and no package
/// ships it, so it is declared here, once. ⛔ Declaring it in a second project that references this
/// one is CS0436, an error under warnings as errors: move it down instead.
/// </remarks>
[AttributeUsage(AttributeTargets.Parameter)]
internal sealed class ResourceKeyAttribute(Type keys) : Attribute
{
    /// <summary>The class whose <c>const string</c> fields are the keys.</summary>
    public Type Keys { get; } = keys;
}
