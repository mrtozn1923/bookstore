// The 8.12 methods are experimental in StackExchange.Redis 3.6.0: their shape may still change
#pragma warning disable SER011
using System.Diagnostics;
using StackExchange.Redis;

namespace Bookstore.RedisLab;

// Post 16: set member expiration, ZMOVE, BLESS and compressed bitmaps (Redis 8.12+)
public static class Redis812Demo
{
    private const string Due = "bookstore:reservations:due";
    private const string Processing = "bookstore:reservations:processing";
    private const string Stream = "bookstore:orders:events";

    // 8 workers claim 1,000 overdue reservations: two commands versus one ZMOVE
    public static async Task ClaimAsync(string connectionString)
    {
        await using ConnectionMultiplexer mux = await ConnectionMultiplexer.ConnectAsync(connectionString);
        IDatabase db = mux.GetDatabase();
        await RunAsync("ZRANGE + ZREM", async now =>
        {
            RedisValue[] batch = await db.SortedSetRangeByScoreAsync(Due, double.NegativeInfinity, now, take: 50);
            if (batch.Length > 0)
            {
                await db.SortedSetAddAsync(Processing, [.. batch.Select(id => new SortedSetEntry(id, now))]);
                await db.SortedSetRemoveAsync(Due, batch);
            }
            return batch;
        });
        await RunAsync("ZMOVE", async now =>
        {
            // null (not an empty array) when no member was moved
            SortedSetEntry[]? batch = await db.SortedSetMoveByScoreAsync(Due, Processing, double.NegativeInfinity, now, count: 50);
            return batch is null ? [] : [.. batch.Select(entry => entry.Element)];
        });

        async Task RunAsync(string name, Func<long, Task<RedisValue[]>> claimAsync)
        {
            long now = DateTimeOffset.UtcNow.ToUnixTimeSeconds();
            await db.KeyDeleteAsync([Due, Processing]);
            await db.SortedSetAddAsync(Due, [.. Enumerable.Range(1, 1_000).Select(i => new SortedSetEntry($"order-{i}", now - i))]);

            RedisValue[][] perWorker = await Task.WhenAll(Enumerable.Range(1, 8).Select(async _ =>
            {
                List<RedisValue> claimed = [];
                while (await claimAsync(now) is { Length: > 0 } batch)
                {
                    claimed.AddRange(batch);
                }
                return claimed.ToArray();
            }));
            RedisValue[] all = [.. perWorker.SelectMany(claimed => claimed)];
            Console.WriteLine($"{name,-14} claimed {all.Length,5:N0} times, distinct reservations {all.Distinct().Count():N0}, " +
                              $"processed more than once {all.GroupBy(id => id).Count(g => g.Count() > 1):N0}");
        }
    }

    // 100,000 members expire at the same moment: which commands still see them?
    public static async Task ExpiredMembersAsync(string connectionString)
    {
        await using ConnectionMultiplexer mux = await ConnectionMultiplexer.ConnectAsync(connectionString);
        IDatabase db = mux.GetDatabase();
        RedisKey key = "bookstore:viewers:{9780441013593}";
        await db.KeyDeleteAsync(key);
        await db.SetAddAsync(key, "customer-0");
        DateTime expireAt = DateTime.UtcNow.AddSeconds(3);
        foreach (int[] chunk in Enumerable.Range(1, 100_000).Chunk(5_000))
        {
            await db.SetAddAsync(key, [.. chunk.Select(id => (RedisValue)$"customer-{id}")], new Expiration(expireAt));  // SADDEX
        }
        Console.WriteLine($"before: SCARD {await db.SetLengthAsync(key):N0}, memory {await MemoryAsync(db, key):N0} bytes, " +
                          $"encoding={await db.ExecuteAsync("OBJECT", "ENCODING", key)}");
        await Task.Delay(expireAt - DateTime.UtcNow + TimeSpan.FromMilliseconds(5));
        for (int i = 0; i < 4; i++)
        {
            Task<long> card = db.SetLengthAsync(key);
            Task<bool> contains = db.SetContainsAsync(key, "customer-100000");
            Task<RedisValue[]> members = db.SetMembersAsync(key);
            await Task.WhenAll(card, contains, members);
            Console.WriteLine($"+{(DateTime.UtcNow - expireAt).TotalMilliseconds,5:F0} ms: SCARD {card.Result,7:N0}, SMEMBERS {members.Result.Length:N0}, " +
                              $"SISMEMBER customer-100000 {contains.Result}");
            await Task.Delay(400);
        }
    }

    // The eviction experiment of post 12 again: allkeys-lru, with and without a blessed stream
    public static async Task BlessAsync(string connectionString)
    {
        await using ConnectionMultiplexer mux = await ConnectionMultiplexer.ConnectAsync(connectionString + ",allowAdmin=true");
        IDatabase db = mux.GetDatabase();
        IServer server = mux.GetServers()[0];
        string value = new('x', 1000);
        await server.ConfigSetAsync("maxmemory-policy", "allkeys-lru");
        foreach (bool blessed in new[] { false, true })
        {
            await server.ConfigSetAsync("maxmemory", "0");
            await server.FlushDatabaseAsync();
            await server.ConfigSetAsync("maxmemory", "20mb");
            await server.ExecuteAsync("CONFIG", "RESETSTAT");
            for (int i = 0; i < 1_000; i++)
            {
                await db.StreamAddAsync(Stream, [new("orderId", i), new("isbn", "9780441013593")]);
            }
            if (blessed)
            {
                await db.KeyBlessAsync(Stream, BlessFlags.NoEvict);                                       // BLESS SET key NO-EVICT
            }
            for (int i = 0; i < 50_000; i++)
            {
                await db.StringSetAsync($"bookstore:cache:book:{i}", value);
            }
            Console.WriteLine($"blessed={blessed}: cache keys written 50,000, evicted_keys {await InfoAsync(server, "stats", "evicted_keys")}, " +
                              $"stream exists {await db.KeyExistsAsync(Stream)}, blessed_keys {await InfoAsync(server, "stats", "blessed_keys")}, " +
                              $"used_memory {await InfoAsync(server, "memory", "used_memory_human")}");
        }

        // The blessed stream itself keeps growing: nothing left to evict in the end
        long events = 0;
        try
        {
            for (; events < 100_000; events++)
            {
                await db.StreamAddAsync(Stream, [new("orderId", events), new("note", value)]);
            }
        }
        catch (RedisServerException ex)
        {
            Console.WriteLine($"after {events:N0} more events of 1 KB: {ex.Message}");
            Console.WriteLine($"  keys left {await server.DatabaseSizeAsync()}, used_memory {await InfoAsync(server, "memory", "used_memory_human")}, maxmemory 20mb");
        }
        await server.ConfigSetAsync("maxmemory", "0");
        await server.ConfigSetAsync("maxmemory-policy", "noeviction");
        await server.FlushDatabaseAsync();
    }

    // The same visits as post 07, stored as a string bitmap and as a compressed bitmap
    public static async Task RoaringAsync(string connectionString)
    {
        await using ConnectionMultiplexer mux = await ConnectionMultiplexer.ConnectAsync(connectionString + ",allowAdmin=true");
        IDatabase db = mux.GetDatabase();
        IServer server = mux.GetServers()[0];
        await server.FlushDatabaseAsync();
        (string Name, int Visits, int From, int To, bool Sequential)[] shapes =
        [
            ("dense ids, 1..50,000", 20_000, 1, 50_001, false),
            ("one block, 1..1,000,000 all set", 1_000_000, 1, 1_000_001, true),
            ("sparse ids, 1..100,000,000", 20_000, 1, 100_000_001, false)
        ];
        foreach ((string name, int visits, int from, int to, bool sequential) in shapes)
        {
            Random random = new(42);
            int[] ids = sequential ? [.. Enumerable.Range(from, visits)] : [.. Enumerable.Range(0, visits).Select(_ => random.Next(from, to))];
            Console.WriteLine(name);
            foreach (string roaring in new[] { "no", "yes" })
            {
                await server.ConfigSetAsync("bitmap-default-roaring", roaring);
                RedisKey key = $"bookstore:active:roaring-{roaring}";
                await db.KeyDeleteAsync(key);
                foreach (int[] chunk in ids.Chunk(10_000))
                {
                    await Task.WhenAll(chunk.Select(id => db.StringSetBitAsync(key, id, true)));
                }
                await server.ConfigResetStatisticsAsync();
                long count = 0;
                for (int i = 0; i < 100; i++)
                {
                    count = await db.StringBitCountAsync(key);
                }
                string stat = await InfoAsync(server, "commandstats", "cmdstat_bitcount");
                Console.WriteLine($"  {await db.KeyTypeAsync(key),-8} {await db.ExecuteAsync("OBJECT", "ENCODING", key),-15} {await MemoryAsync(db, key),12:N0} bytes  " +
                                  $"BITCOUNT {count,9:N0} in {stat.Split(',').First(p => p.StartsWith("usec_per_call")).Split('=')[1],8} µs");
            }
        }
        await server.ConfigSetAsync("bitmap-default-roaring", "no");

        // Who was active? The first three customers above 50,000,000 in the sparse day
        long[] page = await db.StringBitPositionsAsync("bookstore:active:roaring-yes", true, 50_000_000, -1, StringIndexType.Bit, 3);
        Console.WriteLine($"BITRANGEINTARRAY key 50000000 -1 BIT LIMIT 3: {string.Join(", ", page)}");
    }

    // One slow script and one slow big read: total time and CPU time in SLOWLOG
    public static async Task SlowlogCpuAsync(string connectionString)
    {
        await using ConnectionMultiplexer mux = await ConnectionMultiplexer.ConnectAsync(connectionString + ",allowAdmin=true,name=report-job");
        IDatabase db = mux.GetDatabase();
        IServer server = mux.GetServers()[0];
        await server.SlowlogResetAsync();
        await db.ScriptEvaluateAsync("local n = 0 for i = 1, 100000000 do n = n + 1 end return n");
        foreach (CommandTrace trace in await server.SlowlogGetAsync(5))
        {
            Console.WriteLine($"{trace.Arguments[0]}: duration {trace.Duration.TotalMilliseconds:F1} ms, cpu {trace.CpuTime?.TotalMilliseconds:F1} ms");
        }
    }

    private static async Task<long> MemoryAsync(IDatabase db, RedisKey key) => (long)await db.ExecuteAsync("MEMORY", "USAGE", key, "SAMPLES", 0);

    private static async Task<string> InfoAsync(IServer server, string section, string key) =>
        (await server.InfoAsync(section)).SelectMany(g => g).First(p => p.Key == key).Value;
}
