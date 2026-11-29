using MiniInvoice.Application.Common;
using MiniInvoice.Application.CreditNotes;
using MiniInvoice.Application.Customers;
using MiniInvoice.Application.Invoices;
using MiniInvoice.Application.Payments;
using MiniInvoice.Application.Products;
using MiniInvoice.Domain.CreditNotes;
using MiniInvoice.Domain.Customers;
using MiniInvoice.Domain.Documents;
using MiniInvoice.Domain.Invoices;
using MiniInvoice.Domain.Payments;
using MiniInvoice.Domain.Products;

namespace MiniInvoice.UnitTests.Application;

internal sealed class FakeUnitOfWork : IUnitOfWork
{
    public int Saves { get; private set; }

    public Task SaveChangesAsync(CancellationToken cancellationToken = default)
    {
        Saves++;
        return Task.CompletedTask;
    }

    public int Transactions { get; private set; }

    public async Task ExecuteInTransactionAsync(Func<CancellationToken, Task> work, CancellationToken cancellationToken = default)
    {
        Transactions++;
        await work(cancellationToken);
    }
}

/// <summary>Hands out INV-{period}-0001, -0002, ... like the real sequence, without a database.</summary>
internal sealed class FakeDocumentNumbers : IDocumentNumberGenerator
{
    private readonly Dictionary<(DocumentType, string), int> _last = [];

    public Task<string> NextAsync(DocumentType type, DateTimeOffset issuedAt, CancellationToken cancellationToken = default)
    {
        var period = DocumentNumbers.PeriodOf(issuedAt);
        var next = _last.GetValueOrDefault((type, period)) + 1;
        _last[(type, period)] = next;
        return Task.FromResult(DocumentNumbers.Format(type, period, next));
    }
}

internal sealed class FakeCustomers : ICustomerRepository
{
    public List<Customer> Items { get; } = [];

    public Task<Customer?> FindAsync(Guid id, CancellationToken cancellationToken = default) =>
        Task.FromResult(Items.FirstOrDefault(c => c.Id == id));

    public Task<bool> ExistsAsync(string taxId, string branchCode, Guid? excludeId, CancellationToken cancellationToken = default) =>
        Task.FromResult(Items.Any(c => c.TaxId == taxId && c.BranchCode == branchCode && c.Id != excludeId));

    public Task<PagedResult<Customer>> ListAsync(PageQuery query, CancellationToken cancellationToken = default) =>
        Task.FromResult(Paged(Items, query));

    public void Add(Customer customer) => Items.Add(customer);

    public void Remove(Customer customer) => Items.Remove(customer);

    internal static PagedResult<T> Paged<T>(List<T> items, PageQuery query) =>
        new(items.Skip(query.Skip).Take(query.PageSize).ToList(), query.Page, query.PageSize, items.Count);
}

internal sealed class FakeProducts : IProductRepository
{
    public List<Product> Items { get; } = [];

    public Task<Product?> FindAsync(Guid id, CancellationToken cancellationToken = default) =>
        Task.FromResult(Items.FirstOrDefault(p => p.Id == id));

    public Task<IReadOnlyList<Product>> FindManyAsync(IReadOnlyCollection<Guid> ids, CancellationToken cancellationToken = default) =>
        Task.FromResult<IReadOnlyList<Product>>(Items.Where(p => ids.Contains(p.Id)).ToList());

    public Task<bool> SkuExistsAsync(string sku, Guid? excludeId, CancellationToken cancellationToken = default) =>
        Task.FromResult(Items.Any(p => p.Sku == sku && p.Id != excludeId));

    public Task<PagedResult<Product>> ListAsync(PageQuery query, CancellationToken cancellationToken = default) =>
        Task.FromResult(FakeCustomers.Paged(Items, query));

    public void Add(Product product) => Items.Add(product);

    public void Remove(Product product) => Items.Remove(product);
}

internal sealed class FakeInvoices : IInvoiceRepository
{
    public List<Invoice> Items { get; } = [];

    public Task<Invoice?> FindAsync(Guid id, CancellationToken cancellationToken = default) =>
        Task.FromResult(Items.FirstOrDefault(i => i.Id == id));

    public Task<PagedResult<Invoice>> ListAsync(PageQuery query, InvoiceStatus? status = null, CancellationToken cancellationToken = default) =>
        Task.FromResult(FakeCustomers.Paged(Items.Where(i => status is null || i.Status == status).ToList(), query));

    public Task<bool> AnyForCustomerAsync(Guid customerId, CancellationToken cancellationToken = default) =>
        Task.FromResult(Items.Any(i => i.CustomerId == customerId));

    public Task<IReadOnlyList<Invoice>> ListIssuedBetweenAsync(DateOnly from, DateOnly to, CancellationToken cancellationToken = default) =>
        Task.FromResult<IReadOnlyList<Invoice>>(Items.Where(i => i.DocumentNumber != null && i.IssueDate >= from && i.IssueDate <= to).ToList());

    public Task<IReadOnlyList<Invoice>> ListForDashboardAsync(DateOnly issuedFrom, CancellationToken cancellationToken = default) =>
        Task.FromResult<IReadOnlyList<Invoice>>(Items.Where(i => i.Status is InvoiceStatus.Draft or InvoiceStatus.Issued || i.IssueDate >= issuedFrom).ToList());

    public Task<IReadOnlyList<Invoice>> ListNumberedForCustomerAsync(Guid customerId, CancellationToken cancellationToken = default) =>
        Task.FromResult<IReadOnlyList<Invoice>>(Items.Where(i => i.CustomerId == customerId && i.DocumentNumber != null).ToList());

    public Task<IReadOnlyList<Invoice>> FindManyAsync(IReadOnlyCollection<Guid> ids, CancellationToken cancellationToken = default) =>
        Task.FromResult<IReadOnlyList<Invoice>>(Items.Where(i => ids.Contains(i.Id)).ToList());

    public Task<bool> AnyForProductAsync(Guid productId, CancellationToken cancellationToken = default) =>
        Task.FromResult(Items.Any(i => i.Lines.Any(l => l.ProductId == productId)));

    public void Add(Invoice invoice) => Items.Add(invoice);

    public void Remove(Invoice invoice) => Items.Remove(invoice);
}

internal sealed class FakePayments : IPaymentRepository
{
    public List<Payment> Items { get; } = [];

    public Task<Payment?> FindAsync(Guid id, CancellationToken cancellationToken = default) =>
        Task.FromResult(Items.FirstOrDefault(p => p.Id == id));

    public Task<PagedResult<Payment>> ListForInvoiceAsync(Guid invoiceId, PageQuery query, CancellationToken cancellationToken = default) =>
        Task.FromResult(FakeCustomers.Paged(Items.Where(p => p.InvoiceId == invoiceId).ToList(), query));

    public Task<IReadOnlyList<Payment>> ListForInvoicesAsync(IReadOnlyCollection<Guid> invoiceIds, CancellationToken cancellationToken = default) =>
        Task.FromResult<IReadOnlyList<Payment>>(Items.Where(p => invoiceIds.Contains(p.InvoiceId)).ToList());

    public void Add(Payment payment) => Items.Add(payment);
}

internal sealed class FakeIdempotencyStore : IIdempotencyStore
{
    public List<IdempotencyRecord> Items { get; } = [];

    public Task<IdempotencyRecord?> FindAsync(string key, CancellationToken cancellationToken = default) =>
        Task.FromResult(Items.FirstOrDefault(r => r.Key == key));

    public void Add(IdempotencyRecord record) => Items.Add(record);
}

internal sealed class FakeAuditLog : IAuditLog
{
    public List<AuditEntry> Entries { get; } = [];

    public void Record(AuditEntry entry) => Entries.Add(entry);

    public Task<PagedResult<AuditEntry>> ListAsync(string entityType, string entityId, PageQuery query, CancellationToken cancellationToken = default) =>
        Task.FromResult(FakeCustomers.Paged(Entries.Where(e => e.EntityType == entityType && e.EntityId == entityId).ToList(), query));
}

internal sealed class FakeCreditNotes : ICreditNoteRepository
{
    public List<CreditNote> Items { get; } = [];

    public Task<PagedResult<CreditNote>> ListForInvoiceAsync(Guid invoiceId, PageQuery query, CancellationToken cancellationToken = default) =>
        Task.FromResult(new PagedResult<CreditNote>(Items.Where(c => c.InvoiceId == invoiceId).ToList(), 1, 100, Items.Count));

    public Task<IReadOnlyList<CreditNote>> ListIssuedBetweenAsync(DateOnly from, DateOnly to, CancellationToken cancellationToken = default) =>
        Task.FromResult<IReadOnlyList<CreditNote>>(Items.Where(c => c.IssueDate >= from && c.IssueDate <= to).ToList());

    public Task<IReadOnlyList<CreditNote>> ListForInvoicesAsync(IReadOnlyCollection<Guid> invoiceIds, CancellationToken cancellationToken = default) =>
        Task.FromResult<IReadOnlyList<CreditNote>>(Items.Where(c => invoiceIds.Contains(c.InvoiceId)).ToList());

    public void Add(CreditNote creditNote) => Items.Add(creditNote);
}
