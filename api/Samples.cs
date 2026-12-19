using System.Globalization;
using System.Security;
using System.Text;

namespace InvoiceReader.Api;

/// <summary>Made-up bills, so the app can be tried without any real documents or an Azure key.</summary>
public static class Samples
{
    private static InvoiceData Bill(string vendor, string gstin, string number, DateOnly date, decimal? total, params LineItem[] items)
    {
        var sum = items.Sum(i => i.Amount);
        var tax = Math.Round(sum * 0.18m, 2);
        return new(vendor, gstin, number, date, tax, total ?? sum + tax, [.. items]);
    }

    public static IReadOnlyList<InvoiceData> All { get; } =
    [
        Bill("Shakti Electricals", "24ABCDE1234F1Z5", "SE-1042", new(2026, 10, 6), null,
            new("LED panel light 18W", 20, 7000), new("Copper wire 90m", 4, 6400)),
        Bill("Navkar Packaging", "24PQRSX5678K1Z2", "NP/26-27/311", new(2026, 11, 14), null,
            new("Corrugated box 12x10", 500, 9000), new("BOPP tape", 72, 2880)),
        // The printed total is deliberately wrong, to show the warning.
        Bill("Umiya Stationery", "24LMNOP4321Q1Z9", "US-778", new(2026, 12, 2), 6500,
            new("A4 paper ream", 15, 4200), new("Box file", 30, 1500)),
    ];

    public static byte[] Draw(InvoiceData d)
    {
        static string E(string? s) => SecurityElement.Escape(s ?? "") ?? "";
        static string M(decimal? v) => (v ?? 0).ToString("N2", CultureInfo.InvariantCulture);
        var svg = new StringBuilder("""<svg xmlns="http://www.w3.org/2000/svg" viewBox="0 0 600 760" font-family="Arial" font-size="15"><rect width="600" height="760" fill="#fff"/>""");
        void Text(int x, int y, string s, string extra = "") => svg.Append($"<text x=\"{x}\" y=\"{y}\" {extra}>{E(s)}</text>");

        Text(40, 60, d.Vendor!, "font-size=\"26\" font-weight=\"bold\"");
        Text(40, 86, $"GSTIN: {d.Gstin}");
        Text(560, 60, "TAX INVOICE", "text-anchor=\"end\" font-weight=\"bold\"");
        Text(560, 86, $"No: {d.Number}", "text-anchor=\"end\"");
        Text(560, 108, $"Date: {d.Date:dd-MM-yyyy}", "text-anchor=\"end\"");
        Text(40, 170, "Item", "font-weight=\"bold\"");
        Text(420, 170, "Qty", "text-anchor=\"end\" font-weight=\"bold\"");
        Text(560, 170, "Amount", "text-anchor=\"end\" font-weight=\"bold\"");
        var y = 205;
        foreach (var i in d.Items)
        {
            Text(40, y, i.Description);
            Text(420, y, i.Quantity.ToString(CultureInfo.InvariantCulture), "text-anchor=\"end\"");
            Text(560, y, M(i.Amount), "text-anchor=\"end\"");
            y += 32;
        }
        Text(420, y + 40, "GST 18%", "text-anchor=\"end\"");
        Text(560, y + 40, M(d.Tax), "text-anchor=\"end\"");
        Text(420, y + 74, "Total (INR)", "text-anchor=\"end\" font-weight=\"bold\"");
        Text(560, y + 74, M(d.Total), "text-anchor=\"end\" font-weight=\"bold\"");
        Text(40, 720, "Sample document with made-up data", "fill=\"#888\" font-size=\"12\"");
        return Encoding.UTF8.GetBytes(svg.Append("</svg>").ToString());
    }
}
