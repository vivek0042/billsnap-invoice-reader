using System.Globalization;
using System.Text;
using InvoiceReader.Api;
using Microsoft.EntityFrameworkCore;

var builder = WebApplication.CreateBuilder(args);
builder.Services.AddDbContext<Db>(o => o.UseSqlite(builder.Configuration.GetConnectionString("Invoices") ?? "Data Source=invoices.db"));
builder.Services.AddHttpClient<AzureReader>();
builder.WebHost.ConfigureKestrel(o => o.Limits.MaxRequestBodySize = 5 * 1024 * 1024);
var app = builder.Build();

// The free AI tier has a monthly page limit, so uploads are capped per visitor and for everyone together.
var perVisitor = app.Configuration.GetValue("Limits:PerVisitorPerDay", 5);
var perDay = app.Configuration.GetValue("Limits:EveryonePerDay", 15);
var uploadGate = new SemaphoreSlim(1, 1);

using (var scope = app.Services.CreateScope())
    scope.ServiceProvider.GetRequiredService<Db>().Database.EnsureCreated();

app.UseDefaultFiles();
app.UseStaticFiles();

const int MaxBytes = 4 * 1024 * 1024; // the free Azure tier's limit
string[] allowed = ["image/jpeg", "image/png", "application/pdf"];

static object View(Invoice i, IEnumerable<Invoice> all) => new
{
    i.Id, i.FileName, i.ContentType, i.Source, i.Approved, i.Data,
    LowConfidence = System.Text.Json.JsonSerializer.Deserialize<List<string>>(i.LowConfidenceJson),
    Warnings = Checks.For(i.Data, all.Where(o => o.Id != i.Id).Select(o => o.Data)),
};

static string Owner(HttpContext http) => (string)http.Items["visitor"]!;

// One visitor's invoices, without the file bytes, which are only needed by the file endpoint.
static Task<List<Invoice>> All(Db db, HttpContext http)
{
    var owner = Owner(http);
    return db.Invoices.AsNoTracking().Where(i => i.Owner == owner).OrderByDescending(i => i.Id)
        .Select(i => new Invoice
        {
            Id = i.Id, FileName = i.FileName, ContentType = i.ContentType, Source = i.Source,
            Approved = i.Approved, DataJson = i.DataJson, LowConfidenceJson = i.LowConfidenceJson,
        }).ToListAsync();
}

// No login: each browser gets a random id and can only see what it uploaded. Bills are removed after a day.
app.Use(async (http, next) =>
{
    if (http.Request.Path.StartsWithSegments("/api"))
    {
        var visitor = http.Request.Cookies["visitor"];
        if (!Guid.TryParseExact(visitor, "N", out _))
        {
            visitor = Guid.NewGuid().ToString("N");
            http.Response.Cookies.Append("visitor", visitor, new CookieOptions
            {
                HttpOnly = true, SameSite = SameSiteMode.Strict, Secure = http.Request.IsHttps, MaxAge = TimeSpan.FromDays(1),
            });
        }
        http.Items["visitor"] = visitor!;
        var cutoff = DateTime.UtcNow.AddDays(-1);
        var db = http.RequestServices.GetRequiredService<Db>();
        await db.Invoices.Where(i => i.CreatedAt < cutoff).ExecuteDeleteAsync();
        await db.Uploads.Where(u => u.At < cutoff).ExecuteDeleteAsync();
    }
    await next();
});

var api = app.MapGroup("/api");

async Task<IResult?> OverLimit(Db db, string owner)
{
    await uploadGate.WaitAsync();
    try
    {
        if (await db.Uploads.CountAsync(u => u.Owner == owner) >= perVisitor)
            return Results.Json(new { message = $"This demo allows {perVisitor} uploads a day. Please try again tomorrow." }, statusCode: 429);
        if (await db.Uploads.CountAsync() >= perDay)
            return Results.Json(new { message = "The demo has reached today's limit. Please try again tomorrow." }, statusCode: 429);
        db.Uploads.Add(new Upload { Owner = owner, At = DateTime.UtcNow });
        await db.SaveChangesAsync();
        return null;
    }
    finally { uploadGate.Release(); }
}

api.MapGet("/status", (AzureReader reader) => new { ai = reader.IsConfigured });

api.MapGet("/invoices", async (Db db, HttpContext http) =>
{
    var all = await All(db, http);
    return all.Select(i => View(i, all));
});

api.MapPost("/invoices", async (IFormFile file, Db db, AzureReader reader, HttpContext http, CancellationToken ct) =>
{
    if (file.Length is 0 or > MaxBytes) return Results.BadRequest(new { message = "Choose a file of up to 4 MB." });
    if (!allowed.Contains(file.ContentType)) return Results.BadRequest(new { message = "Only JPG, PNG or PDF files are accepted." });

    if (await OverLimit(db, Owner(http)) is { } refused) return refused;

    using var buffer = new MemoryStream();
    await file.CopyToAsync(buffer, ct);
    var invoice = new Invoice { Owner = Owner(http), FileName = Path.GetFileName(file.FileName), ContentType = file.ContentType, File = buffer.ToArray(), Source = "manual" };
    invoice.Data = InvoiceData.Empty;

    // Without an Azure key nothing is guessed: the reviewer types the fields in.
    if (reader.IsConfigured)
    {
        try
        {
            var (data, low) = await reader.ReadAsync(invoice.File, invoice.ContentType, ct);
            invoice.Data = data;
            invoice.LowConfidenceJson = System.Text.Json.JsonSerializer.Serialize(low);
            invoice.Source = "ai";
        }
        catch (HttpRequestException e)
        {
            app.Logger.LogWarning(e, "Reading failed");
            return Results.Json(new { message = "The AI reader failed. Try again." }, statusCode: 502);
        }
    }
    db.Invoices.Add(invoice);
    await db.SaveChangesAsync(ct);
    return Results.Ok(new { invoice.Id });
}).DisableAntiforgery();

api.MapPost("/samples", async (Db db, HttpContext http) =>
{
    var owner = Owner(http);
    if (await db.Invoices.AnyAsync(i => i.Owner == owner && i.Source == "sample")) return Results.Ok();
    foreach (var data in Samples.All)
        db.Invoices.Add(new Invoice { Owner = owner, FileName = $"{data.Number!.Replace('/', '-')}.svg", ContentType = "image/svg+xml", File = Samples.Draw(data), Source = "sample", Data = data });
    await db.SaveChangesAsync();
    return Results.Ok();
});

api.MapGet("/invoices/{id:int}/file", async (int id, Db db, HttpContext http) =>
{
    var owner = Owner(http);
    var invoice = await db.Invoices.FirstOrDefaultAsync(i => i.Id == id && i.Owner == owner);
    if (invoice is null) return Results.NotFound();
    http.Response.Headers.XContentTypeOptions = "nosniff";
    http.Response.Headers.CacheControl = "private, no-store";
    return Results.File(invoice.File, invoice.ContentType);
});

api.MapPut("/invoices/{id:int}", async (int id, Update body, Db db, HttpContext http) =>
{
    var owner = Owner(http);
    var invoice = await db.Invoices.FirstOrDefaultAsync(i => i.Id == id && i.Owner == owner);
    if (invoice is null) return Results.NotFound();
    invoice.Data = body.Data;
    invoice.Approved = body.Approved;
    invoice.LowConfidenceJson = "[]"; // a person has now checked the fields
    await db.SaveChangesAsync();
    return Results.Ok();
});

api.MapDelete("/invoices/{id:int}", async (int id, Db db, HttpContext http) =>
{
    var owner = Owner(http);
    return await db.Invoices.Where(i => i.Id == id && i.Owner == owner).ExecuteDeleteAsync() == 0 ? Results.NotFound() : Results.Ok();
});

api.MapGet("/export.csv", async (Db db, HttpContext http) =>
{
    // Quote every value, and stop spreadsheet programs running a value as a formula.
    static string Cell(object? value)
    {
        var s = Convert.ToString(value, CultureInfo.InvariantCulture) ?? "";
        if (s.Length > 0 && "=+-@\t\r".Contains(s[0])) s = "'" + s;
        return $"\"{s.Replace("\"", "\"\"")}\"";
    }
    var csv = new StringBuilder("Vendor,GSTIN,Invoice number,Date,Tax,Total,Approved\n");
    foreach (var i in await All(db, http))
    {
        var d = i.Data;
        csv.AppendLine(string.Join(',', new object?[] { d.Vendor, d.Gstin, d.Number, d.Date?.ToString("yyyy-MM-dd"), d.Tax, d.Total, i.Approved ? "yes" : "no" }.Select(Cell)));
    }
    return Results.File(Encoding.UTF8.GetPreamble().Concat(Encoding.UTF8.GetBytes(csv.ToString())).ToArray(), "text/csv", "invoices.csv");
});

app.Run();

record Update(InvoiceData Data, bool Approved);
