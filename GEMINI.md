# InvoiceXML MCP Server

InvoiceXML turns structured invoice data into compliant electronic invoices,
checks existing invoices against the EN 16931 standard, and converts between
formats, all as native tools you can call directly. It covers UBL (Peppol BIS
Billing 3.0), UN/CEFACT CII, German XRechnung, and the hybrid PDF formats
Factur-X and ZUGFeRD.

Use these tools whenever a user needs to create, check, convert, read, or render
a European e-invoice. You do not need to know the EN 16931 specification or run
any validation yourself: call the right tool and surface its result.

## Connecting

- **Hosted (recommended):** `https://mcp.invoicexml.com`, fully managed, secured
  with OAuth 2.1 (the user signs in; no API key to paste).
- **Self-hosted:** open source at
  `https://github.com/InvoiceXML/invoicexml-mcp`, run on your own infrastructure
  with an InvoiceXML API key.

Free account and credits: `https://www.invoicexml.com/account/signup`.
Landing page: `https://www.invoicexml.com/mcp-server`.

## Tools

| Tool | Use it when the user wants to... |
|---|---|
| `create_invoice` | Generate a compliant invoice (UBL, CII, XRechnung, Factur-X, or ZUGFeRD) from structured data. |
| `validate_xml_invoice` | Check a UBL / CII / XRechnung XML document against EN 16931 and Schematron. |
| `validate_pdf_invoice` | Check a Factur-X / ZUGFeRD hybrid PDF and the XML embedded inside it. |
| `render_invoice` | Turn UBL / CII / XRechnung XML into a clean, human-readable PDF preview. |
| `extract_invoice` | Pull the structured JSON or the embedded CII XML out of a hybrid PDF, or the structured JSON out of a UBL / CII XML. |
| `detect_invoice_file` | Tell what a file of unknown type is (hybrid e-invoice PDF, CII or UBL XML, plain PDF or other) and which validation tool to run next, for example to sort email attachments. |
| `embed_invoice` | Combine a PDF and a CII XML into a Factur-X / ZUGFeRD hybrid PDF. |
| `email_invoice` | Create an invoice and email it from the user's own verified domain. Sends a real email: get the user's go-ahead first. |
| `email_embedded_invoice` | Combine a PDF and a CII XML into a hybrid PDF and email it from the user's own verified domain. Sends a real email: get the user's go-ahead first. |
| `convert_invoice` | Convert between UBL, CII, XRechnung, Factur-X, and ZUGFeRD. |
| `transform_invoice` | Turn an ordinary PDF invoice (no embedded XML) into an e-invoice; AI reads the data, so the user must check the result. |
| `render_validation_report` | Validate an invoice or Order-X order and get the result as a printable PDF report. |
| `create_order` | Generate an Order-X purchase order (hybrid PDF or Cross-Industry Order XML). |
| `validate_order` | Check an Order-X PDF or Cross-Industry Order XML. |
| `get_account` | Show the account's plan and remaining credits (free to call). |

Pick by document type: use `validate_pdf_invoice` / `extract_invoice` for hybrid
PDFs (Factur-X, ZUGFeRD), and `validate_xml_invoice` / `render_invoice` for plain
XML (UBL, CII, XRechnung). Factur-X invoices almost always go over the French
e-invoicing network (a PDP / Plateforme Agréée), so pass `rules: ["br-fr"]` by
default on every Factur-X `create_invoice`, `validate_pdf_invoice`, `embed_invoice`
and `render_validation_report` call (the only tools that take `rules`), and leave
it out only when the user explicitly says the invoice will not be sent over that
network. For a French domestic UBL or CII invoice, ask the user and pass it if
they say yes.
`create_invoice` and `create_order` produce new documents, so they are the tools
that should require user approval; the others are read-only or transform operations.

`transform_invoice` reads the invoice data out of the PDF with AI. After every
successful call, tell the user that, and that they must check the result against
their PDF before the invoice is used or sent. Then offer a preview of what was
read and let them choose: as a PDF (`render_invoice` on the returned XML; for a
Factur-X / ZUGFeRD result the returned PDF already shows it, unless
`preserveOriginalPdf` kept the user's own pages) or in the chat (`extract_invoice`
with target `json`, which takes the returned XML directly). On a Factur-X /
ZUGFeRD transform leave `includeAdvancedProperties` on (the default): it ends the
rendered pages with an "Electronic invoice details" section listing the
technical properties of the embedded XML, so the user can verify on the pages
what the XML carries. Turn it off only when the user explicitly asks for a
classic layout without that section.

## Supported formats

Factur-X, ZUGFeRD, XRechnung, UBL (Peppol BIS Billing 3.0), CII, the EN 16931
semantic model, and PDF/A-3 hybrid output for the embedded formats. These cover
the German, French, and EU-wide e-invoicing mandates.

## Working with files

- Prefer passing a public `https://` URL (`pdfUrl` / `xmlUrl`) and let the server
  fetch the file. This is the most reliable input.
- Only ever use the real bytes or text of a document. Never reconstruct, guess, or
  synthesize file contents. If you cannot read a file a user uploaded, ask them for
  a public URL or to paste the document, rather than calling a tool with made-up data.
- Results come back structured. On success you get a summary plus the artifact
  (XML / JSON inline, PDFs as a downloadable attachment you should refer to by file
  name). On failure you get a structured error explaining what to fix, so you can
  correct the input and retry.

## Use cases

- **Accounts-payable agent:** read a supplier PDF, extract the data, validate it,
  and convert it to the format the user's ERP expects.
- **Compliance check:** answer "is this invoice XRechnung / Peppol compliant?" with
  the exact business rules that failed.
- **On-demand conversion:** move an invoice between Factur-X, ZUGFeRD, XRechnung,
  UBL, and CII inside the conversation.
- **Generate from data:** create a compliant invoice from fields the user provides.
- **Human review:** render an XML invoice as a readable PDF for approval.

## More

- Product and tool overview: `https://www.invoicexml.com/mcp-server`
- API documentation: `https://www.invoicexml.com/docs`
- Source code (self-hosting): `https://github.com/InvoiceXML/invoicexml-mcp`
