using System.Net;
using System.Text.Json;
using InvoiceXml.Mcp.Core.Enums;
using InvoiceXml.Mcp.Core.Models;
using InvoiceXml.Mcp.Core.Services;
using InvoiceXml.Mcp.Core.Tests.TestSupport;

namespace InvoiceXml.Mcp.Core.Tests;

public class HttpInvoiceXmlClientTests
{
    private static HttpClient BuildClient(StubHttpMessageHandler handler) =>
        new(handler) { BaseAddress = new Uri("https://api.invoicexml.test") };

    [Fact]
    public async Task CreateInvoiceAsync_PostsJsonToFormatSlugRoute()
    {
        var responsePayload = "<Invoice xmlns=\"urn:oasis:names:specification:ubl:schema:xsd:Invoice-2\" />"u8.ToArray();
        var handler = new StubHttpMessageHandler(StubHttpMessageHandler.Binary(
            HttpStatusCode.OK, responsePayload, "application/xml", "invoice-42-ubl.xml"));
        var client = new HttpInvoiceXmlClient(BuildClient(handler));

        var result = await client.CreateInvoiceAsync(
            InvoiceFormat.Ubl,
            new InvoiceDocument { InvoiceNumber = "42", Currency = "EUR" },
            options: null,
            CancellationToken.None);

        Assert.NotNull(handler.LastRequest);
        Assert.Equal(HttpMethod.Post, handler.LastRequest!.Method);
        Assert.Equal("/v1/create/ubl", handler.LastRequest.RequestUri!.AbsolutePath);
        Assert.Equal("application/json", handler.LastRequest.Content!.Headers.ContentType!.MediaType);
        Assert.Contains("\"invoiceNumber\":\"42\"", handler.LastRequestBody);

        Assert.Equal(responsePayload, result.Content);
        Assert.Equal("application/xml", result.ContentType);
        Assert.Equal("invoice-42-ubl.xml", result.FileName);
    }

    [Fact]
    public async Task CreateInvoiceAsync_SendsBaseRouteForFacturX()
    {
        var pdf = new byte[] { 0x25, 0x50, 0x44, 0x46 }; // "%PDF"
        var handler = new StubHttpMessageHandler(StubHttpMessageHandler.Binary(
            HttpStatusCode.OK, pdf, "application/pdf", "invoice-factur-x.pdf"));
        var client = new HttpInvoiceXmlClient(BuildClient(handler));

        var result = await client.CreateInvoiceAsync(
            InvoiceFormat.FacturX,
            new InvoiceDocument { InvoiceNumber = "1", Currency = "EUR" },
            new CreateInvoiceOptions { Language = PdfLanguage.DE, BrandColor = "#1F4E79" },
            CancellationToken.None);

        Assert.Equal("/v1/create/facturx", handler.LastRequest!.RequestUri!.AbsolutePath);
        Assert.Contains("\"language\":\"DE\"", handler.LastRequestBody);
        Assert.Equal("application/pdf", result.ContentType);
        Assert.Equal(pdf, result.Content);
    }

    [Fact]
    public async Task ValidateXmlAsync_PostsMultipartToValidateRoute()
    {
        var json = """{"valid":true,"detail":"ok","data":{"schemaValid":true,"schematronValid":true,"conformanceLevel":"UBL 2.1"},"errors":[],"warnings":[]}""";
        var handler = new StubHttpMessageHandler(StubHttpMessageHandler.Json(HttpStatusCode.OK, json));
        var client = new HttpInvoiceXmlClient(BuildClient(handler));

        var result = await client.ValidateXmlAsync(
            XmlInvoiceFormat.XRechnung,
            "<Invoice/>",
            rules: null,
            cancellationToken: CancellationToken.None);

        Assert.Equal("/v1/validate/xrechnung", handler.LastRequest!.RequestUri!.AbsolutePath);
        Assert.StartsWith("multipart/form-data", handler.LastRequest.Content!.Headers.ContentType!.MediaType);
        Assert.True(result.Valid);
        Assert.Equal("UBL 2.1", result.Data?.ConformanceLevel);
    }

    [Fact]
    public async Task CreateInvoiceAsync_SerializesProfileSyntaxAndRulesOptions()
    {
        var responsePayload = "<Invoice xmlns=\"urn:oasis:names:specification:ubl:schema:xsd:Invoice-2\" />"u8.ToArray();
        var handler = new StubHttpMessageHandler(StubHttpMessageHandler.Binary(
            HttpStatusCode.OK, responsePayload, "application/xml", "invoice-7-ubl.xml"));
        var client = new HttpInvoiceXmlClient(BuildClient(handler));

        await client.CreateInvoiceAsync(
            InvoiceFormat.Ubl,
            new InvoiceDocument { InvoiceNumber = "7", Currency = "EUR" },
            new CreateInvoiceOptions { Profile = "nlcius", Syntax = "cii", Rules = [ExtraRuleset.BrFr] },
            CancellationToken.None);

        Assert.Contains("\"profile\":\"nlcius\"", handler.LastRequestBody);
        Assert.Contains("\"syntax\":\"cii\"", handler.LastRequestBody);
        Assert.Contains("\"rules\":[\"br-fr\"]", handler.LastRequestBody);
    }

    [Fact]
    public async Task CreateInvoiceAsync_SendsTheCiiSchemaAsItsLowerCaseWireValue()
    {
        var responsePayload = "<rsm:CrossIndustryInvoice xmlns:rsm=\"urn:un:unece:uncefact:data:standard:CrossIndustryInvoice:100\" />"u8.ToArray();
        var handler = new StubHttpMessageHandler(StubHttpMessageHandler.Binary(
            HttpStatusCode.OK, responsePayload, "application/xml", "invoice-cii-7.xml"));
        var client = new HttpInvoiceXmlClient(BuildClient(handler));

        await client.CreateInvoiceAsync(
            InvoiceFormat.Cii,
            new InvoiceDocument { InvoiceNumber = "7", Currency = "EUR" },
            new CreateInvoiceOptions { Schema = CiiSchema.FacturX },
            CancellationToken.None);

        Assert.Equal("/v1/create/cii", handler.LastRequest!.RequestUri!.AbsolutePath);
        Assert.Contains("\"schema\":\"facturx\"", handler.LastRequestBody);
    }

    [Theory]
    [InlineData(InvoiceTypeCode.SelfBilledCreditNote, "SelfBilledCreditNote")]
    [InlineData(InvoiceTypeCode.SelfBilledPrepaymentInvoice, "SelfBilledPrepaymentInvoice")]
    public async Task CreateInvoiceAsync_SendsSelfBilledTypeCodesByName(InvoiceTypeCode typeCode, string wireName)
    {
        var pdf = new byte[] { 0x25, 0x50, 0x44, 0x46 }; // "%PDF"
        var handler = new StubHttpMessageHandler(StubHttpMessageHandler.Binary(
            HttpStatusCode.OK, pdf, "application/pdf", "invoice-zugferd.pdf"));
        var client = new HttpInvoiceXmlClient(BuildClient(handler));

        await client.CreateInvoiceAsync(
            InvoiceFormat.Zugferd,
            new InvoiceDocument { InvoiceNumber = "GS-7", Currency = "EUR", TypeCode = typeCode },
            options: null,
            CancellationToken.None);

        Assert.Contains($"\"typeCode\":\"{wireName}\"", handler.LastRequestBody);
    }

    [Fact]
    public async Task CreateInvoiceAsync_SerializesLogoUrlAndFooterBrandOptions()
    {
        var pdf = new byte[] { 0x25, 0x50, 0x44, 0x46 };
        var handler = new StubHttpMessageHandler(StubHttpMessageHandler.Binary(
            HttpStatusCode.OK, pdf, "application/pdf", "invoice-facturx.pdf"));
        var client = new HttpInvoiceXmlClient(BuildClient(handler));

        await client.CreateInvoiceAsync(
            InvoiceFormat.FacturX,
            new InvoiceDocument { InvoiceNumber = "10", Currency = "EUR" },
            new CreateInvoiceOptions { LogoUrl = "https://example.test/logo.png", FooterBrand = FooterBrand.None },
            CancellationToken.None);

        Assert.Contains("\"logoUrl\":\"https://example.test/logo.png\"", handler.LastRequestBody);
        Assert.Contains("\"footerBrand\":\"none\"", handler.LastRequestBody);
    }

    [Fact]
    public async Task CreateInvoiceAsync_SerializesLogoOptionAsBase64Text()
    {
        var handler = new StubHttpMessageHandler(StubHttpMessageHandler.Binary(
            HttpStatusCode.OK, [0x25, 0x50, 0x44, 0x46], "application/pdf", "invoice-facturx.pdf"));
        var client = new HttpInvoiceXmlClient(BuildClient(handler));
        var logo = Convert.ToBase64String([0x89, 0x50, 0x4E, 0x47]);

        await client.CreateInvoiceAsync(
            InvoiceFormat.FacturX,
            new InvoiceDocument { InvoiceNumber = "10", Currency = "EUR" },
            new CreateInvoiceOptions { Logo = logo },
            CancellationToken.None);

        Assert.Contains($"\"logo\":\"{logo}\"", handler.LastRequestBody);
        Assert.DoesNotContain("\"logoUrl\"", handler.LastRequestBody);
    }

    [Fact]
    public async Task CreateInvoiceAsync_SerializesExpandedModelWithApiWireNames()
    {
        var responsePayload = "<Invoice xmlns=\"urn:oasis:names:specification:ubl:schema:xsd:Invoice-2\" />"u8.ToArray();
        var handler = new StubHttpMessageHandler(StubHttpMessageHandler.Binary(
            HttpStatusCode.OK, responsePayload, "application/xml", "invoice-11-xrechnung.xml"));
        var client = new HttpInvoiceXmlClient(BuildClient(handler));

        var invoice = new InvoiceDocument
        {
            InvoiceNumber = "11",
            Currency = "EUR",
            ContractReference = "CT-26525",
            Notes = [new InvoiceNote { Note = "Recovery costs apply.", SubjectCode = "PMT" }],
            PrecedingInvoiceReferences = [new PrecedingInvoiceReference { Reference = "INV-1", IssueDate = new DateOnly(2026, 9, 1) }],
            Seller = new SellerParty
            {
                Name = "Seller GmbH",
                Contact = new PartyContact { Name = "Jo", Phone = "+49 30 1", Email = "jo@seller.test" },
                ElectronicAddress = new SchemeIdentifier { Identifier = "DE123456789", SchemeId = "9930" },
                LegalRegistration = new SchemeIdentifier { Identifier = "HRB 1" },
                TaxRegistrationIdentifier = "12/345/67890",
            },
            Buyer = new BuyerParty { Name = "Buyer AG", Identifiers = [new SchemeIdentifier { Identifier = "4000001000005", SchemeId = "0088" }] },
            Delivery = new DeliveryInformation { ActualDeliveryDate = new DateOnly(2026, 9, 30), DeliveryAddress = new DeliveryAddress { Country = "DE" } },
            InvoicingPeriod = new Period { StartDate = new DateOnly(2026, 9, 1), EndDate = new DateOnly(2026, 9, 30) },
            PaymentDetails = new PaymentDetails { PaymentMeansCode = "58", PaymentAccounts = [new PaymentAccount { PaymentAccountIdentifier = "DE02120300000000202051", Bic = "BYLADEM1001" }, new PaymentAccount { PaymentAccountIdentifier = "AT611904300234573201" }], PaymentTerms = "Net 30" },
            Allowances = [new DocumentAllowanceCharge { Amount = 5m, VatCategoryCode = VatCategoryCode.S, VatRate = 19m, Reason = "Discount" }],
            Charges = [new DocumentAllowanceCharge { Amount = 2m, VatCategoryCode = VatCategoryCode.S, VatRate = 19m, ReasonCode = "FC" }],
            SupportingDocuments = [new SupportingDocument { Reference = "TS-1", ExternalUri = "https://example.test/ts.pdf" }],
            Lines =
            [
                new InvoiceLine
                {
                    LineId = "1",
                    Quantity = 1m,
                    LinePeriod = new Period { StartDate = new DateOnly(2026, 9, 1) },
                    Allowances = [new LineAllowanceCharge { Amount = 1m, Reason = "Line discount" }],
                    Item = new ItemInformation
                    {
                        Name = "Consulting",
                        StandardIdentifier = new SchemeIdentifier { Identifier = "4012345678901", SchemeId = "0160" },
                        Classifications = [new ItemClassification { Identifier = "72000000", SchemeId = "STI" }],
                        Attributes = [new ItemProperty { Name = "Level", Value = "Senior" }],
                    },
                },
            ],
            Totals = new DocumentTotals { PaidAmount = 10m, RoundingAmount = 0.01m },
        };

        await client.CreateInvoiceAsync(InvoiceFormat.XRechnung, invoice, options: null, CancellationToken.None);

        using var body = JsonDocument.Parse(handler.LastRequestBody!);
        var doc = body.RootElement.GetProperty("invoice");

        // Every path below is the API InvoiceDocument's camelCase wire name.
        Assert.Equal("CT-26525", doc.GetProperty("contractReference").GetString());
        Assert.Equal("PMT", doc.GetProperty("notes")[0].GetProperty("subjectCode").GetString());
        Assert.Equal("Recovery costs apply.", doc.GetProperty("notes")[0].GetProperty("note").GetString());
        Assert.Equal("2026-09-01", doc.GetProperty("precedingInvoiceReferences")[0].GetProperty("issueDate").GetString());
        var seller = doc.GetProperty("seller");
        Assert.Equal("jo@seller.test", seller.GetProperty("contact").GetProperty("email").GetString());
        Assert.Equal("9930", seller.GetProperty("electronicAddress").GetProperty("schemeId").GetString());
        Assert.Equal("HRB 1", seller.GetProperty("legalRegistration").GetProperty("identifier").GetString());
        Assert.Equal("12/345/67890", seller.GetProperty("taxRegistrationIdentifier").GetString());
        Assert.Equal("0088", doc.GetProperty("buyer").GetProperty("identifiers")[0].GetProperty("schemeId").GetString());
        Assert.Equal("DE", doc.GetProperty("delivery").GetProperty("deliveryAddress").GetProperty("country").GetString());
        Assert.Equal("2026-09-30", doc.GetProperty("delivery").GetProperty("actualDeliveryDate").GetString());
        Assert.Equal("2026-09-30", doc.GetProperty("invoicingPeriod").GetProperty("endDate").GetString());
        var payment = doc.GetProperty("paymentDetails");
        Assert.Equal("58", payment.GetProperty("paymentMeansCode").GetString());
        var accounts = payment.GetProperty("paymentAccounts");
        Assert.Equal(2, accounts.GetArrayLength());
        Assert.Equal("DE02120300000000202051", accounts[0].GetProperty("paymentAccountIdentifier").GetString());
        Assert.Equal("BYLADEM1001", accounts[0].GetProperty("bic").GetString());
        Assert.Equal("AT611904300234573201", accounts[1].GetProperty("paymentAccountIdentifier").GetString());
        Assert.False(payment.TryGetProperty("paymentAccountIdentifier", out _));
        Assert.Equal("Net 30", payment.GetProperty("paymentTerms").GetString());
        Assert.Equal(5m, doc.GetProperty("allowances")[0].GetProperty("amount").GetDecimal());
        Assert.Equal(19m, doc.GetProperty("allowances")[0].GetProperty("vatRate").GetDecimal());
        Assert.True(doc.GetProperty("allowances")[0].TryGetProperty("vatCategoryCode", out _));
        Assert.Equal("FC", doc.GetProperty("charges")[0].GetProperty("reasonCode").GetString());
        Assert.Equal("https://example.test/ts.pdf", doc.GetProperty("supportingDocuments")[0].GetProperty("externalUri").GetString());
        var line = doc.GetProperty("lines")[0];
        Assert.Equal("2026-09-01", line.GetProperty("linePeriod").GetProperty("startDate").GetString());
        Assert.Equal(1m, line.GetProperty("allowances")[0].GetProperty("amount").GetDecimal());
        var item = line.GetProperty("item");
        Assert.Equal("0160", item.GetProperty("standardIdentifier").GetProperty("schemeId").GetString());
        Assert.Equal("STI", item.GetProperty("classifications")[0].GetProperty("schemeId").GetString());
        Assert.Equal("Senior", item.GetProperty("attributes")[0].GetProperty("value").GetString());
        Assert.Equal(10m, doc.GetProperty("totals").GetProperty("paidAmount").GetDecimal());
        Assert.Equal(0.01m, doc.GetProperty("totals").GetProperty("roundingAmount").GetDecimal());
    }

    [Fact]
    public async Task CreateInvoiceAsync_SerializesIncludeAdvancedPropertiesOption()
    {
        var pdf = new byte[] { 0x25, 0x50, 0x44, 0x46 };
        var handler = new StubHttpMessageHandler(StubHttpMessageHandler.Binary(
            HttpStatusCode.OK, pdf, "application/pdf", "invoice-facturx.pdf"));
        var client = new HttpInvoiceXmlClient(BuildClient(handler));

        await client.CreateInvoiceAsync(
            InvoiceFormat.FacturX,
            new InvoiceDocument { InvoiceNumber = "9", Currency = "EUR" },
            new CreateInvoiceOptions { IncludeAdvancedProperties = true },
            CancellationToken.None);

        Assert.Contains("\"includeAdvancedProperties\":true", handler.LastRequestBody);
    }

    [Fact]
    public async Task CreateInvoiceAsync_SerializesQrCodeValidationLanguageAndDespatchAdvice()
    {
        var pdf = new byte[] { 0x25, 0x50, 0x44, 0x46 };
        var handler = new StubHttpMessageHandler(StubHttpMessageHandler.Binary(
            HttpStatusCode.OK, pdf, "application/pdf", "invoice-zugferd.pdf"));
        var client = new HttpInvoiceXmlClient(BuildClient(handler));

        await client.CreateInvoiceAsync(
            InvoiceFormat.Zugferd,
            new InvoiceDocument { InvoiceNumber = "9", Currency = "EUR", DespatchAdviceReference = "DN-2026-0871" },
            new CreateInvoiceOptions { IncludeQrCode = true, ValidationLanguage = ValidationLanguage.DE },
            CancellationToken.None);

        Assert.Contains("\"includeQrCode\":true", handler.LastRequestBody);
        Assert.Contains("\"validationLanguage\":\"de\"", handler.LastRequestBody);
        Assert.Contains("\"despatchAdviceReference\":\"DN-2026-0871\"", handler.LastRequestBody);
    }

    [Fact]
    public async Task CreateOrderAsync_SerializesValidationLanguage()
    {
        var handler = new StubHttpMessageHandler(StubHttpMessageHandler.Binary(
            HttpStatusCode.OK, "<x/>"u8.ToArray(), "application/xml", "order-cio.xml"));
        var client = new HttpInvoiceXmlClient(BuildClient(handler));

        await client.CreateOrderAsync(
            OrderFormat.Cio,
            new InvoiceDocument { InvoiceNumber = "PO-1", Currency = "EUR" },
            new CreateOrderOptions { ValidationLanguage = ValidationLanguage.FR },
            CancellationToken.None);

        Assert.Contains("\"validationLanguage\":\"fr\"", handler.LastRequestBody);
    }

    [Fact]
    public async Task ValidateXmlAsync_SendsValidationLanguageOnlyWhenSet()
    {
        var german = new StubHttpMessageHandler(StubHttpMessageHandler.Json(HttpStatusCode.OK, """{"valid":true}"""));
        await new HttpInvoiceXmlClient(BuildClient(german)).ValidateXmlAsync(
            XmlInvoiceFormat.Ubl, "<x/>", rules: null, ValidationLanguage.DE, CancellationToken.None);
        Assert.Contains("name=validationLanguage", german.LastRequestBody);
        Assert.Contains("\r\nde\r\n", german.LastRequestBody);

        var unset = new StubHttpMessageHandler(StubHttpMessageHandler.Json(HttpStatusCode.OK, """{"valid":true}"""));
        await new HttpInvoiceXmlClient(BuildClient(unset)).ValidateXmlAsync(
            XmlInvoiceFormat.Ubl, "<x/>", rules: null, cancellationToken: CancellationToken.None);
        Assert.DoesNotContain("validationLanguage", unset.LastRequestBody);
    }

    [Fact]
    public async Task ValidationReportPdfAsync_SendsValidationLanguage()
    {
        var handler = new StubHttpMessageHandler(StubHttpMessageHandler.Binary(
            HttpStatusCode.OK, [0x25, 0x50, 0x44, 0x46], "application/pdf", "validation-report-cii.pdf"));
        var client = new HttpInvoiceXmlClient(BuildClient(handler));

        await client.ValidationReportPdfAsync(
            ValidationReportFormat.Cii, "<x/>"u8.ToArray(), "application/xml", "invoice.xml",
            rules: null, footerBrand: null, ValidationLanguage.FR, CancellationToken.None);

        Assert.Contains("name=validationLanguage", handler.LastRequestBody);
        Assert.Contains("\r\nfr\r\n", handler.LastRequestBody);
    }

    [Fact]
    public async Task CreateInvoiceAsync_OmitsUnsetOptionsFromTheWire()
    {
        var responsePayload = "<Invoice xmlns=\"urn:oasis:names:specification:ubl:schema:xsd:Invoice-2\" />"u8.ToArray();
        var handler = new StubHttpMessageHandler(StubHttpMessageHandler.Binary(
            HttpStatusCode.OK, responsePayload, "application/xml", "invoice-8-ubl.xml"));
        var client = new HttpInvoiceXmlClient(BuildClient(handler));

        await client.CreateInvoiceAsync(
            InvoiceFormat.Ubl,
            new InvoiceDocument { InvoiceNumber = "8", Currency = "EUR" },
            options: null,
            CancellationToken.None);

        // Null-valued options must not appear on the wire, so the API's own
        // defaulting (e.g. profile peppol-bis-3) stays in charge.
        Assert.DoesNotContain("\"profile\"", handler.LastRequestBody);
        Assert.DoesNotContain("\"syntax\"", handler.LastRequestBody);
        Assert.DoesNotContain("\"schema\"", handler.LastRequestBody);
        Assert.DoesNotContain("\"rules\"", handler.LastRequestBody);
        Assert.DoesNotContain("\"pdfUrl\"", handler.LastRequestBody);
        Assert.DoesNotContain("\"logoUrl\"", handler.LastRequestBody);
        Assert.DoesNotContain("\"footerBrand\"", handler.LastRequestBody);
    }

    [Fact]
    public async Task ValidateXmlAsync_ParsesProfileCustomizationIdAndLayer()
    {
        var json = """
        {
          "valid": true,
          "detail": "Your invoice is UBL 2.1 compliant and meets the Peppol BIS Billing 3.0 rules.",
          "data": {
            "schemaValid": true,
            "schematronValid": true,
            "conformanceLevel": "UBL 2.1",
            "profile": "peppol-bis-3",
            "customizationId": "urn:cen.eu:en16931:2017#compliant#urn:fdc:peppol.eu:2017:poacc:billing:3.0"
          },
          "errors": [],
          "warnings": [
            {
              "rule": "PROFILE-DETECTION",
              "layer": "cius",
              "line": null,
              "message": "advisory",
              "btCodes": [],
              "fields": [],
              "raw": "[PROFILE-DETECTION] CIUS: advisory"
            }
          ]
        }
        """;
        var handler = new StubHttpMessageHandler(StubHttpMessageHandler.Json(HttpStatusCode.OK, json));
        var client = new HttpInvoiceXmlClient(BuildClient(handler));

        var result = await client.ValidateXmlAsync(XmlInvoiceFormat.Ubl, "<Invoice/>", rules: null, cancellationToken: CancellationToken.None);

        Assert.Equal("peppol-bis-3", result.Data?.Profile);
        Assert.Contains("poacc:billing:3.0", result.Data?.CustomizationId);
        var warning = Assert.Single(result.Warnings!);
        Assert.Equal("cius", warning.Layer);
        Assert.Equal("PROFILE-DETECTION", warning.Rule);
    }

    [Fact]
    public async Task ValidatePdfAsync_RejectsEmptyBuffer()
    {
        var handler = new StubHttpMessageHandler(StubHttpMessageHandler.Json(HttpStatusCode.OK, "{}"));
        var client = new HttpInvoiceXmlClient(BuildClient(handler));

        await Assert.ThrowsAsync<ArgumentException>(() => client.ValidatePdfAsync(
            PdfInvoiceFormat.Zugferd, Array.Empty<byte>(), rules: null, cancellationToken: CancellationToken.None));
    }

    [Fact]
    public async Task RenderToPdfAsync_PostsMultipartToRenderRoute()
    {
        var pdf = new byte[] { 0x25, 0x50, 0x44, 0x46 }; // "%PDF"
        var handler = new StubHttpMessageHandler(StubHttpMessageHandler.Binary(
            HttpStatusCode.OK, pdf, "application/pdf", "rendered.pdf"));
        var client = new HttpInvoiceXmlClient(BuildClient(handler));

        var result = await client.RenderToPdfAsync(
            XmlInvoiceFormat.XRechnung, "<Invoice/>", PdfLanguage.DE, logoUrl: null, logo: null, footerBrand: null, CancellationToken.None);

        Assert.Equal("/v1/render/xrechnung/to/pdf", handler.LastRequest!.RequestUri!.AbsolutePath);
        Assert.StartsWith("multipart/form-data", handler.LastRequest.Content!.Headers.ContentType!.MediaType);
        Assert.Contains("language", handler.LastRequestBody); // the language form field is present
        Assert.DoesNotContain("logoUrl", handler.LastRequestBody);
        Assert.DoesNotContain("name=logo", handler.LastRequestBody);
        Assert.DoesNotContain("footerBrand", handler.LastRequestBody);
        Assert.Equal("application/pdf", result.ContentType);
        Assert.Equal("rendered.pdf", result.FileName);
    }

    [Fact]
    public async Task RenderToPdfAsync_SendsLogoUrlAndFooterBrandFormFields()
    {
        var handler = new StubHttpMessageHandler(StubHttpMessageHandler.Binary(
            HttpStatusCode.OK, [0x25, 0x50, 0x44, 0x46], "application/pdf", "rendered.pdf"));
        var client = new HttpInvoiceXmlClient(BuildClient(handler));

        await client.RenderToPdfAsync(
            XmlInvoiceFormat.Ubl, "<Invoice/>", PdfLanguage.EN,
            logoUrl: "https://example.test/logo.png", logo: null, footerBrand: FooterBrand.None, CancellationToken.None);

        Assert.Contains("name=logoUrl", handler.LastRequestBody);
        Assert.Contains("https://example.test/logo.png", handler.LastRequestBody);
        Assert.Contains("name=footerBrand", handler.LastRequestBody);
        Assert.Contains("none", handler.LastRequestBody);
    }

    [Theory]
    [InlineData(new byte[] { 0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A }, "image/png", "logo.png")]
    [InlineData(new byte[] { 0xFF, 0xD8, 0xFF, 0xE0 }, "image/jpeg", "logo.jpg")]
    public async Task RenderToPdfAsync_SendsLogoAsAnImageFilePart(byte[] image, string contentType, string fileName)
    {
        var handler = new StubHttpMessageHandler(StubHttpMessageHandler.Binary(
            HttpStatusCode.OK, [0x25, 0x50, 0x44, 0x46], "application/pdf", "rendered.pdf"));
        var client = new HttpInvoiceXmlClient(BuildClient(handler));

        await client.RenderToPdfAsync(
            XmlInvoiceFormat.Ubl, "<Invoice/>", PdfLanguage.EN,
            logoUrl: null, logo: Convert.ToBase64String(image), footerBrand: null, CancellationToken.None);

        // The form is disposed once sent, so the part is checked on the captured body text.
        Assert.Contains($"name=logo; filename={fileName}", handler.LastRequestBody);
        Assert.Contains($"Content-Type: {contentType}", handler.LastRequestBody);
        Assert.DoesNotContain("logoUrl", handler.LastRequestBody);
    }

    [Fact]
    public async Task ValidateXmlAsync_SendsEachRuleAsItsOwnFormPart()
    {
        var handler = new StubHttpMessageHandler(StubHttpMessageHandler.Json(HttpStatusCode.OK, """{"valid":true}"""));
        var client = new HttpInvoiceXmlClient(BuildClient(handler));

        await client.ValidateXmlAsync(
            XmlInvoiceFormat.Cii, "<x/>", [ExtraRuleset.BrFr, ExtraRuleset.BrFr], cancellationToken: CancellationToken.None);

        // Duplicates collapse to one part; the API binds 'rules' as a string array.
        var body = handler.LastRequestBody!;
        Assert.Equal(1, CountOccurrences(body, "name=rules"));
        Assert.Contains("br-fr", body);
    }

    [Fact]
    public async Task ConvertAsync_SendsLanguageAndFooterBrandOnlyForHybridTargets()
    {
        var pdfHandler = new StubHttpMessageHandler(StubHttpMessageHandler.Binary(
            HttpStatusCode.OK, [0x25, 0x50, 0x44, 0x46], "application/pdf", "invoice-facturx.pdf"));
        await new HttpInvoiceXmlClient(BuildClient(pdfHandler)).ConvertAsync(
            InvoiceFormat.Ubl, InvoiceFormat.FacturX, "<Invoice/>"u8.ToArray(), "application/xml", "invoice.xml",
            PdfLanguage.DE, FooterBrand.None, cancellationToken: CancellationToken.None);
        Assert.Contains("name=footerBrand", pdfHandler.LastRequestBody);
        Assert.Contains("name=language\r\n\r\nde\r\n", pdfHandler.LastRequestBody);

        var xmlHandler = new StubHttpMessageHandler(StubHttpMessageHandler.Binary(
            HttpStatusCode.OK, "<x/>"u8.ToArray(), "application/xml", "invoice-cii.xml"));
        await new HttpInvoiceXmlClient(BuildClient(xmlHandler)).ConvertAsync(
            InvoiceFormat.Ubl, InvoiceFormat.Cii, "<Invoice/>"u8.ToArray(), "application/xml", "invoice.xml",
            PdfLanguage.DE, FooterBrand.None, cancellationToken: CancellationToken.None);
        Assert.DoesNotContain("footerBrand", xmlHandler.LastRequestBody);
        Assert.DoesNotContain("name=language", xmlHandler.LastRequestBody);
    }

    // An unset language is left out, so the API's own default (English) applies.
    [Fact]
    public async Task ConvertAsync_HybridTarget_OmitsLanguageWhenUnset()
    {
        var handler = new StubHttpMessageHandler(StubHttpMessageHandler.Binary(
            HttpStatusCode.OK, [0x25, 0x50, 0x44, 0x46], "application/pdf", "invoice-zugferd.pdf"));
        await new HttpInvoiceXmlClient(BuildClient(handler)).ConvertAsync(
            InvoiceFormat.XRechnung, InvoiceFormat.Zugferd, "<Invoice/>"u8.ToArray(), "application/xml", "invoice.xml",
            language: null, footerBrand: null, cancellationToken: CancellationToken.None);

        Assert.Equal("/v1/convert/xrechnung/to/zugferd", handler.LastRequest!.RequestUri!.AbsolutePath);
        Assert.DoesNotContain("name=language", handler.LastRequestBody);
    }

    // The tool's defaults: auto language, the uploaded pages not kept (field omitted, so the
    // API's default applies) and the advanced-details section on (sent explicitly, so the
    // tool's default holds whatever the API's is).
    [Fact]
    public async Task TransformAsync_HybridTarget_SendsAutoLanguageByDefault_NoPreserveField_AndAdvancedPropertiesOn()
    {
        var handler = new StubHttpMessageHandler(StubHttpMessageHandler.Binary(
            HttpStatusCode.OK, [0x25, 0x50, 0x44, 0x46], "application/pdf", "invoice-zugferd.pdf"));
        var client = new HttpInvoiceXmlClient(BuildClient(handler));

        var result = await client.TransformAsync(
            InvoiceFormat.Zugferd, [0x25, 0x50, 0x44, 0x46], language: null, preserveOriginalPdf: false, includeAdvancedProperties: true,
            buyerReference: null, cancellationToken: CancellationToken.None);

        Assert.Equal("/v1/transform/to/zugferd", handler.LastRequest!.RequestUri!.AbsolutePath);
        var body = handler.LastRequestBody!;
        Assert.Contains("name=language", body);
        Assert.Contains(HttpInvoiceXmlClient.AutoTransformLanguage, body);
        Assert.DoesNotContain("preserveOriginalPdf", body);
        Assert.Equal("true", FormPartValue(body, "includeAdvancedProperties"));
        Assert.DoesNotContain("buyerReference", body);
        Assert.Equal("invoice-zugferd.pdf", result.FileName);
    }

    [Fact]
    public async Task TransformAsync_HybridTarget_SendsLanguagePreserveOriginalPdfAndAdvancedPropertiesOffWhenSet()
    {
        var handler = new StubHttpMessageHandler(StubHttpMessageHandler.Binary(
            HttpStatusCode.OK, [0x25, 0x50, 0x44, 0x46], "application/pdf", "invoice-facturx.pdf"));

        await new HttpInvoiceXmlClient(BuildClient(handler)).TransformAsync(
            InvoiceFormat.FacturX, [0x25, 0x50, 0x44, 0x46], PdfLanguage.FR, preserveOriginalPdf: true, includeAdvancedProperties: false,
            buyerReference: null, cancellationToken: CancellationToken.None);

        var body = handler.LastRequestBody!;
        Assert.Contains("name=language", body);
        Assert.Contains("fr", body);
        Assert.DoesNotContain(HttpInvoiceXmlClient.AutoTransformLanguage, body);
        Assert.Equal("true", FormPartValue(body, "preserveOriginalPdf"));
        Assert.Equal("false", FormPartValue(body, "includeAdvancedProperties"));
    }

    [Fact]
    public async Task TransformAsync_XmlTargets_SendOnlyTheFieldsTheirRouteBinds()
    {
        var xrechnung = new StubHttpMessageHandler(StubHttpMessageHandler.Binary(
            HttpStatusCode.OK, "<x/>"u8.ToArray(), "application/xml", "invoice-xrechnung.xml"));
        await new HttpInvoiceXmlClient(BuildClient(xrechnung)).TransformAsync(
            InvoiceFormat.XRechnung, [0x25, 0x50, 0x44, 0x46], PdfLanguage.DE, preserveOriginalPdf: true, includeAdvancedProperties: true,
            buyerReference: "04011000-12345-67", cancellationToken: CancellationToken.None);
        Assert.Contains("name=buyerReference", xrechnung.LastRequestBody);
        Assert.Contains("04011000-12345-67", xrechnung.LastRequestBody);
        Assert.DoesNotContain("name=language", xrechnung.LastRequestBody);
        Assert.DoesNotContain("preserveOriginalPdf", xrechnung.LastRequestBody);
        Assert.DoesNotContain("includeAdvancedProperties", xrechnung.LastRequestBody);

        var ubl = new StubHttpMessageHandler(StubHttpMessageHandler.Binary(
            HttpStatusCode.OK, "<x/>"u8.ToArray(), "application/xml", "invoice-ubl.xml"));
        await new HttpInvoiceXmlClient(BuildClient(ubl)).TransformAsync(
            InvoiceFormat.Ubl, [0x25, 0x50, 0x44, 0x46], language: null, preserveOriginalPdf: false, includeAdvancedProperties: true,
            buyerReference: null, cancellationToken: CancellationToken.None);
        Assert.DoesNotContain("name=language", ubl.LastRequestBody);
        Assert.DoesNotContain("buyerReference", ubl.LastRequestBody);
        Assert.DoesNotContain("includeAdvancedProperties", ubl.LastRequestBody);
    }

    // The value of one text part of a multipart body: the line after the blank line that
    // ends the part's headers. Null when the body has no part of that name.
    private static string? FormPartValue(string body, string name)
    {
        var header = body.IndexOf($"name={name}", StringComparison.Ordinal);
        if (header < 0)
            return null;
        var blank = body.IndexOf("\r\n\r\n", header, StringComparison.Ordinal);
        if (blank < 0)
            return null;
        var start = blank + 4;
        var end = body.IndexOf("\r\n", start, StringComparison.Ordinal);
        return end < 0 ? body[start..] : body[start..end];
    }

    private static int CountOccurrences(string text, string value)
    {
        var count = 0;
        for (var i = text.IndexOf(value, StringComparison.Ordinal); i >= 0; i = text.IndexOf(value, i + value.Length, StringComparison.Ordinal))
            count++;
        return count;
    }

    [Fact]
    public async Task ExtractAsync_PostsToTargetSlugRoute()
    {
        var handler = new StubHttpMessageHandler(StubHttpMessageHandler.Json(
            HttpStatusCode.OK, """{"invoice":{"invoiceNumber":"1"}}"""));
        var client = new HttpInvoiceXmlClient(BuildClient(handler));

        var result = await client.ExtractAsync(
            ExtractTarget.Json, new byte[] { 0x25, 0x50, 0x44, 0x46 }, "application/pdf", "invoice.pdf", CancellationToken.None);

        Assert.Equal("/v1/extract/json", handler.LastRequest!.RequestUri!.AbsolutePath);
        Assert.StartsWith("multipart/form-data", handler.LastRequest.Content!.Headers.ContentType!.MediaType);
        Assert.Equal("application/json", result.ContentType);
    }

    [Fact]
    public async Task ExtractAsync_AttachmentsTarget_PostsToAttachmentsRouteAndDefaultsZipName()
    {
        var zip = new byte[] { 0x50, 0x4B, 0x03, 0x04 }; // "PK.."
        var handler = new StubHttpMessageHandler(StubHttpMessageHandler.Binary(
            HttpStatusCode.OK, zip, "application/zip"));
        var client = new HttpInvoiceXmlClient(BuildClient(handler));

        var result = await client.ExtractAsync(
            ExtractTarget.Attachments, new byte[] { 0x25, 0x50, 0x44, 0x46 }, "application/pdf", "invoice.pdf", CancellationToken.None);

        Assert.Equal("/v1/extract/attachments", handler.LastRequest!.RequestUri!.AbsolutePath);
        Assert.Equal("application/zip", result.ContentType);
        // No Content-Disposition on the stub, so the client's default applies.
        Assert.Equal("invoice-attachments.zip", result.FileName);
        Assert.Equal(zip, result.Content);
    }

    [Fact]
    public async Task ExtractAsync_AttachmentsTarget_AcceptsXmlUpload()
    {
        var zip = new byte[] { 0x50, 0x4B, 0x03, 0x04 };
        var handler = new StubHttpMessageHandler(StubHttpMessageHandler.Binary(
            HttpStatusCode.OK, zip, "application/zip"));
        var client = new HttpInvoiceXmlClient(BuildClient(handler));

        await client.ExtractAsync(
            ExtractTarget.Attachments,
            System.Text.Encoding.UTF8.GetBytes("<CrossIndustryInvoice/>"),
            "application/xml",
            "invoice.xml",
            CancellationToken.None);

        Assert.Equal("/v1/extract/attachments", handler.LastRequest!.RequestUri!.AbsolutePath);
        // The XML file part signals the API to take the plain-XML path.
        Assert.Contains("application/xml", handler.LastRequestBody);
        Assert.Contains("invoice.xml", handler.LastRequestBody);
    }

    [Fact]
    public async Task ExtractMetaAsync_PostsFileToMetaRouteAndParsesAllSevenFields()
    {
        var handler = new StubHttpMessageHandler(StubHttpMessageHandler.Json(HttpStatusCode.OK,
            """
            {"type":"hybrid-pdf","isEInvoice":true,"syntax":"cii","profile":"en16931",
             "customizationId":"urn:cen.eu:en16931:2017","validateWith":"/v1/validate/zugferd","hasAttachments":true}
            """));
        var client = new HttpInvoiceXmlClient(BuildClient(handler));

        var meta = await client.ExtractMetaAsync(
            new byte[] { 0x25, 0x50, 0x44, 0x46 }, "application/pdf", "invoice.pdf", CancellationToken.None);

        Assert.Equal(HttpMethod.Post, handler.LastRequest!.Method);
        Assert.Equal("/v1/extract/meta", handler.LastRequest.RequestUri!.AbsolutePath);
        Assert.StartsWith("multipart/form-data", handler.LastRequest.Content!.Headers.ContentType!.MediaType);
        Assert.Contains("name=file", handler.LastRequestBody);
        Assert.Equal("hybrid-pdf", meta.Type);
        Assert.True(meta.IsEInvoice);
        Assert.Equal("cii", meta.Syntax);
        Assert.Equal("en16931", meta.Profile);
        Assert.Equal("urn:cen.eu:en16931:2017", meta.CustomizationId);
        Assert.Equal("/v1/validate/zugferd", meta.ValidateWith);
        Assert.True(meta.HasAttachments);
    }

    [Fact]
    public async Task ExtractMetaAsync_NotAnEInvoice_ParsesNullsAndFalse()
    {
        var handler = new StubHttpMessageHandler(StubHttpMessageHandler.Json(HttpStatusCode.OK,
            """
            {"type":"other","isEInvoice":false,"syntax":null,"profile":null,
             "customizationId":null,"validateWith":null,"hasAttachments":false}
            """));
        var client = new HttpInvoiceXmlClient(BuildClient(handler));

        var meta = await client.ExtractMetaAsync(
            "hello"u8.ToArray(), "application/pdf", "invoice.pdf", CancellationToken.None);

        Assert.Equal("other", meta.Type);
        Assert.False(meta.IsEInvoice);
        Assert.Null(meta.Syntax);
        Assert.Null(meta.ValidateWith);
        Assert.False(meta.HasAttachments);
    }

    [Fact]
    public async Task ExtractMetaAsync_ErrorStatus_ThrowsApiException()
    {
        var handler = new StubHttpMessageHandler(StubHttpMessageHandler.Json(HttpStatusCode.BadRequest,
            """{"errorCode":4007,"detail":"The PDF could not be opened."}"""));
        var client = new HttpInvoiceXmlClient(BuildClient(handler));

        var ex = await Assert.ThrowsAsync<InvoiceXmlApiException>(() => client.ExtractMetaAsync(
            new byte[] { 0x25, 0x50, 0x44, 0x46 }, "application/pdf", "invoice.pdf", CancellationToken.None));

        Assert.Equal(HttpStatusCode.BadRequest, ex.StatusCode);
    }

    [Fact]
    public async Task ValidationReportPdfAsync_PostsToReportRouteAndReadsVerdictHeader()
    {
        var pdf = new byte[] { 0x25, 0x50, 0x44, 0x46 };
        var response = StubHttpMessageHandler.Binary(
            HttpStatusCode.OK, pdf, "application/pdf", "invoice-report.pdf");
        response.Headers.Add("X-Invoice-Valid", "false");
        var handler = new StubHttpMessageHandler(response);
        var client = new HttpInvoiceXmlClient(BuildClient(handler));

        var result = await client.ValidationReportPdfAsync(
            ValidationReportFormat.XRechnung,
            System.Text.Encoding.UTF8.GetBytes("<Invoice/>"),
            "application/xml",
            "invoice.xml",
            rules: null,
            footerBrand: null,
            cancellationToken: CancellationToken.None);

        Assert.Equal("/v1/validate/xrechnung/report", handler.LastRequest!.RequestUri!.AbsolutePath);
        Assert.StartsWith("multipart/form-data", handler.LastRequest.Content!.Headers.ContentType!.MediaType);
        Assert.False(result.Valid);
        Assert.Equal("invoice-report.pdf", result.Report.FileName);
        Assert.Equal(pdf, result.Report.Content);
    }

    [Fact]
    public async Task ValidationReportPdfAsync_MissingVerdictHeader_YieldsNullValid()
    {
        var pdf = new byte[] { 0x25, 0x50, 0x44, 0x46 };
        var handler = new StubHttpMessageHandler(StubHttpMessageHandler.Binary(
            HttpStatusCode.OK, pdf, "application/pdf"));
        var client = new HttpInvoiceXmlClient(BuildClient(handler));

        var result = await client.ValidationReportPdfAsync(
            ValidationReportFormat.FacturX, pdf, "application/pdf", "invoice.pdf", rules: null, footerBrand: null, cancellationToken: CancellationToken.None);

        Assert.Equal("/v1/validate/facturx/report", handler.LastRequest!.RequestUri!.AbsolutePath);
        Assert.Null(result.Valid);
        Assert.Equal("validation-report-facturx.pdf", result.Report.FileName);
    }

    [Fact]
    public async Task EmbedAsync_PostsPdfAndXmlPartsToEmbedRoute()
    {
        var pdf = new byte[] { 0x25, 0x50, 0x44, 0x46 };
        var handler = new StubHttpMessageHandler(StubHttpMessageHandler.Binary(
            HttpStatusCode.OK, pdf, "application/pdf", "invoice-facturx.pdf"));
        var client = new HttpInvoiceXmlClient(BuildClient(handler));

        await client.EmbedAsync(PdfInvoiceFormat.FacturX, pdf, "<CrossIndustryInvoice/>", rules: null, cancellationToken: CancellationToken.None);

        Assert.Equal("/v1/embed/facturx", handler.LastRequest!.RequestUri!.AbsolutePath);
        Assert.StartsWith("multipart/form-data", handler.LastRequest.Content!.Headers.ContentType!.MediaType);
        // Two file parts: the PDF and the CII XML.
        Assert.Contains("application/pdf", handler.LastRequestBody);
        Assert.Contains("application/xml", handler.LastRequestBody);
    }

    [Fact]
    public async Task ConvertAsync_PostsToSourceTargetRoute()
    {
        var xml = "<CrossIndustryInvoice/>"u8.ToArray();
        var handler = new StubHttpMessageHandler(StubHttpMessageHandler.Binary(
            HttpStatusCode.OK, xml, "application/xml", "invoice-ubl.xml"));
        var client = new HttpInvoiceXmlClient(BuildClient(handler));

        var result = await client.ConvertAsync(
            InvoiceFormat.Cii, InvoiceFormat.Ubl, xml, "application/xml", "invoice.xml", language: null, footerBrand: null, cancellationToken: CancellationToken.None);

        Assert.Equal("/v1/convert/cii/to/ubl", handler.LastRequest!.RequestUri!.AbsolutePath);
        Assert.StartsWith("multipart/form-data", handler.LastRequest.Content!.Headers.ContentType!.MediaType);
        Assert.Equal("application/xml", result.ContentType);
        Assert.Equal("invoice-ubl.xml", result.FileName);
    }

    [Fact]
    public async Task NonSuccessStatus_RaisesInvoiceXmlApiException()
    {
        var problemJson = """{"title":"Unauthorized","status":401,"detail":"Invalid or inactive API key."}""";
        var handler = new StubHttpMessageHandler(
            StubHttpMessageHandler.Json(HttpStatusCode.Unauthorized, problemJson));
        var client = new HttpInvoiceXmlClient(BuildClient(handler));

        var ex = await Assert.ThrowsAsync<InvoiceXmlApiException>(() =>
            client.ValidateXmlAsync(XmlInvoiceFormat.Ubl, "<x/>", rules: null, cancellationToken: CancellationToken.None));

        Assert.Equal(HttpStatusCode.Unauthorized, ex.StatusCode);
        Assert.Contains("Invalid or inactive API key", ex.ResponseBody);
    }
}
