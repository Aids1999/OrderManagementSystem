using System.Text.Json.Serialization;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Authorization;
using Microsoft.EntityFrameworkCore;
using Npgsql;
using OrderManagement.Api.Application;
using OrderManagement.Api.Domain;
using OrderManagement.Api.Application.Repositories;
using OrderManagement.Api.Application.Services;
using OrderManagement.Api.Infrastructure;
using OrderManagement.Api.Middleware;

var builder = WebApplication.CreateBuilder(args);

builder.Services.AddControllers().AddJsonOptions(options =>
    options.JsonSerializerOptions.Converters.Add(new JsonStringEnumConverter()));
builder.Services.AddEndpointsApiExplorer();
builder.Services.AddSwaggerGen();

// SQL и EF используют один пул подключений к одной базе.
var connection = builder.Configuration.GetConnectionString("Orders")
    ?? throw new InvalidOperationException("Укажите ConnectionStrings__Orders");
builder.Services.AddSingleton(_ => NpgsqlDataSource.Create(connection));
builder.Services.AddDbContext<OrdersDbContext>((services, options) =>
    options.UseNpgsql(services.GetRequiredService<NpgsqlDataSource>()));

builder.Services.AddScoped<IUserRepository, SqlUserRepository>();
builder.Services.AddScoped<IOrderRepository, EfOrderRepository>();
builder.Services.AddScoped<AuthService>();
builder.Services.AddScoped<ProfileService>();
builder.Services.AddScoped<OrderService>();

builder.Services.AddCors(options => options.AddDefaultPolicy(policy =>
    policy.WithOrigins("http://localhost:4200", "http://127.0.0.1:4200")
        .AllowAnyHeader()
        .AllowAnyMethod()));

var secret = builder.Configuration["JwtKey"]
    ?? throw new InvalidOperationException("Передайте JwtKey через переменные окружения");
var tokens = new TokenService(secret);
builder.Services.AddSingleton(tokens);

builder.Services.AddAuthentication(JwtBearerDefaults.AuthenticationScheme)
    .AddJwtBearer(options =>
    {
        options.MapInboundClaims = false; // Сохраняем имена полей sub и role.
        options.TokenValidationParameters = tokens.ValidationRules();
    });

builder.Services.AddAuthorization(options =>
{
    // Новый метод по умолчанию требует входа. Исключения помечаем явно.
    options.FallbackPolicy = new AuthorizationPolicyBuilder().RequireAuthenticatedUser().Build();
});

var app = builder.Build();

// Создать исполнителя можно только с консоли сервера.
if (args.Contains("--add-executor"))
{
    using var scope = app.Services.CreateScope();
    var auth = scope.ServiceProvider.GetRequiredService<AuthService>();
    var account = new RegisterRequest("Исполнитель", builder.Configuration["ExecutorEmail"],
        builder.Configuration["ExecutorPassword"]);
    auth.Register(account, UserRole.Executor);
    Console.WriteLine("Исполнитель добавлен");
    return;
}

app.UseMiddleware<ErrorHandlerMiddleware>();
app.UseCors();
app.UseAuthentication(); // Проверяем подпись и срок действия токена.
app.UseAuthorization();  // Сопоставляем роль с требованием метода.

if (app.Environment.IsDevelopment())
{
    app.UseSwagger();
    app.UseSwaggerUI();
}
app.MapControllers();
app.MapGet("/api/health", () => Results.Ok(new { status = "ok" })).AllowAnonymous();

app.Run();

public partial class Program { }
