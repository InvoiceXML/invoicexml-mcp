using System.ComponentModel;

namespace InvoiceXml.Mcp.Core.Models;

/// <summary>
/// What an uploaded file is, as returned by <c>POST /v1/extract/meta</c>.
/// Mirrors the API's <c>ExtractMetaResponse</c>.
/// </summary>
public sealed class ExtractMetaResult
{
    [Description("What the file is: 'hybrid-pdf' (a PDF carrying a ZUGFeRD, Factur-X or XRechnung invoice XML), " +
                 "'xml' (a CII or UBL e-invoice), 'pdf' (a PDF without an invoice XML) or 'other' (anything else).")]
    public string Type { get; init; } = string.Empty;

    [Description("True when the file is an e-invoice (type 'hybrid-pdf' or 'xml').")]
    public bool IsEInvoice { get; init; }

    [Description("Syntax of the invoice XML: 'cii' or 'ubl'. Null when the file is no e-invoice.")]
    public string? Syntax { get; init; }

    [Description("The profile the invoice declares, for example 'en16931', 'basic', 'extended', 'xrechnung' or 'peppol-bis-3'.")]
    public string? Profile { get; init; }

    [Description("The specification identifier exactly as the invoice declares it.")]
    public string? CustomizationId { get; init; }

    [Description("The validation endpoint to call next, for example '/v1/validate/zugferd' or '/v1/validate/xrechnung'.")]
    public string? ValidateWith { get; init; }

    [Description("True when the invoice XML embeds supporting documents.")]
    public bool HasAttachments { get; init; }
}
