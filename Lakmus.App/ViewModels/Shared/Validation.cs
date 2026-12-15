using System.Text.RegularExpressions;

namespace Lakmus.App.ViewModels.Shared;

/// <summary>Клиентская валидация ввода (до вызова сервиса).</summary>
public static partial class InputValidation
{
    [GeneratedRegex(@"^\+7\d{10}$")]
    private static partial Regex PhoneRegex();

    /// <summary>Приводит «8 (900) 123-45-67», «+7 900 123 45 67» и т.п. к виду +7XXXXXXXXXX.</summary>
    public static string NormalizePhone(string? input)
    {
        if (string.IsNullOrWhiteSpace(input)) return string.Empty;
        var digits = new string(input.Where(char.IsDigit).ToArray());
        if (digits.Length == 11 && (digits[0] == '8' || digits[0] == '7')) return "+7" + digits[1..];
        if (digits.Length == 10) return "+7" + digits;
        return input.Trim();
    }

    public static string? ValidatePhone(string? phone)
    {
        if (string.IsNullOrWhiteSpace(phone) || phone.Trim() == "+7") return "Введите номер телефона.";
        return PhoneRegex().IsMatch(NormalizePhone(phone)) ? null : "Телефон в формате +7XXXXXXXXXX (10 цифр после +7).";
    }

    public static string? ValidateFullName(string? name)
    {
        if (string.IsNullOrWhiteSpace(name)) return "Введите ФИО.";
        if (name.Trim().Length < 2) return "Слишком короткое имя.";
        if (name.Trim().Length > 150) return "Слишком длинное имя.";
        return null;
    }

    public static string? ValidatePassword(string? password)
    {
        if (string.IsNullOrEmpty(password)) return "Введите пароль.";
        return password.Length < 6 ? "Пароль — не меньше 6 символов." : null;
    }

    public static string FirstName(string? fullName)
    {
        var parts = (fullName ?? string.Empty).Split(' ', StringSplitOptions.RemoveEmptyEntries);
        // «Фамилия Имя Отчество» → Имя; «Имя Фамилия» → Имя
        return parts.Length >= 3 ? parts[1] : parts.FirstOrDefault() ?? string.Empty;
    }
}
