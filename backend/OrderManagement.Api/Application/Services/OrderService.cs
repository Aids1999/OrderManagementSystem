using OrderManagement.Api.Application.Repositories;
using OrderManagement.Api.Domain;

namespace OrderManagement.Api.Application.Services;

public sealed class OrderService(IOrderRepository orders, IUserRepository users)
{
    public PageResponse<OrderResponse> GetPage(
        int? userId,
        string? statusValue,
        int? pageValue,
        int? pageSizeValue)
    {
        var user = FindUser(userId);
        var page = Guard.PositiveId(pageValue, "Номер страницы");
        var pageSize = Guard.PositiveId(pageSizeValue, "Размер страницы");
        if ((long)(page - 1) * pageSize > int.MaxValue)
            throw new DomainException("Слишком большой номер страницы");
        if (pageSize > 100)
            throw new DomainException("Размер страницы не должен превышать 100");

        var query = new OrderQuery(user, ParseStatus(statusValue), page, pageSize);

        var result = orders.FindPage(query);
        return new PageResponse<OrderResponse>(
            result.Items.Select(order => order.ToResponse()).ToList(),
            result.Page,
            result.PageSize,
            result.Total,
            result.TotalPages);
    }

    public OrderResponse GetById(int? id, int? userId)
    {
        var user = FindUser(userId);
        var order = FindOrder(id);
        var visible = user.Role == UserRole.Customer
            ? order.CustomerId == user.Id
            : order.Status == OrderStatus.New || order.ExecutorId == user.Id;

        if (!visible)
            throw new AppException(403, "Нет доступа к заказу");

        return order.ToResponse();
    }

    public OrderResponse Create(int userId, OrderRequest? request)
    {
        if (request is null)
            throw new DomainException("Данные заказа обязательны");

        var user = FindUser(userId);
        if (user.Role != UserRole.Customer)
            throw new AppException(403, "Заказы создаёт только заказчик");

        var order = new Order(user.Id, request.Title, request.Description,
            request.Deadline, request.Price);
        orders.Add(order);
        return order.ToResponse();
    }

    public void Update(int? id, int userId, OrderRequest? request)
    {
        if (request is null)
            throw new DomainException("Данные заказа обязательны");

        var user = FindUser(userId);
        var order = FindOrder(id);
        if (user.Id != order.CustomerId || order.Status != OrderStatus.New)
            throw new AppException(403, "Изменять можно только свой новый заказ");

        order.Update(request.Title, request.Description, request.Deadline, request.Price, user);
        orders.SaveChanges();
    }

    public void Delete(int? id, int? userId)
    {
        var user = FindUser(userId);
        var order = FindOrder(id);
        if (user.Id != order.CustomerId || order.Status != OrderStatus.New)
            throw new AppException(403, "Удалять можно только свой новый заказ");

        orders.Delete(order);
    }

    public void ChangeStatus(int? id, int userId, StatusRequest? request)
    {
        if (request is null)
            throw new DomainException("Новый статус обязателен");

        var user = FindUser(userId);
        var order = FindOrder(id);

        // Даже исполнитель не может завершить заказ, который принял кто-то другой.
        if (user.Role != UserRole.Executor || (order.ExecutorId != null && order.ExecutorId != user.Id))
            throw new AppException(403, "Этот заказ вам недоступен");

        if (request.Status == "in_progress")
            order.Accept(user);
        else if (request.Status == "completed")
            order.Complete(user);
        else
            throw new DomainException("Допустимый статус: in_progress или completed");

        orders.SaveChanges();
    }

    private User FindUser(int? id)
    {
        var userId = Guard.PositiveId(id, "Идентификатор пользователя");
        return users.FindById(userId) ?? throw new AppException(404, "Пользователь не найден");
    }

    private Order FindOrder(int? id)
    {
        var orderId = Guard.PositiveId(id, "Идентификатор заказа");
        return orders.FindById(orderId) ?? throw new AppException(404, "Заказ не найден");
    }

    private static OrderStatus? ParseStatus(string? value)
    {
        return value switch
        {
            null or "all" => null,
            "new" => OrderStatus.New,
            "in_progress" => OrderStatus.InProgress,
            "completed" => OrderStatus.Completed,
            _ => throw new DomainException("Некорректный статус")
        };
    }
}
