using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using OrderManagement.Api.Application;
using OrderManagement.Api.Application.Services;

namespace OrderManagement.Api.Controllers;

[ApiController]
[Route("api/orders")]
public sealed class OrdersController(OrderService service) : ControllerBase
{
    [HttpGet]
    public ActionResult<PageResponse<OrderResponse>> GetPage(
        [FromQuery] string? status = "all",
        [FromQuery] int? page = 1,
        [FromQuery] int? pageSize = 20)
    {
        return Ok(service.GetPage(User.GetId(), status, page, pageSize));
    }

    [HttpGet("{id:int}")]
    public ActionResult<OrderResponse> GetById(int id)
    {
        return Ok(service.GetById(id, User.GetId()));
    }

    [Authorize(Roles = "customer")]
    [HttpPost]
    public ActionResult<OrderResponse> Create(OrderRequest request)
    {
        var order = service.Create(User.GetId(), request);
        return CreatedAtAction(nameof(GetById), new { id = order.Id }, order);
    }

    [Authorize(Roles = "customer")]
    [HttpPut("{id:int}")]
    public IActionResult Update(int id, OrderRequest request)
    {
        service.Update(id, User.GetId(), request);
        return NoContent();
    }

    [Authorize(Roles = "executor")]
    [HttpPatch("{id:int}")]
    public IActionResult ChangeStatus(int id, StatusRequest request)
    {
        service.ChangeStatus(id, User.GetId(), request);
        return NoContent();
    }

    [Authorize(Roles = "customer")]
    [HttpDelete("{id:int}")]
    public IActionResult Delete(int id)
    {
        service.Delete(id, User.GetId());
        return NoContent();
    }
}
