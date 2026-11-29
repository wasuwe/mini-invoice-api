using System.Globalization;
using FluentValidation;
using FluentValidation.Results;
using MiniInvoice.Application.Common;
using MiniInvoice.Application.Customers;
using MiniInvoice.Application.Products;
using MiniInvoice.Domain.Documents;
using MiniInvoice.Domain.Invoices;
using MiniInvoice.Domain.Products;

namespace MiniInvoice.Application.Invoices;

public sealed class InvoiceService(
    IInvoiceRepository invoices,
    ICustomerRepository customers,
    IProductRepository products,
    IUnitOfWork unitOfWork,
    IDocumentNumberGenerator documentNumbers,
    IAuditLog audit,
    IValidator<InvoiceRequest> validator,
    IValidator<VoidInvoiceRequest> voidValidator,
    IValidator<PageQuery> pageValidator,
    TimeProvider clock,
    Settings.ApprovalPolicy? approvalPolicy = null)
{
    private const string Resource = "Invoice";

    public async Task<PagedResult<InvoiceSummaryResponse>> ListAsync(PageQuery query, CancellationToken ct = default) =>
        await ListAsync(query, status: null, ct);

    /// <param name="status">Only invoices in this status; all when null.</param>
    public async Task<PagedResult<InvoiceSummaryResponse>> ListAsync(PageQuery query, InvoiceStatus? status, CancellationToken ct = default)
    {
        await pageValidator.EnsureValidAsync(query, ct);
        var page = await invoices.ListAsync(query, status, ct);
        return page.Map(InvoiceSummaryResponse.From);
    }

    public async Task<InvoiceResponse> GetAsync(Guid id, CancellationToken ct = default) =>
        InvoiceResponse.From(await FindOrThrowAsync(id, ct));

    public async Task<InvoiceResponse> CreateDraftAsync(InvoiceRequest request, CancellationToken ct = default)
    {
        var (customer, lines) = await ResolveAsync(request, ct);

        var invoice = Invoice.CreateDraft(
            customer, request.VatMode, request.WithholdingTaxRate, request.DueDate, request.Notes, lines, clock.GetUtcNow());

        invoices.Add(invoice);
        Audit(invoice, "DraftCreated");
        await unitOfWork.SaveChangesAsync(ct);
        return InvoiceResponse.From(invoice);
    }

    public async Task<InvoiceResponse> UpdateDraftAsync(Guid id, InvoiceRequest request, CancellationToken ct = default)
    {
        var invoice = await FindDraftOrThrowAsync(id, ct);
        var (customer, lines) = await ResolveAsync(request, ct);

        invoice.UpdateDraft(
            customer, request.VatMode, request.WithholdingTaxRate, request.DueDate, request.Notes, lines, clock.GetUtcNow());

        Audit(invoice, "DraftUpdated");
        await unitOfWork.SaveChangesAsync(ct);
        return InvoiceResponse.From(invoice);
    }

    /// <summary>Drafts can be deleted outright; issued invoices must be voided instead.</summary>
    public async Task DeleteDraftAsync(Guid id, CancellationToken ct = default)
    {
        var invoice = await FindDraftOrThrowAsync(id, ct);
        invoices.Remove(invoice);
        Audit(invoice, "DraftDeleted");
        await unitOfWork.SaveChangesAsync(ct);
    }

    /// <summary>
    /// Voids an issued invoice that has no payments. It keeps its document number, so the
    /// running numbers stay continuous.
    /// </summary>
    public async Task<InvoiceResponse> VoidAsync(Guid id, VoidInvoiceRequest request, CancellationToken ct = default)
    {
        await voidValidator.EnsureValidAsync(request, ct);
        var invoice = await FindOrThrowAsync(id, ct);

        if (invoice.Status != InvoiceStatus.Issued)
        {
            throw new ConflictException(invoice.Status == InvoiceStatus.Draft
                ? "Drafts are not voided; delete the draft instead."
                : $"Invoice is {invoice.Status} and cannot be voided.");
        }

        if (invoice.AmountPaid != 0)
        {
            throw new ConflictException($"Invoice {invoice.DocumentNumber} has payments and cannot be voided.");
        }

        if (invoice.CreditedAmount != 0)
        {
            throw new ConflictException($"Invoice {invoice.DocumentNumber} has credit notes and cannot be voided.");
        }

        if (approvalPolicy?.VoidNeedsApproval == true)
        {
            throw new Approvals.ApprovalRequiredException(
                "Voiding an invoice needs a second person's approval: submit an approval request (POST /api/v1/approvals).");
        }

        invoice.Void(request.Reason, clock.GetUtcNow());
        Audit(invoice, "Voided", ("reason", invoice.VoidReason));
        await unitOfWork.SaveChangesAsync(ct);
        return InvoiceResponse.From(invoice);
    }

    public async Task<PagedResult<AuditEntryResponse>> AuditTrailAsync(Guid id, PageQuery query, CancellationToken ct = default)
    {
        await pageValidator.EnsureValidAsync(query, ct);
        _ = await FindOrThrowAsync(id, ct);
        return (await audit.ListAsync(AuditEntityType, id.ToString(), query, ct)).Map(AuditEntryResponse.From);
    }

    private const string AuditEntityType = "Invoice";

    private void Audit(Invoice invoice, string action, params (string Key, string? Value)[] extra)
    {
        var details = new Dictionary<string, string>
        {
            ["status"] = invoice.Status.ToString(),
            ["total"] = invoice.Total.ToString(CultureInfo.InvariantCulture),
            ["amountDue"] = invoice.AmountDue.ToString(CultureInfo.InvariantCulture),
        };

        if (invoice.DocumentNumber is not null)
        {
            details["documentNumber"] = invoice.DocumentNumber;
        }

        foreach (var (key, value) in extra)
        {
            if (value is not null)
            {
                details[key] = value;
            }
        }

        audit.Record(new AuditEntry(AuditEntityType, invoice.Id.ToString(), action, clock.GetUtcNow(), details));
    }

    /// <summary>
    /// Issues a draft: takes the next invoice number for this month (Thai time) and freezes the
    /// invoice, in one transaction. If saving fails (e.g. the draft was issued or edited by a
    /// concurrent request) the transaction rolls back and the number is not used up.
    /// </summary>
    public async Task<InvoiceResponse> IssueAsync(Guid id, CancellationToken ct = default)
    {
        var invoice = await FindDraftOrThrowAsync(id, ct);
        var now = clock.GetUtcNow();

        if (invoice.DueDate < Invoice.IssueDateFor(now))
        {
            throw new ValidationException(
                [new ValidationFailure(nameof(InvoiceRequest.DueDate), "Due date is before today's issue date. Update the draft first.")]);
        }

        await unitOfWork.ExecuteInTransactionAsync(async txCt =>
        {
            // Reloaded on every attempt: a retried transaction must not reuse a half-issued copy.
            invoice = await FindDraftOrThrowAsync(id, txCt);
            var number = await documentNumbers.NextAsync(DocumentType.Invoice, now, txCt);
            invoice.Issue(number, now);
            Audit(invoice, "Issued");
            await unitOfWork.SaveChangesAsync(txCt);
        }, ct);

        return InvoiceResponse.From(invoice);
    }

    private async Task<Invoice> FindOrThrowAsync(Guid id, CancellationToken ct) =>
        await invoices.FindAsync(id, ct) ?? throw new NotFoundException(Resource, id);

    private async Task<Invoice> FindDraftOrThrowAsync(Guid id, CancellationToken ct)
    {
        var invoice = await FindOrThrowAsync(id, ct);
        if (invoice.Status != InvoiceStatus.Draft)
        {
            throw new ConflictException($"Invoice {invoice.DocumentNumber ?? id.ToString()} is {invoice.Status}; only drafts can be changed.");
        }

        return invoice;
    }

    /// <summary>
    /// Validates the request and looks up the customer and products. Unknown or inactive
    /// references are reported as field errors (400), like any other invalid input.
    /// </summary>
    private async Task<(CustomerSnapshot Customer, IReadOnlyList<InvoiceLineDraft> Lines)> ResolveAsync(
        InvoiceRequest request, CancellationToken ct)
    {
        await validator.EnsureValidAsync(request, ct);
        var errors = new List<ValidationFailure>();

        var customer = await customers.FindAsync(request.CustomerId, ct);
        if (customer is null)
        {
            errors.Add(new(nameof(InvoiceRequest.CustomerId), "Customer was not found."));
        }
        else if (!customer.IsActive)
        {
            errors.Add(new(nameof(InvoiceRequest.CustomerId), "Customer is inactive."));
        }

        var productIds = request.Lines.Where(l => l.ProductId is not null).Select(l => l.ProductId!.Value).Distinct().ToList();
        var productsById = productIds.Count == 0
            ? new Dictionary<Guid, Product>()
            : (await products.FindManyAsync(productIds, ct)).ToDictionary(p => p.Id);

        var lines = new List<InvoiceLineDraft>(request.Lines.Count);
        for (var i = 0; i < request.Lines.Count; i++)
        {
            var line = request.Lines[i];
            var prefix = $"{nameof(InvoiceRequest.Lines)}[{i}]";
            Product? product = null;

            if (line.ProductId is { } productId)
            {
                if (!productsById.TryGetValue(productId, out product))
                {
                    errors.Add(new($"{prefix}.{nameof(InvoiceLineRequest.ProductId)}", "Product was not found."));
                    continue;
                }

                if (!product.IsActive)
                {
                    errors.Add(new($"{prefix}.{nameof(InvoiceLineRequest.ProductId)}", "Product is inactive."));
                    continue;
                }
            }

            var unitPrice = line.UnitPrice ?? product!.UnitPrice;
            if (line.Discount > InvoiceMath.LineGross(line.Quantity, unitPrice))
            {
                errors.Add(new($"{prefix}.{nameof(InvoiceLineRequest.Discount)}", "Discount cannot exceed quantity × unit price."));
                continue;
            }

            lines.Add(new InvoiceLineDraft(
                line.ProductId,
                string.IsNullOrWhiteSpace(line.Description) ? product!.Name : line.Description,
                string.IsNullOrWhiteSpace(line.Unit) ? product!.Unit : line.Unit,
                line.Quantity,
                unitPrice,
                line.Discount));
        }

        if (errors.Count > 0)
        {
            throw new ValidationException(errors);
        }

        return (CustomerSnapshot.From(customer!), lines);
    }
}
