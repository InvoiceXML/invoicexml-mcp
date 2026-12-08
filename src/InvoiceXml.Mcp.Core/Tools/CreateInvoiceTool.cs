using System.ComponentModel;
using InvoiceXml.Mcp.Core.Enums;
using InvoiceXml.Mcp.Core.Interfaces;
using InvoiceXml.Mcp.Core.Models;
using InvoiceXml.Mcp.Core.Services;
using ModelContextProtocol.Protocol;
using ModelContextProtocol.Server;

namespace InvoiceXml.Mcp.Core.Tools;

/// <summary>
/// MCP tool that wraps the API's <c>/v1/create/{format}</c> family.
/// </summary>
/// <remarks>
/// The success path delegates to <see cref="ToolResults.ForArtifact"/>, which
/// puts PDF outputs into an <see cref="EmbeddedResourceBlock"/> so MCP clients
/// render them as downloadable attachments instead of feeding the base64 into
/// the LLM context window. Failures go through <see cref="ToolResults.ForFailure{TPayload}"/>
/// which sets <see cref="CallToolResult.IsError"/> so agent frameworks can apply
/// retry policy. Neither concern is implemented in this class; both seams live
/// in <see cref="ToolResults"/> so future <c>convert_*</c> / <c>render_*</c>
/// tools can reuse them without duplication.
/// </remarks>
[McpServerToolType]
public sealed class CreateInvoiceTool
{
    private readonly IInvoiceXmlClient _client;

    public CreateInvoiceTool(IInvoiceXmlClient client)
    {
        _client = client ?? throw new ArgumentNullException(nameof(client));
    }

    [McpServerTool(Name = "create_invoice", Title = "Create Invoice", ReadOnly = false, Destructive = false, OpenWorld = true)]
    [Description(
        "Generate a compliant e-invoice from a structured invoice document. " +
        "Choose the format that matches the buyer's jurisdiction: " +
        "'ubl' for Peppol / international Peppol BIS Billing 3.0, " +
        "'cii' for generic UN/CEFACT CII XML, " +
        "'xrechnung' for German public sector, " +
        "'facturx' for French and German private sector (hybrid PDF), " +
        "'zugferd' for German private sector (hybrid PDF). " +
        "\n\n" +
        "Format 'ubl' produces Peppol BIS Billing 3.0 by default (stamped and validated against the Peppol rules, " +
        "so buyer and seller electronic addresses are effectively required); set options.profile to target another " +
        "CIUS instead: 'en16931' (plain EN 16931, no Peppol requirements), 'nlcius' (Netherlands), 'ehf' (Norway), " +
        "'xrechnung' (German B2G in UBL syntax), or 'pint' (Peppol International). The output's CustomizationID " +
        "always matches the rules it was validated against. " +
        "Format 'xrechnung' always targets the version currently in force; options.syntax picks the XML syntax, " +
        "'ubl' (default, what most German receivers expect) or 'cii'. It additionally requires " +
        "buyerReference (the Leitweg-ID), seller.contact (name, phone and email), seller and buyer " +
        "electronicAddress, and paymentDetails. " +
        "Format 'cii' takes options.schema ('d16b', 'zugferd' or 'facturx'). " +
        "options.rules ['br-fr'] also checks the French e-invoicing rules (formats 'facturx', 'cii', 'ubl'). " +
        ExtraRules.FacturXDefaultGuidance + " For 'cii' and 'ubl': " + ExtraRules.AskForFrenchNetworkGuidance + " " +
        "\n\n" +
        "Credit notes are supported: set the document's typeCode to 'CreditNote' (UNTDID 381) and cite the " +
        "credited invoice in precedingInvoiceReferences. For format 'ubl' " +
        "this produces a proper UBL CreditNote document (CreditNote root element and CreditNoteLine items) and " +
        "validates it against the matching credit note rules; the CII-based formats carry the type code in the " +
        "same CrossIndustryInvoice structure. " +
        "To credit a self-billed invoice (typeCode 'SelfBilledInvoice', UNTDID 389), use typeCode " +
        "'SelfBilledCreditNote' (UNTDID 261) the same way. A self-billed prepayment request uses typeCode " +
        "'SelfBilledPrepaymentInvoice' (UNTDID 500); the final self-billed invoice deducts the prepayments " +
        "already received in totals.paidAmount. Peppol BIS accepts none of the self-billed codes (389, 500, 261), " +
        "so for format 'ubl' set options.profile to 'en16931'. " +
        "\n\n" +
        "Fill paymentDetails (IBAN, payment means) whenever the buyer is expected to pay, and use notes, delivery, " +
        "invoicingPeriod, allowances and charges when the source invoice has them. " +
        "\n\n" +
        "On success the tool result contains a short summary plus the generated artefact. " +
        "XML formats include the XML text inline as a second text block (you may quote or explain it). " +
        "PDF formats deliver the file as an embedded resource attachment alongside the summary; " +
        "DO NOT attempt to read or quote the PDF bytes; refer to the file by its name in your response to the user. " +
        "\n\n" +
        "On failure the result has isError=true and a single JSON content block with " +
        "{ success: false, failureCategory, statusCode, errors[], guidance, invoiceData? }. " +
        "If failureCategory is 'Validation', the errors array tells you which fields to fix " +
        "(each entry has 'message', EN 16931 'btCodes', and JSON 'fields' paths), and 'invoiceData' echoes back " +
        "the document the API parsed; correct the named fields on that 'invoiceData' object and call this tool again with it. " +
        "If failureCategory is 'Unauthorized', 'Forbidden', 'Network', or 'Client', do not retry; surface the failure to the user.")]
    public async Task<CallToolResult> CreateInvoiceAsync(
        [Description("Target e-invoicing format. Must be one of: ubl, cii, xrechnung, facturx, zugferd.")]
        InvoiceFormat format,

        [Description("The invoice document. EN 16931 BT-first model: at minimum supply invoiceNumber, currency, seller, buyer, lines, totals and vatBreakdowns.")]
        InvoiceDocument invoice,

        [Description(
            "Optional creation settings: 'language' (every format), 'profile' (UBL CIUS selection, format 'ubl' only), " +
            "'syntax' (XML syntax 'ubl' or 'cii', format 'xrechnung' only), " +
            "'schema' ('d16b', 'zugferd' or 'facturx', format 'cii' only), " +
            "'rules' (extra national rules such as 'br-fr', formats 'facturx'/'cii'/'ubl'), and the hybrid-PDF " +
            "visual settings 'brandColor', 'logo', 'logoUrl', 'pdfUrl', 'includeAdvancedProperties' and " +
            "'footerBrand' (formats 'facturx'/'zugferd' only). Every field is optional.")]
        CreateInvoiceOptions? options,

        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(invoice);

        var refused = RefuseOptions(options, format.ToString().ToLowerInvariant());
        if (refused is not null)
            return refused;

        try
        {
            var result = await _client.CreateInvoiceAsync(format, invoice, options, cancellationToken)
                .ConfigureAwait(false);

            return ToolResults.ForArtifact(
                summary: BuildSuccessSummary(format, result),
                content: result.Content,
                contentType: result.ContentType,
                fileName: result.FileName);
        }
        catch (InvoiceXmlApiException ex)
        {
            return ToolResults.ForFailure(BuildFailurePayload(format, ToolFailure.FromApiException(ex)));
        }
        catch (HttpRequestException ex)
        {
            return ToolResults.ForFailure(BuildFailurePayload(format, ToolFailure.FromNetworkException(ex)));
        }
        catch (TaskCanceledException ex) when (!cancellationToken.IsCancellationRequested)
        {
            // HttpClient timeouts surface as TaskCanceledException with no caller cancellation:
            // treat as a network-class failure rather than letting it propagate as a generic crash.
            return ToolResults.ForFailure(BuildFailurePayload(format, ToolFailure.FromNetworkException(ex)));
        }
    }

    /// <summary>
    /// The create routes bill even a 400, so an unsupported rule set or schema, or a logo the API
    /// would refuse is turned down here rather than spending a credit on the API's own
    /// refusal. Returns <see langword="null"/> when the options are fine.
    /// </summary>
    internal static CallToolResult? RefuseOptions(CreateInvoiceOptions? options, string slug)
    {
        var rulesError = ExtraRules.Unsupported(options?.Rules, slug, "ubl", "cii", "facturx");
        if (rulesError is not null)
            return ArtifactTools.InputError("INPUT-RULES", rulesError, ["options.rules"], slug);

        if (options?.Schema is not null && slug != "cii")
        {
            return ArtifactTools.InputError("INPUT-SCHEMA",
                $"The 'schema' option is not available for format '{slug}'. It is supported for: cii. " +
                "Remove 'schema' or pick format 'cii'.",
                ["options.schema"], slug);
        }

        var logoError = InlineLogo.Refused(options?.Logo, options?.LogoUrl, "options.");
        return logoError is null ? null : ArtifactTools.InputError("INPUT-LOGO", logoError, ["options.logo"], slug);
    }

    private static string BuildSuccessSummary(InvoiceFormat format, CreateInvoiceResult result)
    {
        var formatSlug = format.ToString().ToLowerInvariant();
        var isPdf = !IsTextContentType(result.ContentType);

        return isPdf
            ? $"Created {formatSlug} hybrid PDF ({result.Content.Length:N0} bytes) as {result.FileName}. " +
              "The PDF is delivered as an embedded resource attachment; refer to it by file name and do not attempt to read its bytes."
            : $"Created {formatSlug} XML ({result.Content.Length:N0} bytes) as {result.FileName}.";
    }

    private static ToolFailurePayload BuildFailurePayload(InvoiceFormat format, ToolFailure.Translation t) =>
        new()
        {
            Success = false,
            Summary = t.Summary,
            Format = format.ToString().ToLowerInvariant(),
            FailureCategory = t.Category,
            StatusCode = t.StatusCode,
            Errors = t.Errors,
            Guidance = t.Guidance,
            InvoiceData = t.Problem?.InvoiceData,
        };

    private static bool IsTextContentType(string contentType) =>
        contentType.StartsWith("application/xml", StringComparison.OrdinalIgnoreCase) ||
        contentType.StartsWith("text/", StringComparison.OrdinalIgnoreCase);
}
