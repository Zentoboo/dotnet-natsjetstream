namespace NatsSyncLab.SharedKernel.Contracts;

public static class Subjects
{
    public const string SourceA = "a.events.>";
    public const string SourceB = "b.events.>";

    /// <summary>
    /// Subject filter used by the ProductsReplica consumer.
    /// Consumers subscribe with this filter; NATS delivers matching messages.
    /// </summary>
    public const string ProductFilterSubject = "a.events.product.>";

    public static string Upserted(string source, string entityType) =>
        $"{source}.events.{entityType}.upserted";

    public static string Deleted(string source, string entityType) =>
        $"{source}.events.{entityType}.deleted";

    public static string ForOp(string source, string entityType, string op) => op switch
    {
        EventOps.Upsert => Upserted(source, entityType),
        EventOps.Delete => Deleted(source, entityType),
        _ => throw new ArgumentOutOfRangeException(nameof(op), op, "Unknown event operation."),
    };
}
