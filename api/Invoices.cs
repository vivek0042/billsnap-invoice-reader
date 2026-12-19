using System.Text.Json;
using System.Text.RegularExpressions;
using Microsoft.EntityFrameworkCore;

namespace InvoiceReader.Api;

public record LineItem(string Description, decimal Quantity, decimal Amount);

/// <summary>The fields read from a bill. Everything is editable by the reviewer.</summary>
public record InvoiceData(
    string? Vendor, string? Gstin, string? Number, DateOnly? Date,
    decimal? Tax, decimal? Total, List<LineItem> Items)
{
    public static InvoiceData Empty => new(null, null, null, null, null, null, []);
}

public class Invoice
{
    public int Id { get; set; }
    /// <summary>Random visitor id from a cookie. Every query is filtered by it.</summary>
    public string Owner { get; set; } = "";
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    public string FileName { get; set; } = "";
    public string ContentType { get; set; } = "";
    public byte[] File { get; set; } = [];
    public string DataJson { get; set; } = "";
    public string LowConfidenceJson { get; set; } = "[]";
    public string Source { get; set; } = ""; // "ai", "sample" or "manual"
    public bool Approved { get; set; }

    [System.ComponentModel.DataAnnotations.Schema.NotMapped]
    public InvoiceData Data
    {
        get => JsonSerializer.Deserialize<InvoiceData>(DataJson) ?? InvoiceData.Empty;
        set => DataJson = JsonSerializer.Serialize(value);
    }
}

/// <summary>One row per upload, kept apart from invoices so deleting a bill does not reset the limit.</summary>
public class Upload
{
    public int Id { get; set; }
    public string Owner { get; set; } = "";
    public DateTime At { get; set; }
}

public class Db(DbContextOptions<Db> options) : DbContext(options)
{
    public DbSet<Invoice> Invoices => Set<Invoice>();
    public DbSet<Upload> Uploads => Set<Upload>();
}

public static partial class Checks
{
    [GeneratedRegex("^[0-9]{2}[A-Z]{5}[0-9]{4}[A-Z][1-9A-Z]Z[0-9A-Z]$")]
    private static partial Regex GstinFormat();

    /// <summary>Problems a person should look at before approving.</summary>
    public static List<string> For(InvoiceData d, IEnumerable<InvoiceData> others)
    {
        var warnings = new List<string>();
        if (string.IsNullOrWhiteSpace(d.Vendor)) warnings.Add("Vendor name is missing.");
        if (string.IsNullOrWhiteSpace(d.Number)) warnings.Add("Invoice number is missing.");
        if (d.Date is null) warnings.Add("Invoice date is missing.");
        if (d.Total is null) warnings.Add("Total is missing.");

        if (d.Total is { } total && d.Items.Count > 0)
        {
            var expected = d.Items.Sum(i => i.Amount) + (d.Tax ?? 0);
            if (Math.Abs(expected - total) > 1)
                warnings.Add($"Items plus tax come to {expected:0.00}, but the total says {total:0.00}.");
        }

        if (!string.IsNullOrWhiteSpace(d.Gstin) && !GstinFormat().IsMatch(d.Gstin))
            warnings.Add("GSTIN does not have a valid format.");

        if (!string.IsNullOrWhiteSpace(d.Number) && others.Any(o =>
                string.Equals(o.Number, d.Number, StringComparison.OrdinalIgnoreCase) &&
                string.Equals(o.Vendor, d.Vendor, StringComparison.OrdinalIgnoreCase)))
            warnings.Add("Possible duplicate: this vendor and invoice number already exist.");

        return warnings;
    }
}
