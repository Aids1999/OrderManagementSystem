using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using Microsoft.IdentityModel.Tokens;
using System.Net.Http.Headers;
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

    private async Task Login(HttpClient client, string email)
    {
        var result = await client.PostAsJsonAsync("/api/auth/login", new LoginRequest(email, password));
        result.EnsureSuccessStatusCode();
        var session = await result.Content.ReadFromJsonAsync<SessionResponse>();
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", session!.Token);
    }

    private static OrderRequest Draft(string title = "Логотип") =>
        new(title, "Для сайта", "2027-01-15", 1500);

    private static async Task<OrderResponse> CreateOrder(HttpClient client)
    {
        var result = await client.PostAsJsonAsync(Orders, Draft());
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
        CreateUser(Email, UserRole.Customer);
        await Login(client, Email);
        var profile = new ProfileRequest("Мария", "maria@example.org");
        var result = await client.PutAsJsonAsync("/api/profile", profile);
        result.EnsureSuccessStatusCode();
        var saved = await client.GetFromJsonAsync<UserResponse>("/api/profile");
        Assert.Equal(profile.Email, saved!.Email);
        Assert.Equal(profile.Name, saved.Name);
    }

    [Fact]
    public async Task CreateEditAndDeleteUseTheSameOrder()
    {
        using var client = factory.CreateClient();
        CreateUser(Email, UserRole.Customer);
        await Login(client, Email);
        var order = await CreateOrder(client);
        Assert.Equal("new", order.Status);
        var url = $"{Orders}/{order.Id}";
        var edit = await client.PutAsJsonAsync(url, Draft("Обложка"));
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
        CreateUser(Email, UserRole.Customer);
        await Login(client, Email);
        var first = await CreateOrder(client);
        await CreateOrder(client);
        var url = $"{Orders}?pageSize=1&page=2&status=new";
        var page = await client.GetFromJsonAsync<PageResponse<OrderResponse>>(url);
        Assert.Equal(2, page!.Total);
        Assert.Equal(first.Id, Assert.Single(page.Items).Id);
        var empty = await client.GetFromJsonAsync<PageResponse<OrderResponse>>($"{Orders}?status=completed");
        Assert.Empty(empty!.Items);
    }

    [Fact]
    public async Task InvalidInputDoesNotCreateAnOrder()
    {
        using var client = factory.CreateClient();
        CreateUser(Email, UserRole.Customer);
        await Login(client, Email);
        var result = await client.PostAsJsonAsync(Orders, Draft() with { Price = -1 });
        Assert.Equal(HttpStatusCode.BadRequest, result.StatusCode);
        var url = Orders;
        Assert.Equal(HttpStatusCode.BadRequest, (await client.GetAsync(url + "?pageSize=101")).StatusCode);
        Assert.Empty((await client.GetFromJsonAsync<PageResponse<OrderResponse>>(url))!.Items);
    }

    [Fact]
    public async Task ExecutorAcceptsAndCompletesOrder()
    {
        using var client = factory.CreateClient();
        CreateUser(Email, UserRole.Customer);
        await Login(client, Email);
        var executor = CreateUser("worker@example.org", UserRole.Executor);
        var order = await CreateOrder(client);
        var url = $"{Orders}/{order.Id}";
        await Login(client, executor.Email);
        foreach (var status in new[] { "in_progress", "completed" })
        {
            var result = await client.PatchAsJsonAsync(url, new StatusRequest(status));
            Assert.Equal(HttpStatusCode.NoContent, result.StatusCode);
        }

        await Login(client, Email);
        var saved = await client.GetFromJsonAsync<OrderResponse>(url);
        Assert.Equal("completed", saved!.Status);
        Assert.Equal(executor.Id, saved.ExecutorId);
    }

    [Fact]
    public async Task TwoExecutorsCannotTakeTheSameOrder()
    {
        using var client = factory.CreateClient();
        CreateUser(Email, UserRole.Customer);
        await Login(client, Email);
        var order = await CreateOrder(client);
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
        var saved = await client.GetFromJsonAsync<OrderResponse>($"{Orders}/{order.Id}");
        Assert.Equal(first.Id, saved!.ExecutorId);
    }

    [Fact]
    public async Task PrivateRoutesRequireLogin()
    {
        using var client = factory.CreateClient();
        Assert.Equal(HttpStatusCode.Unauthorized, (await client.GetAsync(Orders)).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await client.GetAsync("/api/profile")).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await client.PostAsJsonAsync(Orders, Draft())).StatusCode);
    }

    [Fact]
    public async Task WrongPasswordAndUnknownUserGiveTheSameError()
    {
        using var client = factory.CreateClient();
        CreateUser(Email, UserRole.Customer);
        var wrong = new LoginRequest(Email, Guid.NewGuid().ToString());
        var first = await client.PostAsJsonAsync("/api/auth/login", wrong);
        var second = await client.PostAsJsonAsync("/api/auth/login", wrong with { Email = "absent@example.org" });
        Assert.Equal(HttpStatusCode.Unauthorized, first.StatusCode);
        Assert.Equal(first.StatusCode, second.StatusCode);
        Assert.Equal(await first.Content.ReadAsStringAsync(), await second.Content.ReadAsStringAsync());
    }

    [Fact]
    public async Task RegistrationCannotGrantExecutorRights()
    {
        using var client = factory.CreateClient();
        var input = new { name = "Анна", email = Email, password, role = "executor" };
        var result = await client.PostAsJsonAsync("/api/auth/register", input);
        var session = await result.Content.ReadFromJsonAsync<SessionResponse>();
        Assert.Equal("customer", session!.User.Role);
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", session.Token);
        var order = await CreateOrder(client);
        var accept = await client.PatchAsJsonAsync($"{Orders}/{order.Id}", new StatusRequest("in_progress"));
        Assert.Equal(HttpStatusCode.Forbidden, accept.StatusCode);
    }

    [Fact]
    public async Task AnotherCustomerCannotReadOrChangeTheOrder()
    {
        using var client = factory.CreateClient();
        var owner = CreateUser(Email, UserRole.Customer);
        await Login(client, Email);
        var order = await CreateOrder(client);
        var other = CreateUser("other@example.org", UserRole.Customer);
        await Login(client, other.Email);

        // Прежний параметр userId не должен влиять на права.
        var url = $"{Orders}/{order.Id}?userId={owner.Id}";
        var list = await client.GetFromJsonAsync<PageResponse<OrderResponse>>($"{Orders}?userId={owner.Id}");
        Assert.Empty(list!.Items);
        Assert.Equal(HttpStatusCode.Forbidden, (await client.GetAsync(url)).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await client.PutAsJsonAsync(url, Draft("Замена"))).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await client.DeleteAsync(url)).StatusCode);

        var profile = new { userId = owner.Id, name = "Другое имя", email = other.Email };
        var result = await client.PutAsJsonAsync("/api/profile", profile);
        Assert.Equal(other.Id, (await result.Content.ReadFromJsonAsync<UserResponse>())!.Id);
        await Login(client, Email);
        Assert.Equal(order, await client.GetFromJsonAsync<OrderResponse>(url));
        Assert.Equal(owner, await client.GetFromJsonAsync<UserResponse>("/api/profile"));
    }

    [Fact]
    public async Task ExecutorCannotCreateOrFinishAnotherPersonsOrder()
    {
        using var client = factory.CreateClient();
        CreateUser(Email, UserRole.Customer);
        await Login(client, Email);
        var order = await CreateOrder(client);
        var first = CreateUser("first@example.org", UserRole.Executor);
        var second = CreateUser("second@example.org", UserRole.Executor);
        var url = $"{Orders}/{order.Id}";
        await Login(client, first.Email);
        var accept = await client.PatchAsJsonAsync(url, new StatusRequest("in_progress"));
        accept.EnsureSuccessStatusCode();

        await Login(client, second.Email);
        var complete = await client.PatchAsJsonAsync(url, new StatusRequest("completed"));
        Assert.Equal(HttpStatusCode.Forbidden, complete.StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await client.PostAsJsonAsync(Orders, Draft())).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await client.GetAsync(url)).StatusCode);
        Assert.Empty((await client.GetFromJsonAsync<PageResponse<OrderResponse>>(Orders))!.Items);
    }

    [Fact]
    public async Task ExpiredTokenIsRejectedEvenWithTheRightSignature()
    {
        using var client = factory.CreateClient();
        var user = CreateUser(Email, UserRole.Customer);
        var key = new SymmetricSecurityKey(Convert.FromBase64String(factory.Key));
        var expired = new JwtSecurityToken(
            "OrderManagement.Api", "OrderManagement.Client",
            [new Claim("sub", user.Id.ToString()), new Claim("role", user.Role)],
            expires: DateTime.UtcNow.AddMinutes(-1),
            signingCredentials: new SigningCredentials(key, SecurityAlgorithms.HmacSha256));
        var token = new JwtSecurityTokenHandler().WriteToken(expired);
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);
        Assert.Equal(HttpStatusCode.Unauthorized, (await client.GetAsync(Orders)).StatusCode);
    }
}
