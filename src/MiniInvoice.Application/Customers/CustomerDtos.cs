using MiniInvoice.Domain.Customers;

namespace MiniInvoice.Application.Customers;

/// <summary>Body for creating or replacing a customer. <c>BranchCode</c> defaults to head office (00000).</summary>
public sealed record CustomerRequest(
    string Name,
    string TaxId,
    string? BranchCode,
    string? Address,
    string? Email,
    string? Phone);

public sealed record CustomerResponse(
    Guid Id,
    string Name,
    string TaxId,
    string BranchCode,
    string? Address,
    string? Email,
    string? Phone,
    bool IsActive,
    DateTimeOffset CreatedAt,
    DateTimeOffset UpdatedAt)
{
    public static CustomerResponse From(Customer c) =>
        new(c.Id, c.Name, c.TaxId, c.BranchCode, c.Address, c.Email, c.Phone, c.IsActive, c.CreatedAt, c.UpdatedAt);
}
