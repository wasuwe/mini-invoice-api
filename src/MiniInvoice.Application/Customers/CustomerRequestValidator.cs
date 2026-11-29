using FluentValidation;
using MiniInvoice.Domain.Common;
using MiniInvoice.Domain.Customers;

namespace MiniInvoice.Application.Customers;

public sealed class CustomerRequestValidator : AbstractValidator<CustomerRequest>
{
    public CustomerRequestValidator()
    {
        RuleFor(r => r.Name).NotEmpty().MaximumLength(Customer.NameMaxLength);

        RuleFor(r => r.TaxId)
            .NotEmpty()
            .Must(ThaiTaxId.IsValid)
            .WithMessage("'Tax Id' must be a valid 13-digit Thai tax ID.");

        RuleFor(r => r.BranchCode)
            .Must(BranchCode.IsValid)
            .When(r => r.BranchCode is not null)
            .WithMessage("'Branch Code' must be 5 digits (00000 = head office).");

        RuleFor(r => r.Address).MaximumLength(Customer.AddressMaxLength);

        RuleFor(r => r.Email)
            .MaximumLength(Customer.EmailMaxLength)
            .EmailAddress()
            .When(r => !string.IsNullOrWhiteSpace(r.Email));

        RuleFor(r => r.Phone).MaximumLength(Customer.PhoneMaxLength);
    }
}
