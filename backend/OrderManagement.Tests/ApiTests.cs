using System.Net;
using System.Net.Http.Json;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;
using OrderManagement.Api.Application;
using OrderManagement.Api.Application.Services;
using OrderManagement.Api.Application.Repositories;
using OrderManagement.Api.Domain;
using OrderManagement.Api.Infrastructure;

namespace OrderManagement.Tests;

[Trait("Category", "PostgreSQL")]
public class ApiTests : IDisposable
{
    private readonly OrdersFactory factory = new();
    private readonly string password = Guid.NewGuid().ToString("N");
    private const string Email = "customer@example.org";
    private const string Orders = "/api/orders";

    public void Dispose() => factory.Dispose();

    private UserResponse CreateUser(string email, UserRole role)
    {
        using var scope = factory.Services.CreateScope();
        var auth = scope.ServiceProvider.GetRequiredService<AuthService>();
        return auth.Register(new RegisterRequest("Аида", email, password), role);
    }

    private static OrderRequest Draft(int userId, string title = "Логотип") =>
        new(userId, title, "Для сайта", "2027-01-15", 1500);

    private static async Task<OrderResponse> CreateOrder(HttpClient client, int userId)
    {
        var result = await client.PostAsJsonAsync(Orders, Draft(userId));
        Assert.Equal(HttpStatusCode.Created, result.StatusCode);
        return (await result.Content.ReadFromJsonAsync<OrderResponse>())!;
    }

    [Fact]
    public async Task RegistrationAndLoginDoNotExposePassword()
    {
        using var client = factory.CreateClient();
        var request = new RegisterRequest("О'Коннор", Email, password);
        var created = await client.PostAsJsonAsync("/api/auth/register", request);
        Assert.Equal(HttpStatusCode.Created, created.StatusCode);
        Assert.DoesNotContain("password", await created.Content.ReadAsStringAsync(), StringComparison.OrdinalIgnoreCase);

        var login = await client.PostAsJsonAsync("/api/auth/login", new LoginRequest(Email, password));
        Assert.Equal(HttpStatusCode.OK, login.StatusCode);
        using var db = new NpgsqlConnection(factory.Connection);
        db.Open();
        using var command = new NpgsqlCommand("SELECT password_hash FROM users", db);
        var hash = Assert.IsType<string>(command.ExecuteScalar());
        Assert.NotEmpty(hash);
        Assert.NotEqual(password, hash);
    }

    [Fact]
    public async Task EmailIsUniqueAndValidated()
    {
        using var client = factory.CreateClient();
        CreateUser(Email, UserRole.Customer);
        var duplicate = new RegisterRequest("Имя", Email.ToUpperInvariant(), password);
        var result = await client.PostAsJsonAsync("/api/auth/register", duplicate);
        Assert.Equal(HttpStatusCode.Conflict, result.StatusCode);
        result = await client.PostAsJsonAsync("/api/auth/register", duplicate with { Email = "ошибка" });
        Assert.Equal(HttpStatusCode.BadRequest, result.StatusCode);
    }

    [Fact]
    public async Task ProfileIsReadBackThroughSql()
    {
        using var client = factory.CreateClient();
        var user = CreateUser(Email, UserRole.Customer);
        var profile = new ProfileRequest(user.Id, "Мария", "maria@example.org");
        var result = await client.PutAsJsonAsync("/api/profile", profile);
        result.EnsureSuccessStatusCode();
        var saved = await client.GetFromJsonAsync<UserResponse>($"/api/profile?userId={user.Id}");
        Assert.Equal(profile.Email, saved!.Email);
        Assert.Equal(profile.Name, saved.Name);
    }

    [Fact]
    public async Task CreateEditAndDeleteUseTheSameOrder()
    {
        using var client = factory.CreateClient();
        var user = CreateUser(Email, UserRole.Customer);
        var order = await CreateOrder(client, user.Id);
        Assert.Equal("new", order.Status);
        var url = $"{Orders}/{order.Id}?userId={user.Id}";
        var edit = await client.PutAsJsonAsync(url, Draft(user.Id, "Обложка"));
        Assert.Equal(HttpStatusCode.NoContent, edit.StatusCode);
        var saved = await client.GetFromJsonAsync<OrderResponse>(url);
        Assert.Equal("Обложка", saved!.Title);
        Assert.Equal(HttpStatusCode.NoContent, (await client.DeleteAsync(url)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await client.GetAsync(url)).StatusCode);
    }

    [Fact]
    public async Task FilterIsAppliedBeforePagination()
    {
        using var client = factory.CreateClient();
        var user = CreateUser(Email, UserRole.Customer);
        var first = await CreateOrder(client, user.Id);
        await CreateOrder(client, user.Id);
        var url = $"{Orders}?userId={user.Id}&pageSize=1&page=2&status=new";
        var page = await client.GetFromJsonAsync<PageResponse<OrderResponse>>(url);
        Assert.Equal(2, page!.Total);
        Assert.Equal(first.Id, Assert.Single(page.Items).Id);
        var empty = await client.GetFromJsonAsync<PageResponse<OrderResponse>>($"{Orders}?userId={user.Id}&status=completed");
        Assert.Empty(empty!.Items);
    }

    [Fact]
    public async Task InvalidInputDoesNotCreateAnOrder()
    {
        using var client = factory.CreateClient();
        var user = CreateUser(Email, UserRole.Customer);
        var result = await client.PostAsJsonAsync(Orders, Draft(user.Id) with { Price = -1 });
        Assert.Equal(HttpStatusCode.BadRequest, result.StatusCode);
        var url = $"{Orders}?userId={user.Id}";
        Assert.Equal(HttpStatusCode.BadRequest, (await client.GetAsync(url + "&pageSize=101")).StatusCode);
        Assert.Empty((await client.GetFromJsonAsync<PageResponse<OrderResponse>>(url))!.Items);
    }

    [Fact]
    public async Task ExecutorAcceptsAndCompletesOrder()
    {
        using var client = factory.CreateClient();
        var customer = CreateUser(Email, UserRole.Customer);
        var executor = CreateUser("worker@example.org", UserRole.Executor);
        var order = await CreateOrder(client, customer.Id);
        var url = $"{Orders}/{order.Id}";
        foreach (var status in new[] { "in_progress", "completed" })
        {
            var result = await client.PatchAsJsonAsync(url, new StatusRequest(executor.Id, status));
            Assert.Equal(HttpStatusCode.NoContent, result.StatusCode);
        }

        var saved = await client.GetFromJsonAsync<OrderResponse>($"{url}?userId={customer.Id}");
        Assert.Equal("completed", saved!.Status);
        Assert.Equal(executor.Id, saved.ExecutorId);
    }

    [Fact]
    public async Task TwoExecutorsCannotTakeTheSameOrder()
    {
        using var client = factory.CreateClient();
        var customer = CreateUser(Email, UserRole.Customer);
        var order = await CreateOrder(client, customer.Id);
        var first = CreateUser("one@example.org", UserRole.Executor);
        var second = CreateUser("two@example.org", UserRole.Executor);

        // Два запроса успели прочитать свободный заказ до первого сохранения.
        using var a = factory.Services.CreateScope();
        using var b = factory.Services.CreateScope();
        var db1 = a.ServiceProvider.GetRequiredService<OrdersDbContext>();
        var db2 = b.ServiceProvider.GetRequiredService<OrdersDbContext>();
        var users = a.ServiceProvider.GetRequiredService<IUserRepository>();
        db1.Orders.Find(order.Id)!.Accept(users.FindById(first.Id)!);
        db2.Orders.Find(order.Id)!.Accept(users.FindById(second.Id)!);
        new EfOrderRepository(db1).SaveChanges();
        var conflict = Assert.Throws<AppException>(() => new EfOrderRepository(db2).SaveChanges());
        Assert.Equal(409, conflict.StatusCode);
        var saved = await client.GetFromJsonAsync<OrderResponse>($"{Orders}/{order.Id}?userId={customer.Id}");
        Assert.Equal(first.Id, saved!.ExecutorId);
    }
}
