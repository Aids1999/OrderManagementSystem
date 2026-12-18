using OrderManagement.Api.Domain;

namespace OrderManagement.Tests;

public class OrderTests
{
    private static User Executor(int id) =>
        new(id, "Исполнитель", $"user{id}@example.org", Guid.NewGuid().ToString(), UserRole.Executor);

    [Fact]
    public void OnlyTheAssignedExecutorCanComplete()
    {
        var order = new Order(1, "Логотип", "Для сайта", "2027-01-15", 800);
        order.Accept(Executor(2));

        Assert.Throws<DomainException>(() => order.Complete(Executor(3)));
        Assert.Equal(OrderStatus.InProgress, order.Status);
        order.Complete(Executor(2));
        Assert.Equal(OrderStatus.Completed, order.Status);
    }

    [Theory]
    [InlineData("-1")]
    [InlineData("0")]
    [InlineData("0.001")]
    [InlineData("10000000000")]
    public void InvalidPriceIsRejected(string input)
    {
        var price = decimal.Parse(input, System.Globalization.CultureInfo.InvariantCulture);
        Assert.Throws<DomainException>(() => new Order(1, "Заказ", "Описание", "2027-01-15", price));
    }

    [Fact]
    public void DeadlineMustBeARealDate()
    {
        Assert.Throws<DomainException>(() => new Order(1, "Заказ", "Описание", "2027-02-29", 500));
    }
}
