using CoffeeCodex.Domain.Profiles;
using FluentValidation;

namespace CoffeeCodex.Application.Profiles;

public sealed class UpdateProfileCommandValidator : AbstractValidator<UpdateProfileCommand>
{
    public UpdateProfileCommandValidator()
    {
        RuleFor(command => command.Handle)
            .NotEmpty()
            .Length(Profile.HandleMinLength, Profile.HandleMaxLength)
            .Matches("^[a-z0-9]+(-[a-z0-9]+)*$")
            .WithMessage("Use lowercase letters, numbers and single dashes.")
            .Must(handle => !Handles.IsReserved(handle))
            .WithMessage("This handle is reserved.");

        RuleFor(command => command.DisplayName)
            .NotEmpty()
            .MaximumLength(Profile.DisplayNameMaxLength);
    }
}
