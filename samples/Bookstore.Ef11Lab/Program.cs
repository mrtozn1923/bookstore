using System.Globalization;
using Bookstore.Data;
using Bookstore.Data.Entities;
using Bookstore.Ef11Lab;
using Microsoft.Data.SqlClient;
using Microsoft.Data.SqlTypes;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Storage;

CultureInfo.CurrentCulture = CultureInfo.InvariantCulture;

var connectionString = Environment.GetEnvironmentVariable("ConnectionStrings__Bookstore")
    ?? "Server=localhost;Database=BookstoreDb;Trusted_Connection=True;TrustServerCertificate=True";

DbContextOptions<BookstoreContext> Options(params IInterceptor[] interceptors) =>
    new DbContextOptionsBuilder<BookstoreContext>()
        .UseSqlServer(connectionString)
        .AddInterceptors(interceptors)
        .Options;

string LabConnection(string suffix)
{
    var builder = new SqlConnectionStringBuilder(connectionString);
    builder.InitialCatalog += suffix;
    return builder.ConnectionString;
}

await using var db = new BookstoreContext(Options());

switch (args.FirstOrDefault())
{
    case "setup":
        await Seed.ResetAsync(db);
        Console.WriteLine("Database ready.");
        break;

    case "race":
        await using (var raceDb = new BookstoreContext(Options(new SplitQueryRace(connectionString))))
        {
            try
            {
                var customers = await raceDb.Customers
                    .Include(c => c.Orders)
                    .OrderBy(c => c.LastName)
                    .AsSplitQuery()
                    .ToListAsync();
                customers.ForEach(c => Console.WriteLine($"{c.FirstName} {c.LastName}: {c.Orders.Count} orders"));
            }
            catch (DbQueryConcurrencyException e)
            {
                Console.WriteLine($"{e.GetType().Name}: {e.Message}");
            }
        }
        break;

    case "joins":
        Show(db.Customers
            .Select(c => new
            {
                c.FirstName,
                Last = c.Orders.OrderByDescending(o => o.CreatedAt).FirstOrDefault()
            })
            .Select(x => new { x.FirstName, x.Last!.OrderNumber, x.Last.TotalAmount }));
        Show(db.OrderItems
            .GroupBy(i => i.OrderId)
            .Select(g => new { OrderId = g.Key, Newest = g.Max(i => i.Book.PublishedOn) }));
        Show(db.OrderItems
            .GroupBy(i => i.OrderId)
            .Select(g => g.OrderByDescending(i => i.UnitPrice).First())
            .Select(i => new { i.OrderId, i.Book.Title, i.UnitPrice }));
        break;

    case "supplier":
        db.SupplierPrices.AddRange(
            new SupplierPrice { Isbn = "9780441172719", Title = "Dune", Cost = 11.20m },
            new SupplierPrice { Isbn = "9780141439587", Title = "Emma", Cost = 5.40m },
            new SupplierPrice { Isbn = "9780618640157", Title = "The Lord of the Rings", Cost = 21.00m });
        await db.SaveChangesAsync();

        Show(db.Books
            .FullJoin(
                db.SupplierPrices,
                b => b.Isbn,
                s => s.Isbn,
                (b, s) => new
                {
                    Catalog = b == null ? null : b.Title,
                    Supplier = s == null ? null : s.Title,
                    Cost = s == null ? (decimal?)null : s.Cost
                })
            .Where(x => x.Catalog == null || x.Supplier == null));

        var dune = await db.SupplierPrices.SingleAsync(s => s.Isbn == "9780441172719");
        await Task.Delay(TimeSpan.FromSeconds(2));
        dune.Cost = 12.10m;
        await db.SaveChangesAsync();
        Show(db.SupplierPrices
            .TemporalAll()
            .Where(s => s.Isbn == "9780441172719")
            .OrderBy(s => s.ValidFrom)
            .Select(s => new { s.Cost, s.ValidFrom, s.ValidTo }));
        break;

    case "payments":
        await using (var lab = await CreateLabAsync())
        {
            lab.Payments.AddRange(
                new CardPayment { Amount = 41.99m, LastFourDigits = "4242", Payer = new Payer { Name = "Ada Lovelace", City = "London" } },
                new BankTransferPayment { Amount = 390.00m, Reference = "PO-1024", Payer = new Payer { Name = "Grace Hopper", City = "New York" } });
            await lab.SaveChangesAsync();
            lab.ChangeTracker.Clear();

            var byValue = lab.Payments.Where(p => p.Payer.City == "London");
            Console.WriteLine(byValue.ToQueryString());
            foreach (var payment in await byValue.ToListAsync())
            {
                Console.WriteLine($"  {payment.GetType().Name}: {payment.Payer.Name}, {payment.Amount}");
            }

            var byContains = lab.Payments.Where(p => EF.Functions.JsonContains(p.Payer, "London", "$.City") == 1);
            Console.WriteLine(byContains.ToQueryString());
            Console.WriteLine($"  {await byContains.CountAsync()} payment(s)");
        }
        break;

    case "vector":
        await using (var lab = await CreateLabAsync())
        {
            lab.BookSummaries.AddRange(
                new BookSummary { Title = "Dune", Embedding = new(new float[] { 0.9f, 0.1f, 0.2f }) },
                new BookSummary { Title = "Emma", Embedding = new(new float[] { 0.1f, 0.9f, 0.1f }) },
                new BookSummary { Title = "Pride and Prejudice", Embedding = new(new float[] { 0.1f, 0.8f, 0.3f }) });
            await lab.SaveChangesAsync();
            lab.ChangeTracker.Clear();

            Console.WriteLine(lab.BookSummaries.OrderBy(b => b.Title).ToQueryString());
            var first = await lab.BookSummaries.OrderBy(b => b.Title).FirstAsync();
            Console.WriteLine($"  {first.Title}: IsNull = {first.Embedding.IsNull}, Length = {first.Embedding.Length}");

            var queryVector = new SqlVector<float>(new float[] { 0.1f, 0.9f, 0.2f });
            var nearest = await lab.BookSummaries
                .OrderBy(b => EF.Functions.VectorDistance("cosine", b.Embedding, queryVector))
                .Select(b => b.Title)
                .Take(2)
                .ToListAsync();
            Console.WriteLine($"  exact: {string.Join(", ", nearest)}");

            var approximate = lab.BookSummaries
                .VectorSearch(b => b.Embedding, queryVector, "cosine")
                .OrderBy(r => r.Distance)
                .Take(2)
                .WithApproximate();
            Console.WriteLine(approximate.ToQueryString());
            try
            {
                await approximate.ToListAsync();
            }
            catch (SqlException e)
            {
                Console.WriteLine($"  Msg {e.Number}: {e.Message}");
            }
        }
        break;

    case "vector-index":
        await using (var indexed = new IndexedLabContext(
            new DbContextOptionsBuilder<IndexedLabContext>()
                .UseSqlServer(LabConnection("_LabIndexed"), o => o.UseCompatibilityLevel(170)).Options))
        {
            await indexed.Database.EnsureDeletedAsync();
            await CreateWithPreviewFeaturesAsync(indexed);
            indexed.BookSummaries.Add(new BookSummary { Title = "Dune", Embedding = new(new float[] { 0.9f, 0.1f, 0.2f }) });
            try
            {
                await indexed.SaveChangesAsync();
            }
            catch (DbUpdateException e) when (e.InnerException is SqlException inner)
            {
                Console.WriteLine($"  Msg {inner.Number}: {inner.Message}");
            }
        }
        break;

    default:
        Console.WriteLine("Usage: setup | race | joins | supplier | payments | vector | vector-index");
        break;
}

void Show<T>(IQueryable<T> query)
{
    Console.WriteLine(query.ToQueryString());
    foreach (var row in query.ToList())
    {
        Console.WriteLine($"  {row}");
    }
    Console.WriteLine();
}

async Task<LabContext> CreateLabAsync()
{
    var lab = new LabContext(new DbContextOptionsBuilder<LabContext>()
        .UseSqlServer(LabConnection("_Lab"), o => o.UseCompatibilityLevel(170)).Options);
    await lab.Database.EnsureDeletedAsync();
    await lab.Database.EnsureCreatedAsync();
    return lab;
}

// Vector indexes are a preview feature on SQL Server 2025, so the switch must be on before the index is created.
static async Task CreateWithPreviewFeaturesAsync(DbContext context)
{
    var creator = context.GetService<IRelationalDatabaseCreator>();
    await creator.CreateAsync();
    await context.Database.ExecuteSqlAsync($"ALTER DATABASE SCOPED CONFIGURATION SET PREVIEW_FEATURES = ON");
    await creator.CreateTablesAsync();
}
