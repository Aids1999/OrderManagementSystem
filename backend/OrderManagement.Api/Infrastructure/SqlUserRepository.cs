using Npgsql;
using OrderManagement.Api.Application;
using OrderManagement.Api.Application.Repositories;
using OrderManagement.Api.Domain;

namespace OrderManagement.Api.Infrastructure;

public sealed class SqlUserRepository(NpgsqlDataSource database) : IUserRepository
{
    public User? FindById(int id)
    {
        using var command = database.CreateCommand(
            "SELECT id, name, email, password_hash, role FROM users WHERE id = @id");
        command.Parameters.AddWithValue("id", id);
        return ReadUser(command);
    }

    public User? FindByEmail(string email)
    {
        using var command = database.CreateCommand(
            "SELECT id, name, email, password_hash, role FROM users WHERE email = @email");
        command.Parameters.AddWithValue("email", email);
        return ReadUser(command);
    }

    private static User? ReadUser(NpgsqlCommand command)
    {
        using var row = command.ExecuteReader();
        if (!row.Read())
            return null;

        var role = Enum.Parse<UserRole>(row.GetString(4));
        return new User(row.GetInt32(0), row.GetString(1), row.GetString(2), row.GetString(3), role);
    }

    public int NextId()
    {
        // У двух одновременных регистраций будут разные номера.
        using var command = database.CreateCommand("SELECT nextval('users_id_seq')::integer");
        return (int)command.ExecuteScalar()!;
    }

    public void Add(User user)
    {
        using var command = database.CreateCommand("""
            INSERT INTO users (id, name, email, password_hash, role)
            VALUES (@id, @name, @email, @hash, @role)
            """);
        command.Parameters.AddWithValue("hash", user.PasswordHash);
        command.Parameters.AddWithValue("role", user.Role.ToString());
        Save(command, user);
    }

    public void Update(User user)
    {
        // В профиле можно менять только имя и почту.
        using var command = database.CreateCommand(
            "UPDATE users SET name = @name, email = @email WHERE id = @id");
        Save(command, user);
    }

    private static void Save(NpgsqlCommand command, User user)
    {
        command.Parameters.AddWithValue("id", user.Id);
        command.Parameters.AddWithValue("name", user.Name);
        command.Parameters.AddWithValue("email", user.Email);

        try
        {
            command.ExecuteNonQuery();
        }
        catch (PostgresException error) when (error.SqlState == PostgresErrorCodes.UniqueViolation)
        {
            // Уникальность почты проверяется и при одновременных запросах.
            throw new AppException(409, "Пользователь с таким email уже существует");
        }
    }
}
