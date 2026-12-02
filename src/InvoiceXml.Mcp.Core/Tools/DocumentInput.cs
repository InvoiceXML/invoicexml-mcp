using InvoiceXml.Mcp.Core.Services;
using ModelContextProtocol.Protocol;

namespace InvoiceXml.Mcp.Core.Tools;

/// <summary>
/// Resolves the four file inputs shared by the tools that read a PDF or an XML
/// document (<c>pdfUrl</c>, <c>pdfBase64</c>, <c>xml</c>, <c>xmlUrl</c>) to the bytes
/// that are uploaded, so those tools word their input errors the same way.
/// Failures come back as ready-to-return tool results, never as exceptions.
/// </summary>
internal static class DocumentInput
{
    /// <summary>A resolved upload: the bytes plus the content type and file name of the form part.</summary>
    public sealed record Document(byte[] Content, string ContentType, string FileName, bool IsXml);

    /// <summary>Verifies that exactly one of the four inputs is set.</summary>
    public static CallToolResult? ValidateExactlyOne(
        string? pdfUrl, string? pdfBase64, string? xml, string? xmlUrl, string? slug) =>
        ArtifactTools.ValidateExactlyOne(
        [
            ("pdfUrl", !string.IsNullOrWhiteSpace(pdfUrl)),
            ("pdfBase64", !string.IsNullOrWhiteSpace(pdfBase64)),
            ("xml", !string.IsNullOrWhiteSpace(xml)),
            ("xmlUrl", !string.IsNullOrWhiteSpace(xmlUrl)),
        ], slug);

    /// <summary>True when the caller chose one of the XML inputs.</summary>
    public static bool IsXmlInput(string? xml, string? xmlUrl) =>
        !string.IsNullOrWhiteSpace(xml) || !string.IsNullOrWhiteSpace(xmlUrl);

    /// <summary>
    /// Resolves whichever single input is set (call <see cref="ValidateExactlyOne"/> first):
    /// XML text or a fetched XML as <c>application/xml</c>, otherwise the PDF bytes via
    /// <see cref="ResolvePdfAsync"/>.
    /// </summary>
    public static async Task<(Document? Document, CallToolResult? Error)> ResolveAsync(
        IRemoteFileFetcher fetcher,
        string? pdfUrl,
        string? pdfBase64,
        string? xml,
        string? xmlUrl,
        string? slug,
        CancellationToken ct)
    {
        if (IsXmlInput(xml, xmlUrl))
        {
            string xmlText;
            if (!string.IsNullOrWhiteSpace(xml))
            {
                xmlText = xml;
            }
            else
            {
                var (fetched, error) = await ArtifactTools
                    .FetchUrlAsync(fetcher, xmlUrl!, "xmlUrl", slug, ct)
                    .ConfigureAwait(false);
                if (error is not null)
                    return (null, error);
                xmlText = ArtifactTools.DecodeUtf8(fetched!);
            }

            return (new Document(System.Text.Encoding.UTF8.GetBytes(xmlText), "application/xml", "invoice.xml", IsXml: true), null);
        }

        var (bytes, pdfError) = await ResolvePdfAsync(fetcher, pdfUrl, pdfBase64, slug, ct).ConfigureAwait(false);
        if (pdfError is not null)
            return (null, pdfError);

        return (new Document(bytes!, "application/pdf", "invoice.pdf", IsXml: false), null);
    }

    /// <summary>
    /// Resolves the PDF from URL or base64 to bytes, applying the incomplete-PDF
    /// safety net before any API call.
    /// </summary>
    public static async Task<(byte[]? Bytes, CallToolResult? Error)> ResolvePdfAsync(
        IRemoteFileFetcher fetcher, string? pdfUrl, string? pdfBase64, string? slug, CancellationToken ct)
    {
        byte[] bytes;
        if (!string.IsNullOrWhiteSpace(pdfUrl))
        {
            var (fetched, error) = await ArtifactTools
                .FetchUrlAsync(fetcher, pdfUrl, "pdfUrl", slug, ct)
                .ConfigureAwait(false);
            if (error is not null)
                return (null, error);
            bytes = fetched!;
        }
        else
        {
            try
            {
                bytes = Convert.FromBase64String(pdfBase64!);
            }
            catch (FormatException)
            {
                return (null, ArtifactTools.InputError("INPUT-BASE64",
                    "pdfBase64 is not valid base64. Use standard base64 (no chunking, no URL-safe alphabet). " +
                    "For anything but a small file, pass a public https:// URL via pdfUrl instead.",
                    ["pdfBase64"], slug));
            }
        }

        if (PdfSniffer.IsIncompletePdf(bytes))
        {
            return (null, ArtifactTools.InputError("INPUT-INCOMPLETE-PDF",
                $"Received {bytes.Length:N0} bytes that start like a PDF but have no %%EOF trailer: " +
                "the file is truncated or was reconstructed. If you don't have the real file bytes, " +
                "do not rebuild them: pass a public https:// URL via pdfUrl instead.",
                ["pdfBase64", "pdfUrl"], slug));
        }

        return (bytes, null);
    }
}
