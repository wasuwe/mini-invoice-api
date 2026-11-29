using Microsoft.EntityFrameworkCore;
using MiniInvoice.Application.Common;
using MiniInvoice.Application.CreditNotes;
using MiniInvoice.Domain.CreditNotes;

namespace MiniInvoice.Infrastructure.Persistence.Repositories;

internal sealed class CreditNoteRepository(AppDbContext db) : ICreditNoteRepository
{
    public Task<PagedResult<CreditNote>> ListForInvoiceAsync(Guid invoiceId, PageQuery query, CancellationToken cancellationToken = default) =>
        db.CreditNotes.AsNoTracking()
            .Where(c => c.InvoiceId == invoiceId)
            .OrderBy(c => c.CreatedAt).ThenBy(c => c.Id)
            .ToPagedResultAsync(query, cancellationToken);

    public async Task<IReadOnlyList<CreditNote>> ListIssuedBetweenAsync(DateOnly from, DateOnly to, CancellationToken cancellationToken = default) =>
        await db.CreditNotes.AsNoTracking()
            .Where(c => c.IssueDate >= from && c.IssueDate <= to)
            .OrderBy(c => c.DocumentNumber)
            .ToListAsync(cancellationToken);

    public async Task<IReadOnlyList<CreditNote>> ListForInvoicesAsync(IReadOnlyCollection<Guid> invoiceIds, CancellationToken cancellationToken = default) =>
        await db.CreditNotes.AsNoTracking().Where(c => invoiceIds.Contains(c.InvoiceId)).ToListAsync(cancellationToken);

    public void Add(CreditNote creditNote) => db.CreditNotes.Add(creditNote);
}
