using FluentAssertions;
using FluentValidation;
using MiniInvoice.Application.Common;
using MiniInvoice.Application.Customers;
using MiniInvoice.Application.Invoices;
using MiniInvoice.Application.Products;
using MiniInvoice.Domain.Invoices;

namespace MiniInvoice.UnitTests.Application;

public class ServiceTests
{
    private readonly FakeCustomers _customers = new();
    private readonly FakeProducts _products = new();
    private readonly FakeInvoices _invoices = new();
    private readonly FakeUnitOfWork _uow = new();
    private readonly FakeDocumentNumbers _numbers = new();
    private readonly FakeAuditLog _audit = new();

    private CustomerService Customers() =>
        new(_customers, _invoices, _uow, new CustomerRequestValidator(), new PageQueryValidator(), TimeProvider.System);

    private ProductService Products() =>
        new(_products, _invoices, _uow, new ProductRequestValidator(), new PageQueryValidator(), TimeProvider.System);

    private InvoiceService Invoices() =>
        new(_invoices, _customers, _products, _uow, _numbers, _audit, new InvoiceRequestValidator(), new VoidInvoiceRequestValidator(), new PageQueryValidator(), TimeProvider.System);

    // ---------- customers & products ----------

    [Fact]
    public async Task Create_customer_defaults_branch_to_head_office_and_saves()
    {
        var created = await Customers().CreateAsync(new("Acme", "0105536000313", null, null, null, null));

        created.BranchCode.Should().Be("00000");
        created.IsActive.Should().BeTrue();
        _customers.Items.Should().ContainSingle();
        _uow.Saves.Should().Be(1);
    }

    [Fact]
    public async Task Duplicate_tax_id_and_branch_is_a_conflict()
    {
        var service = Customers();
        await service.CreateAsync(new("Acme", "0105536000313", "00000", null, null, null));

        var act = () => service.CreateAsync(new("Acme again", "0105536000313", "00000", null, null, null));

        await act.Should().ThrowAsync<ConflictException>();
    }

    [Fact]
    public async Task Same_tax_id_on_another_branch_is_allowed()
    {
        var service = Customers();
        await service.CreateAsync(new("Acme HQ", "0105536000313", "00000", null, null, null));

        await service.CreateAsync(new("Acme Chiang Mai", "0105536000313", "00001", null, null, null));

        _customers.Items.Should().HaveCount(2);
    }

    [Fact]
    public async Task Invalid_request_throws_validation_and_does_not_save()
    {
        var act = () => Customers().CreateAsync(new("", "123", null, null, null, null));

        await act.Should().ThrowAsync<ValidationException>();
        _uow.Saves.Should().Be(0);
    }

    [Fact]
    public async Task Missing_customer_is_not_found()
    {
        var act = () => Customers().GetAsync(Guid.NewGuid());

        await act.Should().ThrowAsync<NotFoundException>();
    }

    [Fact]
    public async Task Sku_uniqueness_ignores_case()
    {
        var service = Products();
        await service.CreateAsync(new("ab-001", "Widget", "ชิ้น", 10m));

        var act = () => service.CreateAsync(new("AB-001", "Widget 2", "ชิ้น", 20m));

        await act.Should().ThrowAsync<ConflictException>();
    }

    [Fact]
    public async Task Updating_a_product_may_keep_its_own_sku()
    {
        var service = Products();
        var created = await service.CreateAsync(new("AB-001", "Widget", "ชิ้น", 10m));

        var updated = await service.UpdateAsync(created.Id, new("ab-001", "Widget v2", "ชิ้น", 12.5m));

        updated.Name.Should().Be("Widget v2");
        updated.UnitPrice.Should().Be(12.5m);
    }

    [Fact]
    public async Task Unused_customer_can_be_deleted()
    {
        var customer = await Customers().CreateAsync(new("Acme", "0105536000313", null, null, null, null));

        await Customers().DeleteAsync(customer.Id);

        _customers.Items.Should().BeEmpty();
    }

    [Fact]
    public async Task Customer_and_product_on_an_invoice_cannot_be_deleted()
    {
        var (customerId, productId) = await SeedAsync();
        await Invoices().CreateDraftAsync(Draft(customerId, new InvoiceLineRequest(productId, null, null, 1, null)));

        var deleteCustomer = () => Customers().DeleteAsync(customerId);
        var deleteProduct = () => Products().DeleteAsync(productId);

        await deleteCustomer.Should().ThrowAsync<ConflictException>().WithMessage("*Deactivate it instead*");
        await deleteProduct.Should().ThrowAsync<ConflictException>();
        _customers.Items.Should().ContainSingle();
        _products.Items.Should().ContainSingle();
    }

    [Fact]
    public async Task Deactivate_and_activate_toggle_the_flag()
    {
        var customer = await Customers().CreateAsync(new("Acme", "0105536000313", null, null, null, null));

        (await Customers().SetActiveAsync(customer.Id, false)).IsActive.Should().BeFalse();
        (await Customers().SetActiveAsync(customer.Id, true)).IsActive.Should().BeTrue();
    }

    // ---------- invoices ----------

    [Fact]
    public async Task Draft_copies_customer_and_product_details_and_calculates_totals()
    {
        var (customerId, productId) = await SeedAsync();

        var invoice = await Invoices().CreateDraftAsync(Draft(
            customerId,
            new InvoiceLineRequest(productId, null, null, 3, null, Discount: 0.75m),
            new InvoiceLineRequest(null, "Installation", "job", 1, 199.99m)) with { WithholdingTaxRate = 3m });

        invoice.Status.Should().Be(InvoiceStatus.Draft);
        invoice.DocumentNumber.Should().BeNull();
        invoice.Customer.Name.Should().Be("Acme");
        invoice.Lines[0].Description.Should().Be("Widget");
        invoice.Lines[0].Unit.Should().Be("ชิ้น");
        invoice.Lines[0].UnitPrice.Should().Be(100.25m);
        invoice.Lines[0].Amount.Should().Be(300.00m);
        invoice.Subtotal.Should().Be(499.99m);
        invoice.VatAmount.Should().Be(35.00m);
        invoice.Total.Should().Be(534.99m);
        invoice.WithholdingTaxAmount.Should().Be(15.00m);
        invoice.AmountDue.Should().Be(519.99m);
    }

    [Fact]
    public async Task Line_can_override_product_price_and_description()
    {
        var (customerId, productId) = await SeedAsync();

        var invoice = await Invoices().CreateDraftAsync(
            Draft(customerId, new InvoiceLineRequest(productId, "Widget (promo)", null, 2, 90m)));

        invoice.Lines[0].Description.Should().Be("Widget (promo)");
        invoice.Lines[0].Amount.Should().Be(180m);
    }

    [Fact]
    public async Task Unknown_or_inactive_references_are_field_errors()
    {
        var (customerId, productId) = await SeedAsync();
        await Products().SetActiveAsync(productId, false);

        var act = () => Invoices().CreateDraftAsync(Draft(
            customerId,
            new InvoiceLineRequest(productId, null, null, 1, null),
            new InvoiceLineRequest(Guid.NewGuid(), null, null, 1, null)));

        var errors = (await act.Should().ThrowAsync<ValidationException>()).Which.Errors.ToList();
        errors.Should().Contain(e => e.PropertyName == "Lines[0].ProductId" && e.ErrorMessage.Contains("inactive"));
        errors.Should().Contain(e => e.PropertyName == "Lines[1].ProductId" && e.ErrorMessage.Contains("not found"));
    }

    [Fact]
    public async Task Inactive_customer_cannot_get_a_new_draft()
    {
        var (customerId, _) = await SeedAsync();
        await Customers().SetActiveAsync(customerId, false);

        var act = () => Invoices().CreateDraftAsync(Draft(customerId, new InvoiceLineRequest(null, "Fee", "job", 1, 10m)));

        (await act.Should().ThrowAsync<ValidationException>()).Which.Errors
            .Should().ContainSingle(e => e.PropertyName == "CustomerId");
    }

    [Fact]
    public async Task Discount_larger_than_line_value_is_rejected()
    {
        var (customerId, productId) = await SeedAsync();

        var act = () => Invoices().CreateDraftAsync(
            Draft(customerId, new InvoiceLineRequest(productId, null, null, 1, null, Discount: 100.26m)));

        (await act.Should().ThrowAsync<ValidationException>()).Which.Errors
            .Should().ContainSingle(e => e.PropertyName == "Lines[0].Discount");
    }

    [Fact]
    public async Task Update_replaces_lines_and_recalculates()
    {
        var (customerId, productId) = await SeedAsync();
        var created = await Invoices().CreateDraftAsync(Draft(customerId, new InvoiceLineRequest(productId, null, null, 1, null)));

        var updated = await Invoices().UpdateDraftAsync(created.Id, Draft(
            customerId, new InvoiceLineRequest(null, "Consulting", "hour", 2, 535m)) with { VatMode = VatMode.Inclusive });

        updated.Lines.Should().ContainSingle().Which.Description.Should().Be("Consulting");
        updated.Total.Should().Be(1070m);
        updated.VatAmount.Should().Be(70m);
        updated.VatableAmount.Should().Be(1000m);
    }

    [Fact]
    public async Task Draft_can_be_deleted()
    {
        var (customerId, _) = await SeedAsync();
        var created = await Invoices().CreateDraftAsync(Draft(customerId, new InvoiceLineRequest(null, "Fee", "job", 1, 10m)));

        await Invoices().DeleteDraftAsync(created.Id);

        _invoices.Items.Should().BeEmpty();
    }

    // ---------- issuing ----------

    [Fact]
    public async Task Issue_assigns_consecutive_numbers_inside_a_transaction()
    {
        var (customerId, _) = await SeedAsync();
        var first = await Invoices().CreateDraftAsync(Draft(customerId, new InvoiceLineRequest(null, "Fee", "job", 1, 10m)));
        var second = await Invoices().CreateDraftAsync(Draft(customerId, new InvoiceLineRequest(null, "Fee", "job", 1, 10m)));

        var issued1 = await Invoices().IssueAsync(first.Id);
        var issued2 = await Invoices().IssueAsync(second.Id);

        issued1.Status.Should().Be(InvoiceStatus.Issued);
        issued1.DocumentNumber.Should().MatchRegex(@"^INV-\d{6}-0001$");
        issued2.DocumentNumber.Should().MatchRegex(@"^INV-\d{6}-0002$");
        issued1.IssueDate.Should().NotBeNull();
        _uow.Transactions.Should().Be(2);
    }

    [Fact]
    public async Task Issued_invoice_cannot_be_issued_edited_or_deleted()
    {
        var (customerId, _) = await SeedAsync();
        var request = Draft(customerId, new InvoiceLineRequest(null, "Fee", "job", 1, 10m));
        var draft = await Invoices().CreateDraftAsync(request);
        await Invoices().IssueAsync(draft.Id);

        await Invoices().Invoking(s => s.IssueAsync(draft.Id)).Should().ThrowAsync<ConflictException>();
        await Invoices().Invoking(s => s.UpdateDraftAsync(draft.Id, request)).Should().ThrowAsync<ConflictException>();
        await Invoices().Invoking(s => s.DeleteDraftAsync(draft.Id)).Should().ThrowAsync<ConflictException>();
    }

    [Fact]
    public async Task Draft_with_past_due_date_must_be_fixed_before_issuing()
    {
        var (customerId, _) = await SeedAsync();
        var draft = await Invoices().CreateDraftAsync(
            Draft(customerId, new InvoiceLineRequest(null, "Fee", "job", 1, 10m)) with { DueDate = new DateOnly(2000, 1, 1) });

        var act = () => Invoices().IssueAsync(draft.Id);

        (await act.Should().ThrowAsync<ValidationException>()).Which.Errors
            .Should().ContainSingle(e => e.PropertyName == "DueDate");
        _uow.Transactions.Should().Be(0);
    }

    private async Task<(Guid CustomerId, Guid ProductId)> SeedAsync()
    {
        var customer = await Customers().CreateAsync(new("Acme", "0105536000313", null, "Bangkok", null, null));
        var product = await Products().CreateAsync(new("AB-001", "Widget", "ชิ้น", 100.25m));
        return (customer.Id, product.Id);
    }

    private static InvoiceRequest Draft(Guid customerId, params InvoiceLineRequest[] lines) =>
        new(customerId, VatMode.Exclusive, 0m, null, null, lines);
}
