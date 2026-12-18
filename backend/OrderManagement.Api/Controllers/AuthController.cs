using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using OrderManagement.Api.Application;
using OrderManagement.Api.Application.Services;

namespace OrderManagement.Api.Controllers;

[ApiController]
[Route("api/auth")]
public sealed class AuthController(AuthService service, TokenService tokens) : ControllerBase
{
    [AllowAnonymous]
    [HttpPost("login")]
    public ActionResult<SessionResponse> Login(LoginRequest request)
    {
        var user = service.Login(request);
        return Ok(new SessionResponse(user, tokens.Create(user)));
    }

    [AllowAnonymous]
    [HttpPost("register")]
    public ActionResult<SessionResponse> Register(RegisterRequest request)
    {
        var user = service.Register(request);
        return Created("/api/profile", new SessionResponse(user, tokens.Create(user)));
    }
}
