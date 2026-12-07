namespace BBG.Web.UI.Auth;

/// <summary>A new password typed twice. The rule mirrors Identity's policy, which still has the final say.</summary>
public sealed class NewPasswordForm
{
    public const int MinLength = 10;

    public string CurrentPassword { get; set; } = string.Empty;
    public string NewPassword { get; set; } = string.Empty;
    public string Confirm { get; set; } = string.Empty;

    public bool LongEnough => NewPassword.Length >= MinLength;
    public bool HasLetterAndDigit => NewPassword.Any(char.IsLetter) && NewPassword.Any(char.IsDigit);
    public bool Matches => NewPassword.Length > 0 && NewPassword == Confirm;

    /// <summary>What to fix before sending, or null when the form is ready.</summary>
    public string? Problem() =>
        !LongEnough || !HasLetterAndDigit ? $"Use at least {MinLength} characters, with a letter and a digit."
        : !Matches ? "The two new passwords don't match."
        : null;

    public void Clear() => CurrentPassword = NewPassword = Confirm = string.Empty;
}
