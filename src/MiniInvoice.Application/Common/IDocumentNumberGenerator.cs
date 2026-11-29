using MiniInvoice.Domain.Documents;

namespace MiniInvoice.Application.Common;

public interface IDocumentNumberGenerator
{
    /// <summary>
    /// Takes the next running number for <paramref name="type"/> in the month of <paramref name="issuedAt"/>
    /// (Thai time) and returns the formatted document number.
    /// Must be called inside <see cref="IUnitOfWork.ExecuteInTransactionAsync"/>: the counter row stays
    /// locked until the transaction ends, and a rollback gives the number back, so numbers never repeat or skip.
    /// </summary>
    Task<string> NextAsync(DocumentType type, DateTimeOffset issuedAt, CancellationToken cancellationToken = default);
}
