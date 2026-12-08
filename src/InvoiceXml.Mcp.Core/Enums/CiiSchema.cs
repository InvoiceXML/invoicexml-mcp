using System.Text.Json.Serialization;

namespace InvoiceXml.Mcp.Core.Enums;

/// <summary>
/// Schema the produced CII is validated against. Format <c>cii</c> only. Wire
/// values match the API's <c>options.schema</c> field.
/// </summary>
[JsonConverter(typeof(JsonStringEnumConverter<CiiSchema>))]
public enum CiiSchema
{
    /// <summary>The generic UN/CEFACT CII D16B schema (the default).</summary>
    [JsonStringEnumMemberName("d16b")] D16B,

    /// <summary>The ZUGFeRD schema of the profile declared in specificationId, as the ZUGFeRD create endpoint uses.</summary>
    [JsonStringEnumMemberName("zugferd")] Zugferd,

    /// <summary>The Factur-X schema of the profile declared in specificationId, as the Factur-X create endpoint uses.</summary>
    [JsonStringEnumMemberName("facturx")] FacturX,
}
