using DuoVita.Contracts;
using FluentValidation;

namespace DuoVita.Application;

public sealed class LoginRequestValidator : AbstractValidator<LoginRequest>
{
    public LoginRequestValidator()
    {
        RuleFor(request => request.UserName)
            .NotEmpty().WithMessage("userName is required.")
            .MaximumLength(32).WithMessage("userName cannot exceed 32 characters.");
    }
}

public sealed class ProposePurchaseRequestValidator : AbstractValidator<ProposePurchaseRequest>
{
    public ProposePurchaseRequestValidator()
    {
        RuleFor(request => request.ItemId)
            .NotEmpty().WithMessage("itemId is required.")
            .MaximumLength(64).WithMessage("itemId cannot exceed 64 characters.");

        RuleFor(request => request.Quantity)
            .InclusiveBetween(1, 10).WithMessage("quantity must be between 1 and 10.");

        RuleFor(request => request.Note)
            .MaximumLength(280).WithMessage("note cannot exceed 280 characters.");
    }
}

public sealed class ConfirmPurchaseRequestValidator : AbstractValidator<ConfirmPurchaseRequest>
{
}
