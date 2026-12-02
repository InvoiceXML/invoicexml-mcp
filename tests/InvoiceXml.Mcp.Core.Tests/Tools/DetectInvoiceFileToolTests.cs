using System.Net;
using System.Text;
using System.Text.Json;
using InvoiceXml.Mcp.Core.Models;
using InvoiceXml.Mcp.Core.Services;
using InvoiceXml.Mcp.Core.Tests.TestSupport;
using InvoiceXml.Mcp.Core.Tools;
using ModelContextProtocol.Protocol;
using ModelContextProtocol.Server;

namespace InvoiceXml.Mcp.Core.Tests.Tools;

public class DetectInvoiceFileToolTests
{
    private static readonly byte[] SamplePdf = Encoding.ASCII.GetBytes("%PDF-1.7\n%%EOF");

    private static DetectInvoiceFileTool Build(CapturingInvoiceXmlClient client, IRemoteFileFetcher? fetcher = null)
        => new(client, fetcher ?? new FakeRemoteFileFetcher(SamplePdf));

    private static ExtractMetaResult Hybrid(bool hasAttachments = false) => new()
    {
        Type = "hybrid-pdf",
        IsEInvoice = true,
        Syntax = "cii",
        Profile = "en16931",
        CustomizationId = "urn:cen.eu:en16931:2017",
        ValidateWith = "/v1/validate/zugferd",
        HasAttachments = hasAttachments,
    };

    [Fact]
    public async Task HybridPdf_SummaryPointsToValidatePdfInvoice_AndReturnsJson()
    {
        var client = new CapturingInvoiceXmlClient { Meta = Hybrid(hasAttachments: true) };

        var result = await Build(client).DetectInvoiceFileAsync(
            CancellationToken.None, pdfBase64: Convert.ToBase64String(SamplePdf));

        Assert.False(result.IsError ?? false);
        Assert.Equal(SamplePdf, client.LastExtractContent);
        var summary = Assert.IsType<TextContentBlock>(result.Content[0]).Text;
        Assert.Contains("hybrid PDF", summary);
        Assert.Contains("profile 'en16931'", summary);
        Assert.Contains("validate_pdf_invoice using format 'zugferd'", summary);
        Assert.Contains("extract_invoice with target 'attachments'", summary);

        using var json = JsonDocument.Parse(Assert.IsType<TextContentBlock>(result.Content[1]).Text);
        Assert.Equal("hybrid-pdf", json.RootElement.GetProperty("type").GetString());
        Assert.True(json.RootElement.GetProperty("isEInvoice").GetBoolean());
        Assert.Equal("/v1/validate/zugferd", json.RootElement.GetProperty("validateWith").GetString());
        Assert.True(json.RootElement.GetProperty("hasAttachments").GetBoolean());
    }

    [Theory]
    [InlineData("/v1/validate/xrechnung", "validate_xml_invoice using format 'xrechnung'")]
    [InlineData("/v1/validate/cii", "validate_xml_invoice using format 'cii'")]
    [InlineData("/v1/validate/ubl", "validate_xml_invoice using format 'ubl'")]
    public async Task XmlInvoice_SummaryPointsToValidateXmlInvoice(string validateWith, string expected)
    {
        var client = new CapturingInvoiceXmlClient
        {
            Meta = new ExtractMetaResult { Type = "xml", IsEInvoice = true, Syntax = "ubl", ValidateWith = validateWith },
        };

        var result = await Build(client).DetectInvoiceFileAsync(CancellationToken.None, xml: "<Invoice/>");

        Assert.Equal("application/xml", client.LastExtractContentType);
        Assert.Equal("<Invoice/>", Encoding.UTF8.GetString(client.LastExtractContent!));
        Assert.Contains(expected, Assert.IsType<TextContentBlock>(result.Content[0]).Text);
    }

    [Theory]
    [InlineData("pdf", "PDF without an embedded invoice XML")]
    [InlineData("other", "neither a PDF nor an e-invoice XML")]
    public async Task NotAnEInvoice_IsASuccessThatSaysThereIsNothingToValidate(string type, string expected)
    {
        var client = new CapturingInvoiceXmlClient { Meta = new ExtractMetaResult { Type = type } };

        var result = await Build(client).DetectInvoiceFileAsync(
            CancellationToken.None, pdfUrl: "https://example.com/scan.png");

        Assert.False(result.IsError ?? false);
        var summary = Assert.IsType<TextContentBlock>(result.Content[0]).Text;
        Assert.Contains(expected, summary);
        Assert.Contains("nothing to validate", summary);
        Assert.DoesNotContain("validate_", summary);
    }

    [Fact]
    public async Task UrlMode_FetchesAndForwardsAnyFile()
    {
        var png = new byte[] { 0x89, 0x50, 0x4E, 0x47 };
        var fetcher = new FakeRemoteFileFetcher(png);
        var client = new CapturingInvoiceXmlClient();

        await Build(client, fetcher).DetectInvoiceFileAsync(CancellationToken.None, pdfUrl: "https://example.com/scan.png");

        Assert.Equal("https://example.com/scan.png", fetcher.LastUrl);
        Assert.Equal(png, client.LastExtractContent);
    }

    [Fact]
    public async Task NoInput_ReturnsInputRequired_WithoutCallingTheApi()
    {
        var client = new CapturingInvoiceXmlClient();

        var result = await Build(client).DetectInvoiceFileAsync(CancellationToken.None);

        Assert.True(result.IsError);
        Assert.Contains("INPUT-REQUIRED", Assert.IsType<TextContentBlock>(Assert.Single(result.Content)).Text);
        Assert.Null(client.LastExtractContent);
    }

    [Fact]
    public async Task TwoInputs_ReturnsInputExclusive()
    {
        var result = await Build(new CapturingInvoiceXmlClient()).DetectInvoiceFileAsync(
            CancellationToken.None, pdfUrl: "https://example.com/a.pdf", xml: "<Invoice/>");

        Assert.True(result.IsError);
        Assert.Contains("INPUT-EXCLUSIVE", Assert.IsType<TextContentBlock>(Assert.Single(result.Content)).Text);
    }

    [Fact]
    public async Task UnreadablePdf_ReturnsStructuredFailure()
    {
        var client = new CapturingInvoiceXmlClient
        {
            MetaFailure = new InvoiceXmlApiException(HttpStatusCode.BadRequest,
                """{"errorCode":4007,"detail":"The PDF could not be opened."}"""),
        };

        var result = await Build(client).DetectInvoiceFileAsync(
            CancellationToken.None, pdfBase64: Convert.ToBase64String(SamplePdf));

        Assert.True(result.IsError);
        var block = Assert.IsType<TextContentBlock>(Assert.Single(result.Content));
        Assert.Contains("\"success\":false", block.Text);
        Assert.Contains("failureCategory", block.Text);
    }

    [Fact]
    public void Tool_IsReadOnly_AndExplainsSortingAndValidateWith()
    {
        var method = typeof(DetectInvoiceFileTool).GetMethod(nameof(DetectInvoiceFileTool.DetectInvoiceFileAsync))!;
        var tool = McpServerTool.Create(method, typeof(DetectInvoiceFileTool)).ProtocolTool;

        Assert.Equal("detect_invoice_file", tool.Name);
        Assert.True(tool.Annotations?.ReadOnlyHint);
        Assert.NotEqual(true, tool.Annotations?.DestructiveHint);
        Assert.Contains("before validating", tool.Description);
        Assert.Contains("Every readable file gets an answer, e-invoice or not", tool.Description);
        Assert.Contains("no AI is involved", tool.Description);
        Assert.Contains(DetectInvoiceFileTool.ValidateWithGuidance, tool.Description);
    }
}
