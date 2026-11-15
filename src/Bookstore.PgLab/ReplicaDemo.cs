using System.Diagnostics;
using System.Globalization;
using Npgsql;
using NpgsqlTypes;

namespace Bookstore.PgLab;

public static class ReplicaDemo
{
    // Write on the primary, then read the same row on a lagging standby with and without WAIT FOR LSN (PostgreSQL 19)
    public static async Task ReadYourWritesAsync(string primaryConnectionString, string standbyConnectionString)
    {
        await using NpgsqlDataSource primary = NpgsqlDataSource.Create(primaryConnectionString);
        await using NpgsqlDataSource standby = NpgsqlDataSource.Create(standbyConnectionString);

        decimal newPrice;
        NpgsqlLogSequenceNumber commitLsn;
        await using (NpgsqlConnection connection = await primary.OpenConnectionAsync())
        {
            await using NpgsqlCommand update = new(
                "UPDATE books SET price = price + 1 WHERE book_id = 2 RETURNING price", connection);
            newPrice = (decimal)(await update.ExecuteScalarAsync())!;
            // the UPDATE has committed (autocommit), so the current WAL position is at or after its commit record
            await using NpgsqlCommand lsn = new("SELECT pg_current_wal_lsn()", connection);
            commitLsn = (NpgsqlLogSequenceNumber)(await lsn.ExecuteScalarAsync())!;
        }
        Console.WriteLine($"primary: price = {Format(newPrice)}, commit LSN {commitLsn}");

        await using NpgsqlConnection replica = await standby.OpenConnectionAsync();
        Console.WriteLine($"standby, no wait: price = {Format(await ReadPriceAsync(replica))}");

        Stopwatch stopwatch = Stopwatch.StartNew();
        // WAIT is a utility command and takes no parameters; the LSN comes from the server, not from user input
        await using (NpgsqlCommand wait = new(
            $"WAIT FOR LSN '{commitLsn}' WITH (TIMEOUT '10s', NO_THROW)", replica))
        {
            string? status = (string?)await wait.ExecuteScalarAsync();
            Console.WriteLine($"standby, WAIT FOR LSN: {status} after {stopwatch.ElapsedMilliseconds} ms");
        }
        Console.WriteLine($"standby, after wait: price = {Format(await ReadPriceAsync(replica))}");
    }

    private static async Task<decimal> ReadPriceAsync(NpgsqlConnection connection)
    {
        await using NpgsqlCommand read = new("SELECT price FROM books WHERE book_id = 2", connection);
        return (decimal)(await read.ExecuteScalarAsync())!;
    }

    private static string Format(decimal value) => value.ToString(CultureInfo.InvariantCulture);
}
