namespace Reservations.Api;

public sealed record Product(long Id, string Name, string Description, int Available);
public sealed record Reservation(long Id, long ProductId, string CreatedUtc);
public sealed record ReservationRequest(long ProductId, Guid AttemptId, string? ExpectedSubject = null);
public sealed record ProductPage(IReadOnlyList<Product> Items, long? NextAfter);

public enum ReservationStatus
{
    Created, Replayed, InvalidRequest, ProductMissing, SoldOut, AttemptUsedForAnotherProduct, SessionChanged
}

public sealed record ReservationResult(ReservationStatus Status, Reservation? Value = null);

public sealed class ReservationService(ReservationDatabase database, ILogger<ReservationService> logger)
{
    public ReservationResult Place(string customerId, ReservationRequest request)
    {
        if (request.ExpectedSubject is not null && request.ExpectedSubject != customerId)
            return new(ReservationStatus.SessionChanged);

        if (request.ProductId < 1 || request.AttemptId == Guid.Empty)
            return new(ReservationStatus.InvalidRequest);

        var result = database.Reserve(customerId, request);
        logger.LogInformation("Reservation outcome {Outcome} for product {ProductId}",
            result.Status, request.ProductId);
        return result;
    }

    public ProductPage Products(long after, int limit) => database.ListProducts(after, limit);
    public Reservation? ReservationFor(long id, string customerId) => database.FindOwned(id, customerId);
    public long Count() => database.ReservationCount();
}
