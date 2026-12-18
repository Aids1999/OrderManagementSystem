using System.Globalization;
using System.Net.Mail;

namespace OrderManagement.Api.Domain;

public static class Guard
{
    public static string RequiredString(string? value, string field, int maxLength)
    {
        if (string.IsNullOrWhiteSpace(value))
            throw new DomainException($"{field} обязательно");

        var result = value.Trim();
        if (result.Contains('\0'))
            throw new DomainException($"{field} содержит недопустимый символ");

        if (result.Length > maxLength)
            throw new DomainException($"{field} не должно быть длиннее {maxLength} символов");

        return result;
    }

    public static string Email(string? value)
    {
        var result = RequiredString(value, "Email", 100).ToLowerInvariant();
        try
        {
            if (new MailAddress(result).Address != result)
                throw new FormatException();
        }
        catch (FormatException)
        {
            throw new DomainException("Некорректный email");
        }
        return result;
    }

    public static string Password(string? value)
    {
        // Пробелы в пароле значимы, поэтому здесь не вызываем Trim().
        if (string.IsNullOrWhiteSpace(value) || value.Length is < 8 or > 100)
            throw new DomainException("Длина пароля должна быть от 8 до 100 символов");
        return value;
    }

    public static int PositiveId(int? value, string field)
    {
        if (value is null or <= 0)
            throw new DomainException($"{field} должен быть положительным числом");
        return value.Value;
    }

    public static decimal Price(decimal? value)
    {
        if (value is null or <= 0)
            throw new DomainException("Стоимость должна быть положительной");
        if (value > 9999999999.99m || decimal.Round(value.Value, 2) != value)
            throw new DomainException("Сумма должна помещаться в 10 цифр до запятой и 2 после");
        return value.Value;
    }

    public static DateOnly Date(string? value)
    {
        var result = RequiredString(value, "Срок", 10);
        if (!DateOnly.TryParseExact(result, "yyyy-MM-dd", CultureInfo.InvariantCulture,
                DateTimeStyles.None, out var date))
            throw new DomainException("Срок должен быть датой в формате ГГГГ-ММ-ДД");
        return date;
    }
}
