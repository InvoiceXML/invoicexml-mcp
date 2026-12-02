using System.ComponentModel;
using System.Text.Json;
using InvoiceXml.Mcp.Core.Interfaces;
using InvoiceXml.Mcp.Core.Models;
using InvoiceXml.Mcp.Core.Services;
using ModelContextProtocol.Protocol;
using ModelContextProtocol.Server;

namespace InvoiceXml.Mcp.Core.Tools;

/// <summary>
/// MCP tool that wraps <c>POST /v1/extract/meta</c>: tells what a file is (a hybrid
/// e-invoice PDF, a CII or UBL e-invoice XML, a plain PDF or anything else) and, for
/// an e-invoice, which validation to run next. Answers every readable file, so an
/// agent can sort files of unknown type before validating them.
/// </summary>
[McpServerToolType]
public sealed class DetectInvoiceFileTool
{
    private const string ValidateRoutePrefix = "/v1/validate/";

    private readonly IInvoiceXmlClient _client;
    private readonly IRemoteFileFetcher _fetcher;

    public DetectInvoiceFileTool(IInvoiceXmlClient client, IRemoteFileFetcher fetcher)
    {
        _client = client ?? throw new ArgumentNullException(nameof(client));
        _fetcher = fetcher ?? throw new ArgumentNullException(nameof(fetcher));
    }

    /// <summary>
    /// How the tool explains <c>validateWith</c>: which validation tool of this server
    /// each route means. Pinned by tests together with <see cref="NextStep"/>.
    /// </summary>
    public const string ValidateWithGuidance =
        "'validateWith' names the validation endpoint to call next: '/v1/validate/zugferd' means validate_pdf_invoice " +
        "with format 'zugferd'; '/v1/validate/xrechnung', '/v1/validate/cii' and '/v1/validate/ubl' mean " +
        "validate_xml_invoice with format 'xrechnung', 'cii' or 'ubl'. It is null when the file is no e-invoice.";

    [McpServerTool(Name = "detect_invoice_file", Title = "Detect Invoice File Type", ReadOnly = true, OpenWorld = true)]
    [Description(
        "Tell what a file is: a hybrid PDF carrying a ZUGFeRD, Factur-X or XRechnung invoice XML, a CII or UBL " +
        "e-invoice XML (XRechnung included), a PDF without an invoice XML, or any other file. Use it as the first step " +
        "to sort files of unknown type, for example the attachments of an inbound email, before validating them. " +
        "The type is read from the content, not from the file name. This only reads the file; no AI is involved." +
        "\n\n" +
        "Every readable file gets an answer, e-invoice or not. 'type' is 'hybrid-pdf', 'xml', 'pdf' or 'other', and " +
        "'isEInvoice' is true for 'hybrid-pdf' and 'xml'. For an e-invoice the result adds 'syntax' ('cii' or 'ubl'), " +
        "'profile' (the declared profile, e.g. 'en16931', 'extended', 'xrechnung', 'peppol-bis-3'), 'customizationId' " +
        "(the declared specification identifier exactly as written) and 'hasAttachments' (true when the invoice XML " +
        "embeds supporting documents, which extract_invoice with target 'attachments' returns). " + ValidateWithGuidance +
        "\n\n" +
        "Provide the file via EXACTLY ONE of these inputs:\n" +
        "• pdfUrl: a public https:// URL to the file (a PDF or any other file); the server downloads it. PREFER THIS whenever a URL exists.\n" +
        "• pdfBase64: the file as base64 (a PDF or any other file). " + FileInputResolver.Base64Guidance + "\n" +
        "• xml: an XML file as text.\n" +
        "• xmlUrl: a public https:// URL to an XML file.\n" +
        "If you set none or several, the result is an input error explaining what to fix.\n" +
        "\n" +
        "Only use the ACTUAL bytes/text of the file. Never reconstruct, guess, or synthesize a document. " +
        "If you cannot access the real file, ask the user for a public https:// URL or to paste it.\n" +
        "\n" +
        "On success the result is a short summary with the next step plus the detection result as JSON. " +
        "On failure the result has isError=true and a JSON body with { success:false, failureCategory, errors[], guidance }.")]
    public async Task<CallToolResult> DetectInvoiceFileAsync(
        CancellationToken cancellationToken,

        [Description("A public https:// URL to the file (a PDF or any other file); the server fetches it. Provide exactly one input.")]
        string? pdfUrl = null,

        [Description("The file as base64, a PDF or any other file (" + FileInputResolver.Base64ParameterNote + "). Provide exactly one input.")]
        string? pdfBase64 = null,

        [Description("An XML file as text. Provide exactly one input.")]
        string? xml = null,

        [Description("A public https:// URL to an XML file. Provide exactly one input.")]
        string? xmlUrl = null)
    {
        var exclusive = DocumentInput.ValidateExactlyOne(pdfUrl, pdfBase64, xml, xmlUrl, slug: null);
        if (exclusive is not null)
            return exclusive;

        var (document, inputError) = await DocumentInput
            .ResolveAsync(_fetcher, pdfUrl, pdfBase64, xml, xmlUrl, slug: null, cancellationToken)
            .ConfigureAwait(false);
        if (inputError is not null)
            return inputError;

        ToolFailure.Translation failure;
        try
        {
            var meta = await _client
                .ExtractMetaAsync(document!.Content, document.ContentType, document.FileName, cancellationToken)
                .ConfigureAwait(false);

            return new CallToolResult
            {
                Content =
                [
                    new TextContentBlock { Text = Summarize(meta) },
                    new TextContentBlock { Text = JsonSerializer.Serialize(meta, InvoiceXmlJsonOptions.Default) },
                ],
            };
        }
        catch (InvoiceXmlApiException ex)
        {
            failure = ToolFailure.FromApiException(ex);
        }
        catch (HttpRequestException ex)
        {
            failure = ToolFailure.FromNetworkException(ex);
        }
        catch (TaskCanceledException ex) when (!cancellationToken.IsCancellationRequested)
        {
            failure = ToolFailure.FromNetworkException(ex);
        }

        return ArtifactTools.Failure(formatSlug: null, failure);
    }

    /// <summary>One or two sentences saying what the file is and what to do with it next.</summary>
    internal static string Summarize(ExtractMetaResult meta)
    {
        var what = meta.Type switch
        {
            "hybrid-pdf" => "a hybrid PDF with an embedded invoice XML",
            "xml" => "an e-invoice XML",
            "pdf" => "a PDF without an embedded invoice XML, so it is not an e-invoice",
            _ => "neither a PDF nor an e-invoice XML, so it is not an e-invoice",
        };

        if (!meta.IsEInvoice)
            return $"The file is {what}. There is nothing to validate.";

        var details = string.Join(", ", new[]
        {
            meta.Syntax?.ToUpperInvariant(),
            meta.Profile is null ? null : $"profile '{meta.Profile}'",
        }.Where(part => part is not null));
        var attachments = meta.HasAttachments
            ? " It embeds supporting documents; extract_invoice with target 'attachments' returns them."
            : string.Empty;

        return $"The file is {what}{(details.Length > 0 ? $" ({details})" : string.Empty)}. " +
               NextStep(meta.Type, meta.ValidateWith) + attachments;
    }

    /// <summary>Maps the API's <c>validateWith</c> route to this server's validation tool.</summary>
    internal static string NextStep(string type, string? validateWith)
    {
        if (validateWith is null || !validateWith.StartsWith(ValidateRoutePrefix, StringComparison.Ordinal))
            return validateWith is null ? "Validate it next." : $"Validate it next with {validateWith}.";

        var format = validateWith[ValidateRoutePrefix.Length..];
        var tool = type == "hybrid-pdf" ? "validate_pdf_invoice" : "validate_xml_invoice";
        return $"Validate it next with {tool} using format '{format}'.";
    }
}
