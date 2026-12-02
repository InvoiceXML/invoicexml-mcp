using System.Net;
using System.Text;
using InvoiceXml.Mcp.Core.Enums;
using InvoiceXml.Mcp.Core.Services;
using InvoiceXml.Mcp.Core.Tests.TestSupport;
using InvoiceXml.Mcp.Core.Tools;

namespace InvoiceXml.Mcp.Core.Tests.Tools;

public class ValidatePdfInvoiceToolTests
{
    // A minimal *complete* PDF: %PDF header + %%EOF trailer. Passes the completeness check.
    private static readonly byte[] SamplePdf = Encoding.ASCII.GetBytes("%PDF-1.7\n%%EOF");

    private static ValidatePdfInvoiceTool Build(
        CapturingInvoiceXmlClient? client = null,
        IRemoteFileFetcher? fetcher = null)
        => new(
            client ?? new CapturingInvoiceXmlClient(),
            fetcher ?? new FakeRemoteFileFetcher(SamplePdf));

    [Fact]
    public async Task Base64Mode_ForwardsBytesToClient()
    {
        var client = new CapturingInvoiceXmlClient();
        var tool = Build(client);

        await tool.ValidatePdfAsync(
            PdfInvoiceFormat.FacturX, CancellationToken.None,
            pdfBase64: Convert.ToBase64String(SamplePdf));

        Assert.Equal(PdfInvoiceFormat.FacturX, client.LastPdfFormat);
        Assert.Equal(SamplePdf, client.LastPdfBytes);
    }

    [Fact]
    public async Task InvalidBase64_ReturnsStructuredFailureNotException()
    {
        var tool = Build();

        var result = await tool.ValidatePdfAsync(
            PdfInvoiceFormat.Zugferd, CancellationToken.None,
            pdfBase64: "not-base64-!@#$");

        Assert.False(result.Valid);
        Assert.Contains(result.Errors!, e => e.Rule == "INPUT-BASE64");
    }

    [Fact]
    public async Task UrlMode_FetchesAndForwardsBytes()
    {
        var client = new CapturingInvoiceXmlClient();
        var fetcher = new FakeRemoteFileFetcher(SamplePdf);
        var tool = Build(client, fetcher);

        await tool.ValidatePdfAsync(
            PdfInvoiceFormat.FacturX, CancellationToken.None,
            pdfUrl: "https://example.com/invoice.pdf");

        Assert.Equal("https://example.com/invoice.pdf", fetcher.LastUrl);
        Assert.Equal(SamplePdf, client.LastPdfBytes);
    }

    [Fact]
    public async Task UrlMode_FetchFailure_ReturnsInputUrlError()
    {
        var fetcher = new FakeRemoteFileFetcher(
            new FileFetchException(FileFetchError.BlockedHost, "blocked"));
        var tool = Build(fetcher: fetcher);

        var result = await tool.ValidatePdfAsync(
            PdfInvoiceFormat.FacturX, CancellationToken.None,
            pdfUrl: "https://169.254.169.254/x.pdf");

        Assert.False(result.Valid);
        Assert.Contains(result.Errors!, e => e.Rule == "INPUT-URL");
    }

    [Fact]
    public async Task NoInput_ReturnsInputRequired()
    {
        var tool = Build();

        var result = await tool.ValidatePdfAsync(PdfInvoiceFormat.FacturX, CancellationToken.None);

        Assert.False(result.Valid);
        Assert.Contains(result.Errors!, e => e.Rule == "INPUT-REQUIRED");
    }

    [Fact]
    public async Task MultipleInputs_ReturnsInputExclusive()
    {
        var tool = Build();

        var result = await tool.ValidatePdfAsync(
            PdfInvoiceFormat.FacturX, CancellationToken.None,
            pdfBase64: Convert.ToBase64String(SamplePdf),
            pdfUrl: "https://example.com/invoice.pdf");

        Assert.False(result.Valid);
        Assert.Contains(result.Errors!, e => e.Rule == "INPUT-EXCLUSIVE");
    }

    [Fact]
    public async Task IncompletePdf_RejectedBeforeApiCall()
    {
        // %PDF header but no %%EOF: the fabricated/truncated case from the ChatGPT bug.
        var incomplete = Encoding.ASCII.GetBytes("%PDF-1.7\n1 0 obj <<>> endobj");
        var client = new CapturingInvoiceXmlClient();
        var tool = Build(client);

        var result = await tool.ValidatePdfAsync(
            PdfInvoiceFormat.FacturX, CancellationToken.None,
            pdfBase64: Convert.ToBase64String(incomplete));

        Assert.False(result.Valid);
        Assert.Contains(result.Errors!, e => e.Rule == "INPUT-INCOMPLETE-PDF");
        // Critically: the API client must NOT have been called (no credit spent).
        Assert.Null(client.LastPdfBytes);
    }

    [Fact]
    public async Task NonPdfBytes_PassThroughToClient()
    {
        // Doesn't start with %PDF → the PDF completeness check is skipped; the API decides.
        var notPdf = Encoding.UTF8.GetBytes("<?xml version=\"1.0\"?><Invoice/>");
        var client = new CapturingInvoiceXmlClient();
        var tool = Build(client, new FakeRemoteFileFetcher(notPdf));

        await tool.ValidatePdfAsync(
            PdfInvoiceFormat.FacturX, CancellationToken.None,
            pdfBase64: Convert.ToBase64String(notPdf));

        Assert.Equal(notPdf, client.LastPdfBytes);
    }

    [Fact]
    public async Task ApiUnauthorized_SynthesizesFailureResultNotException()
    {
        var client = new ThrowingValidationClient(
            new InvoiceXmlApiException(HttpStatusCode.Unauthorized, """{"detail":"bad key"}"""));
        var tool = new ValidatePdfInvoiceTool(client, new FakeRemoteFileFetcher(SamplePdf));

        var result = await tool.ValidatePdfAsync(
            PdfInvoiceFormat.FacturX, CancellationToken.None,
            pdfBase64: Convert.ToBase64String(SamplePdf));

        Assert.False(result.Valid);
        Assert.NotNull(result.Errors);
    }

    private sealed class ThrowingValidationClient(Exception ex) : Interfaces.IInvoiceXmlClient
    {
        public Task<Models.CreateInvoiceResult> CreateInvoiceAsync(
            InvoiceFormat format, Models.InvoiceDocument invoice, Models.CreateInvoiceOptions? options, CancellationToken ct = default)
            => throw new NotImplementedException();

        public Task<Models.DocumentArtifact> CreateOrderAsync(
            OrderFormat format, Models.InvoiceDocument order, Models.CreateOrderOptions? options, CancellationToken ct = default)
            => throw new NotImplementedException();

        public Task<Models.ValidationResult> ValidateOrderAsync(
            byte[] content, string contentType, string fileName, ValidationLanguage? validationLanguage, CancellationToken ct = default)
            => throw new NotImplementedException();

        public Task<Models.AccountInfo> GetAccountAsync(CancellationToken ct = default)
            => throw new NotImplementedException();

        public Task<Models.ValidationResult> ValidateXmlAsync(
            XmlInvoiceFormat format, string xml, IReadOnlyList<ExtraRuleset>? rules, ValidationLanguage? validationLanguage, CancellationToken ct = default)
            => Task.FromException<Models.ValidationResult>(ex);

        public Task<Models.ValidationResult> ValidatePdfAsync(
            PdfInvoiceFormat format, byte[] pdf, IReadOnlyList<ExtraRuleset>? rules, ValidationLanguage? validationLanguage, CancellationToken ct = default)
            => Task.FromException<Models.ValidationResult>(ex);

        public Task<Models.ValidationReportPdfResult> ValidationReportPdfAsync(
            ValidationReportFormat format, byte[] content, string contentType, string fileName, IReadOnlyList<ExtraRuleset>? rules, FooterBrand? footerBrand, ValidationLanguage? validationLanguage, CancellationToken ct = default)
            => Task.FromException<Models.ValidationReportPdfResult>(ex);

        public Task<Models.DocumentArtifact> RenderToPdfAsync(
            XmlInvoiceFormat format, string xml, PdfLanguage language, string? logoUrl, string? logo, FooterBrand? footerBrand, CancellationToken ct = default)
            => throw new NotImplementedException();

        public Task<Models.DocumentArtifact> ExtractAsync(
            ExtractTarget target, byte[] content, string contentType, string fileName, CancellationToken ct = default)
            => throw new NotImplementedException();

        public Task<Models.ExtractMetaResult> ExtractMetaAsync(
            byte[] content, string contentType, string fileName, CancellationToken ct = default)
            => throw new NotImplementedException();

        public Task<Models.DocumentArtifact> EmbedAsync(
            PdfInvoiceFormat format, byte[] pdf, string ciiXml, IReadOnlyList<ExtraRuleset>? rules, ValidationLanguage? validationLanguage, CancellationToken ct = default)
            => throw new NotImplementedException();

        public Task<Models.DocumentArtifact> ConvertAsync(
            InvoiceFormat source, InvoiceFormat target, byte[] content, string contentType, string fileName, PdfLanguage? language, FooterBrand? footerBrand, ValidationLanguage? validationLanguage, CancellationToken ct = default)
            => throw new NotImplementedException();

        public Task<Models.DocumentArtifact> TransformAsync(
            InvoiceFormat target, byte[] pdf, PdfLanguage? language, bool preserveOriginalPdf, bool includeAdvancedProperties, string? buyerReference, ValidationLanguage? validationLanguage, CancellationToken ct = default)
            => throw new NotImplementedException();

        public Task<Models.EmailSendResult> EmailInvoiceAsync(
            InvoiceFormat format, Models.InvoiceDocument invoice, Models.CreateInvoiceOptions? options, Models.EmailMessage email, CancellationToken ct = default)
            => throw new NotImplementedException();

        public Task<Models.EmailSendResult> EmailEmbeddedAsync(
            PdfInvoiceFormat format, byte[] pdf, string ciiXml, Models.EmailMessage email, IReadOnlyList<ExtraRuleset>? rules, ValidationLanguage? validationLanguage, CancellationToken ct = default)
            => throw new NotImplementedException();
    }
}
