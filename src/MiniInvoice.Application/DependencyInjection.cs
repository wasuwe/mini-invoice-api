using FluentValidation;
using Microsoft.Extensions.DependencyInjection;
using MiniInvoice.Application.Approvals;
using MiniInvoice.Application.Auth;
using MiniInvoice.Application.CreditNotes;
using MiniInvoice.Application.Customers;
using MiniInvoice.Application.Invoices;
using MiniInvoice.Application.Payments;
using MiniInvoice.Application.Products;
using MiniInvoice.Application.Reports;
using MiniInvoice.Application.Settings;

namespace MiniInvoice.Application;

public static class DependencyInjection
{
    public static IServiceCollection AddApplication(this IServiceCollection services)
    {
        services.AddValidatorsFromAssembly(typeof(DependencyInjection).Assembly);
        services.AddSingleton(TimeProvider.System);

        services.AddScoped<CustomerService>();
        services.AddScoped<ProductService>();
        services.AddScoped<InvoiceService>();
        services.AddScoped<InvoiceDocumentService>();
        services.AddScoped<PaymentService>();
        services.AddScoped<CreditNoteService>();
        services.AddScoped<SalesTaxReportService>();
        services.AddScoped<DashboardService>();
        services.AddScoped<AuthService>();
        services.AddScoped<SettingsService>();
        services.AddScoped<ApprovalService>();

        return services;
    }
}
