using System.Text.Json;
using InvoiceXml.Mcp.Core.Tools;
using ModelContextProtocol.Server;

namespace InvoiceXml.Mcp.Core.Tests.Tools;

/// <summary>
/// Guards what agents actually see: the JSON input schema the MCP SDK
/// advertises for each tool. A field the schema does not list is invisible to
/// the model even when the API would accept it.
/// </summary>
public class ToolSchemaTests
{
    [Theory]
    [InlineData("invoice.paymentDetails.paymentAccounts.paymentAccountIdentifier")]
    [InlineData("invoice.paymentDetails.paymentAccounts.paymentAccountName")]
    [InlineData("invoice.paymentDetails.paymentAccounts.bic")]
    [InlineData("invoice.paymentDetails.paymentMeansCode")]
    [InlineData("invoice.paymentDetails.paymentTerms")]
    [InlineData("invoice.paymentDetails.mandateReference")]
    [InlineData("invoice.paymentDetails.creditorIdentifier")]
    [InlineData("invoice.paymentDetails.debitedAccountIdentifier")]
    [InlineData("invoice.notes.subjectCode")]
    [InlineData("invoice.precedingInvoiceReferences.reference")]
    [InlineData("invoice.contractReference")]
    [InlineData("invoice.supportingDocuments.externalUri")]
    [InlineData("invoice.delivery.deliveryAddress.country")]
    [InlineData("invoice.invoicingPeriod.startDate")]
    [InlineData("invoice.allowances.vatCategoryCode")]
    [InlineData("invoice.charges.reasonCode")]
    [InlineData("invoice.seller.electronicAddress.schemeId")]
    [InlineData("invoice.seller.contact.email")]
    [InlineData("invoice.seller.taxRegistrationIdentifier")]
    [InlineData("invoice.seller.legalRegistration.identifier")]
    [InlineData("invoice.buyer.electronicAddress.identifier")]
    [InlineData("invoice.buyer.identifiers.schemeId")]
    [InlineData("invoice.lines.linePeriod.endDate")]
    [InlineData("invoice.lines.allowances.amount")]
    [InlineData("invoice.lines.objectIdentifier.identifier")]
    [InlineData("invoice.lines.item.standardIdentifier.schemeId")]
    [InlineData("invoice.lines.item.attributes.value")]
    [InlineData("invoice.totals.paidAmount")]
    [InlineData("options.rules")]
    [InlineData("options.syntax")]
    [InlineData("options.schema")]
    [InlineData("options.logoUrl")]
    [InlineData("options.logo")]
    [InlineData("options.footerBrand")]
    [InlineData("options.language")]
    [InlineData("options.validationLanguage")]
    [InlineData("options.includeQrCode")]
    [InlineData("invoice.despatchAdviceReference")]
    public void CreateInvoice_SchemaAdvertisesField(string path)
    {
        var schema = InputSchema<CreateInvoiceTool>(nameof(CreateInvoiceTool.CreateInvoiceAsync));

        Assert.True(TryResolve(schema, path, out _), $"create_invoice schema does not expose '{path}'.");
    }

    // Every tool whose API route returns findings lets the agent pick their language.
    [Theory]
    [InlineData(typeof(ValidateXmlInvoiceTool), nameof(ValidateXmlInvoiceTool.ValidateXmlAsync), "validationLanguage")]
    [InlineData(typeof(ValidatePdfInvoiceTool), nameof(ValidatePdfInvoiceTool.ValidatePdfAsync), "validationLanguage")]
    [InlineData(typeof(ValidateOrderTool), nameof(ValidateOrderTool.ValidateOrderAsync), "validationLanguage")]
    [InlineData(typeof(RenderValidationReportTool), nameof(RenderValidationReportTool.RenderValidationReportAsync), "validationLanguage")]
    [InlineData(typeof(EmbedInvoiceTool), nameof(EmbedInvoiceTool.EmbedInvoiceAsync), "validationLanguage")]
    [InlineData(typeof(ConvertInvoiceTool), nameof(ConvertInvoiceTool.ConvertInvoiceAsync), "validationLanguage")]
    [InlineData(typeof(TransformInvoiceTool), nameof(TransformInvoiceTool.TransformInvoiceAsync), "validationLanguage")]
    [InlineData(typeof(CreateInvoiceTool), nameof(CreateInvoiceTool.CreateInvoiceAsync), "options.validationLanguage")]
    [InlineData(typeof(CreateOrderTool), nameof(CreateOrderTool.CreateOrderAsync), "options.validationLanguage")]
    public void FindingTools_OfferTheThreeValidationLanguages(Type toolType, string methodName, string path)
    {
        var method = toolType.GetMethod(methodName)!;
        var schema = McpServerTool.Create(method, toolType).ProtocolTool.InputSchema;

        Assert.True(TryResolve(schema, path, out var node), $"{toolType.Name} does not expose '{path}'.");
        Assert.Equal(["de", "en", "fr"], EnumValues(node).Order().ToArray());
    }

    // detect_invoice_file takes the same four file inputs as extract_invoice and nothing else.
    [Fact]
    public void DetectInvoiceFile_SchemaAdvertisesTheFourFileInputsOnly()
    {
        var schema = InputSchema<DetectInvoiceFileTool>(nameof(DetectInvoiceFileTool.DetectInvoiceFileAsync));

        var names = schema.GetProperty("properties").EnumerateObject().Select(p => p.Name).Order().ToArray();
        Assert.Equal(["pdfBase64", "pdfUrl", "xml", "xmlUrl"], names);
    }

    [Fact]
    public void CreateInvoice_SchemaNoLongerAdvertisesRemovedXRechnungVersion()
    {
        var schema = InputSchema<CreateInvoiceTool>(nameof(CreateInvoiceTool.CreateInvoiceAsync));

        Assert.False(TryResolve(schema, "options.version", out _));
    }

    [Fact]
    public void CreateInvoice_CiiSchemaOffersD16bZugferdAndFacturX()
    {
        var schema = InputSchema<CreateInvoiceTool>(nameof(CreateInvoiceTool.CreateInvoiceAsync));

        Assert.True(TryResolve(schema, "options.schema", out var ciiSchema));
        Assert.Equal(["d16b", "facturx", "zugferd"], EnumValues(ciiSchema).Order().ToArray());
    }

    [Fact]
    public void CreateInvoice_FooterBrandSchemaOffersOnlyInvoiceXmlAndNone()
    {
        var schema = InputSchema<CreateInvoiceTool>(nameof(CreateInvoiceTool.CreateInvoiceAsync));

        Assert.True(TryResolve(schema, "options.footerBrand", out var footerBrand));
        var values = EnumValues(footerBrand).Order().ToArray();
        Assert.Equal(["invoicexml", "none"], values);
    }

    [Theory]
    [InlineData("language")]
    [InlineData("preserveOriginalPdf")]
    [InlineData("includeAdvancedProperties")]
    [InlineData("buyerReference")]
    public void TransformInvoice_SchemaAdvertisesField(string path)
    {
        var schema = InputSchema<TransformInvoiceTool>(nameof(TransformInvoiceTool.TransformInvoiceAsync));

        Assert.True(TryResolve(schema, path, out _), $"transform_invoice schema does not expose '{path}'.");
    }

    // The advanced-details section stays on unless the user asks otherwise: the schema
    // defaults the switch to true and the description tells the agent why.
    [Fact]
    public void TransformInvoice_KeepsAdvancedPropertiesOnByDefault_AndTellsTheAgentWhy()
    {
        var method = typeof(TransformInvoiceTool).GetMethod(nameof(TransformInvoiceTool.TransformInvoiceAsync))!;
        var tool = McpServerTool.Create(method, typeof(TransformInvoiceTool)).ProtocolTool;

        Assert.True(TryResolve(tool.InputSchema, "includeAdvancedProperties", out var node));
        Assert.True(node.TryGetProperty("default", out var fallback) && fallback.GetBoolean(),
            "includeAdvancedProperties should default to true in the schema.");
        Assert.Contains(TransformInvoiceTool.AdvancedPropertiesGuidance, tool.Description);
    }

    [Fact]
    public void TransformInvoice_LanguageSchemaOffersTheThreeRenderLanguages()
    {
        var schema = InputSchema<TransformInvoiceTool>(nameof(TransformInvoiceTool.TransformInvoiceAsync));

        Assert.True(TryResolve(schema, "language", out var language));
        Assert.Equal(["DE", "EN", "FR"], EnumValues(language).Order().ToArray());
    }

    [Fact]
    public void TransformInvoice_TellsTheAgentToWarnAboutAiAndOfferAPreview()
    {
        var method = typeof(TransformInvoiceTool).GetMethod(nameof(TransformInvoiceTool.TransformInvoiceAsync))!;
        var description = McpServerTool.Create(method, typeof(TransformInvoiceTool)).ProtocolTool.Description;

        Assert.Contains(TransformInvoiceTool.AiReviewGuidance, description);
    }

    // A read whose amounts do not add up (4024) is the one failure a retry only repeats and bills
    // again, so the description says so and points at create_invoice with the corrected invoiceData.
    [Fact]
    public void TransformInvoice_TellsTheAgentNotToRetryATotalsMismatch()
    {
        var method = typeof(TransformInvoiceTool).GetMethod(nameof(TransformInvoiceTool.TransformInvoiceAsync))!;
        var description = McpServerTool.Create(method, typeof(TransformInvoiceTool)).ProtocolTool.Description;

        Assert.Contains(TransformInvoiceTool.TotalsMismatchGuidance, description);
        Assert.Contains("4024", TransformInvoiceTool.TotalsMismatchGuidance);
        Assert.Contains("DO NOT RETRY transform_invoice", TransformInvoiceTool.TotalsMismatchGuidance);
        Assert.Contains("call create_invoice", TransformInvoiceTool.TotalsMismatchGuidance);
    }

    [Theory]
    [InlineData(typeof(CreateInvoiceTool), nameof(CreateInvoiceTool.CreateInvoiceAsync))]
    [InlineData(typeof(ValidatePdfInvoiceTool), nameof(ValidatePdfInvoiceTool.ValidatePdfAsync))]
    [InlineData(typeof(EmbedInvoiceTool), nameof(EmbedInvoiceTool.EmbedInvoiceAsync))]
    [InlineData(typeof(RenderValidationReportTool), nameof(RenderValidationReportTool.RenderValidationReportAsync))]
    public void FacturXCapableTools_TellTheAgentToApplyBrFrByDefault(Type toolType, string methodName)
    {
        var method = toolType.GetMethod(methodName)!;
        var description = McpServerTool.Create(method, toolType).ProtocolTool.Description;

        Assert.Contains(ExtraRules.FacturXDefaultGuidance, description);
    }

    // Base64 only fails when a model writes it out by hand, so no tool may tell an agent that
    // calls tools from code to hold back a larger file. Covers every tool in the assembly, so a
    // new *Base64 parameter cannot ship with its own wording.
    [Fact]
    public void EveryBase64Parameter_CarriesTheSharedSizeNote()
    {
        var base64Parameters = typeof(CreateInvoiceTool).Assembly.GetTypes()
            .SelectMany(type => type.GetMethods().Select(method => (Type: type, Method: method)))
            .Where(tool => tool.Method.GetCustomAttributes(typeof(McpServerToolAttribute), inherit: false).Length > 0)
            .SelectMany(tool => McpServerTool.Create(tool.Method, tool.Type).ProtocolTool.InputSchema
                .GetProperty("properties").EnumerateObject()
                .Where(property => property.Name.EndsWith("Base64", StringComparison.Ordinal))
                .Select(property => (Tool: tool.Type.Name, property.Name,
                    Description: property.Value.GetProperty("description").GetString())))
            .ToList();

        Assert.NotEmpty(base64Parameters);
        Assert.All(base64Parameters, parameter =>
            Assert.Contains(FileInputResolver.Base64ParameterNote, parameter.Description));
    }

    [Theory]
    [InlineData(typeof(ValidatePdfInvoiceTool), nameof(ValidatePdfInvoiceTool.ValidatePdfAsync))]
    [InlineData(typeof(ExtractInvoiceTool), nameof(ExtractInvoiceTool.ExtractInvoiceAsync))]
    [InlineData(typeof(DetectInvoiceFileTool), nameof(DetectInvoiceFileTool.DetectInvoiceFileAsync))]
    [InlineData(typeof(TransformInvoiceTool), nameof(TransformInvoiceTool.TransformInvoiceAsync))]
    [InlineData(typeof(ValidateOrderTool), nameof(ValidateOrderTool.ValidateOrderAsync))]
    [InlineData(typeof(EmbedInvoiceTool), nameof(EmbedInvoiceTool.EmbedInvoiceAsync))]
    public void ToolsThatExplainTheirFileInputs_SayWhenBase64IsSafe(Type toolType, string methodName)
    {
        var method = toolType.GetMethod(methodName)!;
        var description = McpServerTool.Create(method, toolType).ProtocolTool.Description;

        Assert.Contains(FileInputResolver.Base64Guidance, description);
    }

    internal static JsonElement InputSchema<TTool>(string methodName)
    {
        var method = typeof(TTool).GetMethod(methodName)
            ?? throw new InvalidOperationException($"{typeof(TTool).Name}.{methodName} not found.");
        var tool = McpServerTool.Create(method, typeof(TTool));
        return tool.ProtocolTool.InputSchema;
    }

    /// <summary>
    /// Walks a dotted path through <c>properties</c>, stepping into array
    /// <c>items</c>, nullable <c>anyOf</c>/<c>oneOf</c> branches and the
    /// <c>$ref</c> JSON pointers the exporter emits for a type it already
    /// described elsewhere in the schema.
    /// </summary>
    internal static bool TryResolve(JsonElement schema, string path, out JsonElement node)
    {
        node = schema;
        foreach (var segment in path.Split('.'))
        {
            if (!TryStepInto(schema, node, segment, out node))
                return false;
        }
        return true;
    }

    internal static IEnumerable<string> EnumValues(JsonElement node)
    {
        if (node.TryGetProperty("enum", out var values))
        {
            foreach (var value in values.EnumerateArray())
            {
                if (value.ValueKind == JsonValueKind.String)
                    yield return value.GetString()!;
            }
        }

        foreach (var keyword in new[] { "anyOf", "oneOf" })
        {
            if (!node.TryGetProperty(keyword, out var branches))
                continue;
            foreach (var branch in branches.EnumerateArray())
            {
                foreach (var value in EnumValues(branch))
                    yield return value;
            }
        }
    }

    private static bool TryStepInto(JsonElement root, JsonElement node, string name, out JsonElement child)
    {
        node = Dereference(root, node);

        if (node.TryGetProperty("properties", out var properties) && properties.TryGetProperty(name, out child))
            return true;

        if (node.TryGetProperty("items", out var items) && TryStepInto(root, items, name, out child))
            return true;

        foreach (var keyword in new[] { "anyOf", "oneOf" })
        {
            if (!node.TryGetProperty(keyword, out var branches))
                continue;
            foreach (var branch in branches.EnumerateArray())
            {
                if (TryStepInto(root, branch, name, out child))
                    return true;
            }
        }

        child = default;
        return false;
    }

    private static JsonElement Dereference(JsonElement root, JsonElement node)
    {
        while (node.ValueKind == JsonValueKind.Object
            && node.TryGetProperty("$ref", out var reference)
            && reference.GetString() is { } pointer
            && pointer.StartsWith("#/", StringComparison.Ordinal))
        {
            var target = root;
            foreach (var token in pointer[2..].Split('/'))
            {
                var key = token.Replace("~1", "/", StringComparison.Ordinal).Replace("~0", "~", StringComparison.Ordinal);
                target = int.TryParse(key, out var index) && target.ValueKind == JsonValueKind.Array
                    ? target[index]
                    : target.GetProperty(key);
            }
            node = target;
        }
        return node;
    }
}
