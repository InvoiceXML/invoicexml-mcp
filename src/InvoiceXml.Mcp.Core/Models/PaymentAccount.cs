using System.ComponentModel;
using System.ComponentModel.DataAnnotations;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace InvoiceXml.Mcp.Core.Models;

/// <summary>
/// One payee bank account of the credit transfer (BG-17). Mirrors the API's
/// <c>PaymentAccount</c>.
/// </summary>
public sealed class PaymentAccount
{
    [Required(ErrorMessage = "Payment account identifier (BT-84) is required on every payment account.")]
    [Description("Payee account identifier (BT-84): the IBAN for credit transfers, or a proprietary account number. Required.")]
    public string? PaymentAccountIdentifier { get; set; }

    [Description("Payee account name (BT-85).")]
    public string? PaymentAccountName { get; set; }

    [Description("BIC of the payee's bank (BT-86). Optional.")]
    public string? Bic { get; set; }

    /// <summary>Additional fields flow through to the API unchanged.</summary>
    [JsonExtensionData]
    public Dictionary<string, JsonElement>? Additional { get; set; }
}
