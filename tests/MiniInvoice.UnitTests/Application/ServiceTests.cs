using FluentAssertions;
using FluentValidation;
using MiniInvoice.Application.Common;
using MiniInvoice.Application.Customers;
using MiniInvoice.Application.Products;
using MiniInvoice.Domain.Customers;
using MiniInvoice.Domain.Products;

namespace MiniInvoice.UnitTests.Application;

public class ServiceTests
{
    private readonly FakeCustomers _customers = new();
    private readonly FakeProducts _products = new();
    private readonly FakeUnitOfWork _uow = new();

    private CustomerService Customers() =>
        new(_customers, _uow, new CustomerRequestValidator(), new PageQueryValidator(), TimeProvider.System);

    private ProductService Products() =>
        new(_products, _uow, new ProductRequestValidator(), new PageQueryValidator(), TimeProvider.System);

    [Fact]
    public async Task Create_customer_defaults_branch_to_head_office_and_saves()
    {
        var created = await Customers().CreateAsync(new("Acme", "0105536000313", null, null, null, null));

        created.BranchCode.Should().Be("00000");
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

    private sealed class FakeUnitOfWork : IUnitOfWork
    {
        public int Saves { get; private set; }

        public Task SaveChangesAsync(CancellationToken cancellationToken = default)
        {
            Saves++;
            return Task.CompletedTask;
        }
    }

    private sealed class FakeCustomers : ICustomerRepository
    {
        public List<Customer> Items { get; } = [];

        public Task<Customer?> FindAsync(Guid id, CancellationToken cancellationToken = default) =>
            Task.FromResult(Items.FirstOrDefault(c => c.Id == id));

        public Task<bool> ExistsAsync(string taxId, string branchCode, Guid? excludeId, CancellationToken cancellationToken = default) =>
            Task.FromResult(Items.Any(c => c.TaxId == taxId && c.BranchCode == branchCode && c.Id != excludeId));

        public Task<PagedResult<Customer>> ListAsync(PageQuery query, CancellationToken cancellationToken = default) =>
            Task.FromResult(new PagedResult<Customer>(Items.Skip(query.Skip).Take(query.PageSize).ToList(), query.Page, query.PageSize, Items.Count));

        public void Add(Customer customer) => Items.Add(customer);

        public void Remove(Customer customer) => Items.Remove(customer);
    }

    private sealed class FakeProducts : IProductRepository
    {
        public List<Product> Items { get; } = [];

        public Task<Product?> FindAsync(Guid id, CancellationToken cancellationToken = default) =>
            Task.FromResult(Items.FirstOrDefault(p => p.Id == id));

        public Task<bool> SkuExistsAsync(string sku, Guid? excludeId, CancellationToken cancellationToken = default) =>
            Task.FromResult(Items.Any(p => p.Sku == sku && p.Id != excludeId));

        public Task<PagedResult<Product>> ListAsync(PageQuery query, CancellationToken cancellationToken = default) =>
            Task.FromResult(new PagedResult<Product>(Items.Skip(query.Skip).Take(query.PageSize).ToList(), query.Page, query.PageSize, Items.Count));

        public void Add(Product product) => Items.Add(product);

        public void Remove(Product product) => Items.Remove(product);
    }
}
