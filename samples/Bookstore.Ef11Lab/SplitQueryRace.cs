using System.Data.Common;
using Bookstore.Data;
using Bookstore.Data.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;

namespace Bookstore.Ef11Lab;

// Simulates another request that saves a new customer and order between the two commands of a split query.
public sealed class SplitQueryRace(string connectionString) : DbCommandInterceptor
{
    private int _commands;

    public override async ValueTask<InterceptionResult<DbDataReader>> ReaderExecutingAsync(
        DbCommand command,
        CommandEventData eventData,
        InterceptionResult<DbDataReader> result,
        CancellationToken cancellationToken = default)
    {
        if (++_commands == 2)
        {
            await using var other = new BookstoreContext(
                new DbContextOptionsBuilder<BookstoreContext>().UseSqlServer(connectionString).Options);
            other.Orders.Add(new Order
            {
                RequestId = Guid.NewGuid(),
                CreatedAt = DateTime.UtcNow,
                Subtotal = 9.90m,
                Customer = new Customer { FirstName = "Edsger", LastName = "Dijkstra", Email = "edsger@example.com" }
            });
            await other.SaveChangesAsync(cancellationToken);
        }

        return result;
    }
}
