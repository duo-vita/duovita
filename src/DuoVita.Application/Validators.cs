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

public sealed class SaveReminderSettingsRequestValidator : AbstractValidator<SaveReminderSettingsRequest>
{
    public SaveReminderSettingsRequestValidator()
    {
        RuleFor(request => request.IanaTimeZone)
            .MaximumLength(64).WithMessage("ianaTimeZone cannot exceed 64 characters.");

        RuleFor(request => request.QuietStart)
            .MaximumLength(8).WithMessage("quietStart cannot exceed 8 characters.");

        RuleFor(request => request.QuietEnd)
            .MaximumLength(8).WithMessage("quietEnd cannot exceed 8 characters.");
    }
}
