using Microsoft.AspNetCore.Mvc;
using OrderManagement.Api.Application;
using OrderManagement.Api.Application.Services;

namespace OrderManagement.Api.Controllers;

[ApiController]
[Route("api/profile")]
public sealed class ProfileController(ProfileService service) : ControllerBase
{
    [HttpGet]
    public ActionResult<UserResponse> Get()
    {
        return Ok(service.Get(User.GetId()));
    }

    [HttpPut]
    public ActionResult<UserResponse> Update(ProfileRequest request)
    {
        return Ok(service.Update(User.GetId(), request));
    }
}
