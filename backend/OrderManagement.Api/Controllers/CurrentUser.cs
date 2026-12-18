using System.Security.Claims;
using OrderManagement.Api.Application;

namespace OrderManagement.Api.Controllers;

public static class CurrentUser
{
    // sub — номер пользователя из подписанного сервером токена.
    public static int GetId(this ClaimsPrincipal user)
    {
        if (!int.TryParse(user.FindFirstValue("sub"), out var id) || id <= 0)
            throw new AppException(401, "Войдите заново");
        return id;
    }
}
