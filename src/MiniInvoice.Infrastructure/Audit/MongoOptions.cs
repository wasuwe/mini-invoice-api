namespace MiniInvoice.Infrastructure.Audit;

public sealed class MongoOptions
{
    public const string SectionName = "Mongo";

    public string ConnectionString { get; set; } = string.Empty;

    public string Database { get; set; } = "mini_invoice";
}
