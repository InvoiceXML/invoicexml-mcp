using System.ComponentModel;
using InvoiceXml.Mcp.Core.Enums;
using InvoiceXml.Mcp.Core.Interfaces;
using InvoiceXml.Mcp.Core.Services;
using ModelContextProtocol.Protocol;
using ModelContextProtocol.Server;

namespace InvoiceXml.Mcp.Core.Tools;

/// <summary>
/// MCP tool that pulls content out of an e-invoice via
/// <c>POST /v1/extract/{json|xml|attachments}</c>: the structured invoice
/// document as JSON, the embedded EN 16931 CII XML, or the embedded supporting
/// documents as a ZIP. The json and attachments targets read a hybrid PDF/A-3
/// (Factur-X / ZUGFeRD) or a plain CII / UBL invoice XML; the xml target reads a
/// hybrid PDF only, since the embedded XML is what it pulls out.
/// </summary>
[McpServerToolType]
public sealed class ExtractInvoiceTool
{
    private readonly IInvoiceXmlClient _client;
    private readonly IRemoteFileFetcher _fetcher;

    public ExtractInvoiceTool(IInvoiceXmlClient client, IRemoteFileFetcher fetcher)
    {
        _client = client ?? throw new ArgumentNullException(nameof(client));
        _fetcher = fetcher ?? throw new ArgumentNullException(nameof(fetcher));
    }

    [McpServerTool(Name = "extract_invoice", Title = "Extract Invoice Data", ReadOnly = true, OpenWorld = true)]
    [Description(
        "Extract content from an e-invoice. " +
        "Choose 'target': 'json' for a structured invoice document as an { \"invoice\": { ... } } envelope " +
        "(fields like seller, buyer, lines, totals sit under the invoice key), " +
        "'xml' for the raw embedded EN 16931 CII XML, " +
        "or 'attachments' for every embedded supporting document (BG-24 attachments with a BT-125 payload, e.g. " +
        "timesheets or delivery notes) bundled as a ZIP archive. Documents referenced only by external URI " +
        "(BT-124) are not downloaded, and an invoice with no embedded attachments returns an error saying so. " +
        "\n\n" +
        "Targets 'json' and 'attachments' read a hybrid PDF/A-3 e-invoice (Factur-X or ZUGFeRD) or a plain CII / UBL " +
        "invoice XML, so 'json' is also the way to show the content of an XML invoice (one you just created, " +
        "converted or transformed) as readable fields. Target 'xml' reads a hybrid PDF only; the PDF must contain an " +
        "embedded XML attachment, otherwise the result is an error. " +
        "\n\n" +
        "Provide the document via EXACTLY ONE of these inputs:\n" +
        "• pdfUrl: a public https:// URL to the PDF; the server downloads it. PREFER THIS whenever a URL exists.\n" +
        "• pdfBase64: the PDF as base64. " + FileInputResolver.Base64Guidance + "\n" +
        "• xml: the invoice XML as text (targets 'json' and 'attachments').\n" +
        "• xmlUrl: a public https:// URL to the XML (targets 'json' and 'attachments').\n" +
        "If you set none or several, the result is an input error explaining what to fix.\n" +
        "\n" +
        "Only use the ACTUAL bytes/text of the file. Never reconstruct, guess, or synthesize a document. " +
        "If you cannot access the real file, ask the user for a public https:// URL or to paste it.\n" +
        "\n" +
        "On success the result is a short summary plus the extracted JSON or XML inline as text; target 'attachments' " +
        "delivers the ZIP as an embedded resource attachment instead (refer to it by file name, do not read its bytes). " +
        "On failure the result has isError=true and a JSON body with { success:false, failureCategory, errors[], guidance }.")]
    public async Task<CallToolResult> ExtractInvoiceAsync(
        [Description("What to extract: 'json' for a structured invoice document, 'xml' for the embedded CII XML, 'attachments' for the embedded supporting documents as a ZIP.")]
        ExtractTarget target,

        CancellationToken cancellationToken,

        [Description("A public https:// URL to the PDF; the server fetches it. Provide exactly one input.")]
        string? pdfUrl = null,

        [Description("The PDF as base64 (" + FileInputResolver.Base64ParameterNote + "). Provide exactly one input.")]
        string? pdfBase64 = null,

        [Description("For targets 'json' and 'attachments': the invoice XML (CII or UBL) as text. Provide exactly one input.")]
        string? xml = null,

        [Description("For targets 'json' and 'attachments': a public https:// URL to the invoice XML. Provide exactly one input.")]
        string? xmlUrl = null)
    {
        var slug = target.ToString().ToLowerInvariant();

        var exclusive = DocumentInput.ValidateExactlyOne(pdfUrl, pdfBase64, xml, xmlUrl, slug);
        if (exclusive is not null)
            return exclusive;

        var providedXml = DocumentInput.IsXmlInput(xml, xmlUrl);
        if (providedXml && target == ExtractTarget.Xml)
        {
            return ArtifactTools.InputError("INPUT-SOURCE-MISMATCH",
                "Target 'xml' pulls the embedded XML out of a hybrid PDF; provide the document via pdfUrl or pdfBase64. " +
                "XML input (xml / xmlUrl) is accepted by targets 'json' and 'attachments'.",
                ["xml", "xmlUrl"], slug);
        }

        var (document, inputError) = await DocumentInput
            .ResolveAsync(_fetcher, pdfUrl, pdfBase64, xml, xmlUrl, slug, cancellationToken)
            .ConfigureAwait(false);
        if (inputError is not null)
            return inputError;

        return await ArtifactTools.ExecuteAsync(
            slug,
            () => _client.ExtractAsync(target, document!.Content, document.ContentType, document.FileName, cancellationToken),
            artifact => target switch
            {
                ExtractTarget.Json =>
                    $"Extracted a structured invoice document (JSON, {artifact.Content.Length:N0} bytes) from the {(providedXml ? "XML" : "PDF")}. " +
                    "The response is included inline below; the document fields sit under its 'invoice' key.",
                ExtractTarget.Attachments =>
                    $"Extracted the embedded supporting documents from the invoice as {artifact.FileName} ({artifact.Content.Length:N0} bytes). " +
                    "The ZIP is delivered as an embedded resource attachment; refer to it by file name and do not attempt to read its bytes.",
                _ =>
                    $"Extracted the embedded CII XML ({artifact.Content.Length:N0} bytes) from the PDF as {artifact.FileName}. The XML is included inline below.",
            },
            cancellationToken).ConfigureAwait(false);
    }
}
