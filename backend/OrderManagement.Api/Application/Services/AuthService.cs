using Microsoft.AspNetCore.Identity;
using OrderManagement.Api.Application.Repositories;
using OrderManagement.Api.Domain;

namespace OrderManagement.Api.Application.Services;

public sealed class AuthService(IUserRepository users)
{
    private readonly PasswordHasher<string> hasher = new();

    public UserResponse Login(LoginRequest request)
    {
        var email = Guard.Email(request.Email);
        var user = users.FindByEmail(email);

        // Одинаковое сообщение для неизвестного адреса и неверного пароля.
        if (user is null || string.IsNullOrEmpty(request.Password) || request.Password.Length > 100 ||
            hasher.VerifyHashedPassword(email, user.PasswordHash, request.Password) == PasswordVerificationResult.Failed)
            throw new AppException(401, "Неверный email или пароль");

        return user.ToResponse();
    }

    public UserResponse Register(RegisterRequest request, UserRole role = UserRole.Customer)
    {
        var name = Guard.RequiredString(request.Name, "Имя", 100);
        var email = Guard.Email(request.Email);
        var password = Guard.Password(request.Password);

        // Хеш уже содержит случайную соль. Исходный пароль в БД не передаём.
        var hash = hasher.HashPassword(email, password);
        var user = new User(users.NextId(), name, email, hash, role);
        users.Add(user);
        return user.ToResponse();
    }
}
