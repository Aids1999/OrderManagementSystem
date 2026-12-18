using Microsoft.EntityFrameworkCore;
using OrderManagement.Api.Application;
using OrderManagement.Api.Application.Repositories;
using OrderManagement.Api.Domain;

namespace OrderManagement.Api.Infrastructure;

public sealed class EfOrderRepository(OrdersDbContext db) : IOrderRepository
{
    // EF запоминает исходную версию заказа до вызова SaveChanges.
    public Order? FindById(int id) => db.Orders.Find(id);

    public PageResponse<Order> FindPage(OrderQuery query)
    {
        var orders = db.Orders.AsNoTracking();

        var viewer = query.Viewer;
        if (viewer.Role == UserRole.Customer)
            orders = orders.Where(o => o.CustomerId == viewer.Id);

        else
            // Исполнителю доступны свободные заказы и те, которые он уже принял.
            orders = orders.Where(o => o.ExecutorId == viewer.Id || o.Status == OrderStatus.New);

        if (query.Status is OrderStatus status)
            orders = orders.Where(o => o.Status == status);

        // Считаем все совпадения, а загружаем только выбранную страницу.
        var total = orders.Count();
        var items = orders.OrderByDescending(o => o.Id)
            .Skip((query.Page - 1) * query.PageSize)
            .Take(query.PageSize)
            .ToList();

        var pages = (int)Math.Ceiling((double)total / query.PageSize);
        return new PageResponse<Order>(items, query.Page, query.PageSize, total, pages);
    }

    public void Add(Order order)
    {
        db.Orders.Add(order);
        SaveChanges(); // После INSERT свойство Id заполнит база.
    }

    public void Delete(Order order)
    {
        db.Orders.Remove(order);
        SaveChanges();
    }

    public void SaveChanges()
    {
        try
        {
            db.SaveChanges();
        }
        catch (DbUpdateConcurrencyException)
        {
            // Например, другой исполнитель успел принять этот же заказ.
            throw new AppException(409, "Заказ уже изменился. Обновите список.");
        }
    }
}
