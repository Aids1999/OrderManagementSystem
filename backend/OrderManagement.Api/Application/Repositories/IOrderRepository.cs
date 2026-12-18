using OrderManagement.Api.Domain;

namespace OrderManagement.Api.Application.Repositories;

public sealed record OrderQuery(
    User Viewer,
    OrderStatus? Status,
    int Page,
    int PageSize);

public interface IOrderRepository
{
    Order? FindById(int id);
    PageResponse<Order> FindPage(OrderQuery query);
    void Add(Order order);
    void SaveChanges();
    void Delete(Order order);
}
