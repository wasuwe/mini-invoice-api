namespace MiniInvoice.Api.Seeding;

/// <summary>
/// The application clock, with one extra ability for the sample-data seeder: it can be set to a
/// past moment for the current async flow only, so history is created through the normal
/// services (document numbers, VAT, receipts and audit entries then carry that month's dates).
/// Every other request and background job keeps reading the real time.
/// </summary>
public sealed class SeedClock(TimeProvider inner) : TimeProvider
{
    private static readonly AsyncLocal<DateTimeOffset?> Override = new();

    public override DateTimeOffset GetUtcNow() => Override.Value ?? inner.GetUtcNow();

    public override TimeZoneInfo LocalTimeZone => inner.LocalTimeZone;

    public override long TimestampFrequency => inner.TimestampFrequency;

    public override long GetTimestamp() => inner.GetTimestamp();

    /// <summary>Until disposed, this async flow sees <paramref name="at"/> as "now".</summary>
    public static IDisposable TravelTo(DateTimeOffset at)
    {
        var previous = Override.Value;
        Override.Value = at.ToUniversalTime(); // GetUtcNow must return offset 0 (Npgsql rejects anything else)
        return new Restore(previous);
    }

    private sealed class Restore(DateTimeOffset? previous) : IDisposable
    {
        public void Dispose() => Override.Value = previous;
    }
}
