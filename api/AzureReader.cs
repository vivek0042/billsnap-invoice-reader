using System.Text.Json;

namespace InvoiceReader.Api;

/// <summary>Reads a bill with Azure Document Intelligence's prebuilt invoice model.</summary>
public class AzureReader(HttpClient http, IConfiguration config)
{
    private readonly string? _endpoint = config["DocumentIntelligence:Endpoint"]?.TrimEnd('/');
    private readonly string? _key = config["DocumentIntelligence:Key"];

    public bool IsConfigured => !string.IsNullOrEmpty(_endpoint) && !string.IsNullOrEmpty(_key);

    public async Task<(InvoiceData Data, List<string> LowConfidence)> ReadAsync(byte[] file, string contentType, CancellationToken ct)
    {
        var url = $"{_endpoint}/documentintelligence/documentModels/prebuilt-invoice:analyze?api-version=2024-11-30&locale=en-IN"; // day-month-year dates
        using var start = new HttpRequestMessage(HttpMethod.Post, url) { Content = new ByteArrayContent(file) };
        start.Content.Headers.ContentType = new(contentType);
        start.Headers.Add("Ocp-Apim-Subscription-Key", _key);
        using var accepted = await http.SendAsync(start, ct);
        accepted.EnsureSuccessStatusCode();
        var operation = accepted.Headers.GetValues("Operation-Location").First();

        for (var attempt = 0; attempt < 45; attempt++)
        {
            await Task.Delay(1000, ct);
            using var poll = new HttpRequestMessage(HttpMethod.Get, operation);
            poll.Headers.Add("Ocp-Apim-Subscription-Key", _key);
            using var response = await http.SendAsync(poll, ct);
            response.EnsureSuccessStatusCode();
            using var json = JsonDocument.Parse(await response.Content.ReadAsStringAsync(ct));
            var status = json.RootElement.GetProperty("status").GetString();
            if (status == "succeeded") return Parse(json.RootElement);
            if (status == "failed") throw new HttpRequestException("The document could not be read.");
        }
        throw new HttpRequestException("Reading the document took too long.");
    }

    public static (InvoiceData, List<string>) Parse(JsonElement root)
    {
        var documents = root.GetProperty("analyzeResult").GetProperty("documents");
        if (documents.GetArrayLength() == 0) return (InvoiceData.Empty, []);
        var fields = documents[0].GetProperty("fields");
        var low = new List<string>();

        JsonElement? Field(JsonElement parent, string name, string? label = null)
        {
            if (!parent.TryGetProperty(name, out var f)) return null;
            if (label is not null && f.TryGetProperty("confidence", out var c) && c.GetDouble() < 0.8) low.Add(label);
            return f;
        }
        static string? Text(JsonElement? f) =>
            f is { } e && e.TryGetProperty("valueString", out var v) ? v.GetString()
            : f is { } x && x.TryGetProperty("content", out var c) ? c.GetString() : null;
        static decimal? Money(JsonElement? f) =>
            f is { } e && e.TryGetProperty("valueCurrency", out var v) ? v.GetProperty("amount").GetDecimal() : null;

        var date = Field(fields, "InvoiceDate", "date") is { } d && d.TryGetProperty("valueDate", out var dv)
            && DateOnly.TryParse(dv.GetString(), out var parsed) ? parsed : (DateOnly?)null;

        var items = new List<LineItem>();
        if (Field(fields, "Items") is { } list && list.TryGetProperty("valueArray", out var rows))
            foreach (var row in rows.EnumerateArray())
            {
                var o = row.GetProperty("valueObject");
                var quantity = Field(o, "Quantity") is { } q && q.TryGetProperty("valueNumber", out var n) ? n.GetDecimal() : 1;
                items.Add(new(Text(Field(o, "Description")) ?? "", quantity, Money(Field(o, "Amount")) ?? 0));
            }

        // The model often cuts a GSTIN short, so look for a complete one in the page text.
        // The first one on a bill is normally the seller's; it stays marked for checking if the model was unsure.
        var gstin = Text(Field(fields, "VendorTaxId", "gstin"));
        const string pattern = @"\b\d{2}[A-Z]{5}\d{4}[A-Z][1-9A-Z]Z[0-9A-Z]\b";
        if (gstin is null || !System.Text.RegularExpressions.Regex.IsMatch(gstin, pattern))
        {
            var page = root.GetProperty("analyzeResult").TryGetProperty("content", out var text) ? text.GetString() ?? "" : "";
            // Line by line with spaces removed, because a GSTIN is often read with a gap in it.
            var found = page.Split('\n')
                .Select(line => System.Text.RegularExpressions.Regex.Match(line.Replace(" ", ""), pattern.Replace(@"\b", "")))
                .FirstOrDefault(match => match.Success);
            if (found is not null)
            {
                gstin = found.Value;
                if (!low.Contains("gstin")) low.Add("gstin");
            }
        }

        return (new InvoiceData(
            Text(Field(fields, "VendorName", "vendor")),
            gstin,
            Text(Field(fields, "InvoiceId", "number")),
            date,
            Money(Field(fields, "TotalTax", "tax")),
            Money(Field(fields, "InvoiceTotal", "total")),
            items), low);
    }
}
