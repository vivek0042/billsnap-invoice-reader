# BillSnap: AI invoice reader

Upload a bill (JPG, PNG or PDF), check the fields next to the original, approve it, and see spending by vendor
and month. Built with React, ASP.NET Core (.NET 10), SQLite and Azure Document Intelligence.

## Features
- Reads vendor, GSTIN, invoice number, date, GST, total and line items with Azure's prebuilt invoice model
- Tuned for Indian bills: day-month-year dates, and a fallback that finds a full GSTIN in the page text
- Marks low-confidence fields for checking
- Warns when items plus tax do not match the total, the GSTIN format is wrong or a bill looks like a duplicate
- Export to CSV, protected against spreadsheet formula injection
- Demo safety: each browser sees only its own bills, uploads are capped per day, bills are removed after a day

## Run it
```bash
cd web && npm install && npm run build   # builds into api/wwwroot
cd ../api && dotnet run --urls http://localhost:5120
```
Without an Azure key the app still runs: try the sample bills, or type the fields yourself.

To switch on AI reading, set `DocumentIntelligence__Endpoint` and `DocumentIntelligence__Key` as environment
variables. Never commit them.

## Limits
There is no login, so this is a demo and not a place for real business data. The sample bills are made up.
Extraction is not perfect, which is why every bill has a review screen.
