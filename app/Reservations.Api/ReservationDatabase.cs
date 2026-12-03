using Microsoft.Data.Sqlite;

namespace Reservations.Api;

public sealed class ReservationDatabase(string connectionString)
{
    public void Initialize()
    {
        using var connection = Open();
        using var command = Command(connection, null, """
            PRAGMA journal_mode = WAL;

            CREATE TABLE IF NOT EXISTS Products (
              Id INTEGER PRIMARY KEY,
              Name TEXT NOT NULL,
              Description TEXT NOT NULL,
              Available INTEGER NOT NULL CHECK (Available >= 0)
            );

            CREATE TABLE IF NOT EXISTS Reservations (
              Id INTEGER PRIMARY KEY,
              ProductId INTEGER NOT NULL REFERENCES Products(Id),
              CustomerId TEXT NOT NULL,
              AttemptId TEXT NOT NULL,
              CreatedUtc TEXT NOT NULL,
              UNIQUE (CustomerId, AttemptId)
            );

            CREATE INDEX IF NOT EXISTS IX_Reservations_Customer_Created
              ON Reservations (CustomerId, CreatedUtc DESC);

            INSERT OR IGNORE INTO Products VALUES
              (1, 'سماعة لاسلكية', 'سماعة للاستخدام اليومي والمكالمات.', 1),
              (2, 'كيبورد صغير', 'كيبورد مدمج يناسب مساحة المكتب.', 4),
              (3, 'حامل لابتوب', 'حامل يرفع الشاشة لمستوى النظر.', 0);
            """);
        command.ExecuteNonQuery();
    }

    public ProductPage ListProducts(long after, int limit)
    {
        using var connection = Open();
        using var command = Command(connection, null, """
            SELECT Id, Name, Description, Available
            FROM Products
            WHERE Id > $after
            ORDER BY Id
            LIMIT $count
            """, ("$after", after), ("$count", limit + 1));
        using var reader = command.ExecuteReader();
        var items = new List<Product>();
        while (reader.Read())
            items.Add(new(reader.GetInt64(0), reader.GetString(1), reader.GetString(2), reader.GetInt32(3)));

        if (items.Count <= limit)
            return new(items, null);

        items.RemoveAt(limit);
        return new(items, items[^1].Id);
    }

    public ReservationResult Reserve(string customerId, ReservationRequest request)
    {
        using var connection = Open();
        using var transaction = connection.BeginTransaction(deferred: false);
        string attemptId = request.AttemptId.ToString("D");
        var previous = Find(connection, transaction,
            "WHERE CustomerId = $customer AND AttemptId = $attempt",
            ("$customer", customerId), ("$attempt", attemptId));
        if (previous is not null)
        {
            return previous.ProductId == request.ProductId
                ? new(ReservationStatus.Replayed, previous)
                : new(ReservationStatus.AttemptUsedForAnotherProduct);
        }

        using var decrement = Command(connection, transaction, """
            UPDATE Products SET Available = Available - 1
            WHERE Id = $product AND Available > 0
            """, ("$product", request.ProductId));
        if (decrement.ExecuteNonQuery() == 0)
        {
            using var exists = Command(connection, transaction,
                "SELECT 1 FROM Products WHERE Id = $product", ("$product", request.ProductId));
            return new(exists.ExecuteScalar() is null ? ReservationStatus.ProductMissing : ReservationStatus.SoldOut);
        }

        string createdUtc = DateTimeOffset.UtcNow.ToString("O");
        using var insert = Command(connection, transaction, """
            INSERT INTO Reservations (ProductId, CustomerId, AttemptId, CreatedUtc)
            VALUES ($product, $customer, $attempt, $created)
            RETURNING Id
            """, ("$product", request.ProductId), ("$customer", customerId),
            ("$attempt", attemptId), ("$created", createdUtc));
        long id = (long)insert.ExecuteScalar()!;
        transaction.Commit();
        return new(ReservationStatus.Created, new(id, request.ProductId, createdUtc));
    }

    public Reservation? FindOwned(long id, string customerId)
    {
        using var connection = Open();
        return Find(connection, null, "WHERE Id = $id AND CustomerId = $customer",
            ("$id", id), ("$customer", customerId));
    }

    public long ReservationCount()
    {
        using var connection = Open();
        using var command = Command(connection, null, "SELECT COUNT(*) FROM Reservations");
        return (long)command.ExecuteScalar()!;
    }

    private SqliteConnection Open()
    {
        var connection = new SqliteConnection(connectionString);
        try
        {
            connection.Open();
            return connection;
        }
        catch
        {
            connection.Dispose();
            throw;
        }
    }

    private static Reservation? Find(SqliteConnection connection, SqliteTransaction? transaction,
        string filter, params (string Name, object Value)[] parameters)
    {
        using var command = Command(connection, transaction,
            "SELECT Id, ProductId, CreatedUtc FROM Reservations " + filter, parameters);
        using var reader = command.ExecuteReader();
        return reader.Read() ? new(reader.GetInt64(0), reader.GetInt64(1), reader.GetString(2)) : null;
    }

    private static SqliteCommand Command(SqliteConnection connection, SqliteTransaction? transaction,
        string sql, params (string Name, object Value)[] parameters)
    {
        var command = connection.CreateCommand();
        command.Transaction = transaction;
        command.CommandText = sql;
        foreach (var parameter in parameters)
            command.Parameters.AddWithValue(parameter.Name, parameter.Value);
        return command;
    }
}
