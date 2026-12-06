using BBG.Identity.Application.Abstractions;

namespace BBG.Identity.Application.UseCases;

internal sealed class DefaultPasswordPolicy : IPasswordPolicy
{
    public bool IsSatisfiedBy(string password) =>
        !string.IsNullOrEmpty(password) && password.Length >= 10 && password.Any(char.IsLetter) && password.Any(char.IsDigit);
}
