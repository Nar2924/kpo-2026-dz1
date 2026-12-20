using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using VyshMarket.Contracts;
using VyshMarket.Messaging;

namespace VyshMarket.Orders;

public static class OrderEndpoints
{
    public static void MapOrderEndpoints(this WebApplication app)
    {
        app.MapPost("/orders", CreateOrderAsync)
            .WithSummary("Создать заказ и асинхронно запустить оплату")
            .WithDescription("Amount — положительная сумма в копейках. Заказ создаётся со статусом Pending.")
            .Produces<OrderResponse>(201)
            .ProducesProblem(400);

        app.MapGet("/orders", GetOrdersAsync)
            .WithSummary("Получить список своих заказов")
            .Produces<OrderResponse[]>()
            .ProducesProblem(400);

        app.MapGet("/orders/{orderId:long}", GetOrderAsync)
            .WithSummary("Получить статус своего заказа")
            .Produces<OrderResponse>()
            .ProducesProblem(400)
            .ProducesProblem(404);
    }

    private static async Task<IResult> CreateOrderAsync(
        [FromHeader(Name = "X-User-Id")] long userId,
        MoneyRequest request,
        OrdersDbContext db,
        CancellationToken cancellationToken)
    {
        if (userId <= 0 || request.Amount <= 0)
        {
            return Results.Problem(statusCode: 400, title: "Укажите положительный X-User-Id и сумму в копейках.");
        }

        await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);
        var order = new Order
        {
            UserId = userId,
            Amount = request.Amount,
            CreatedAt = DateTimeOffset.UtcNow
        };

        // SaveChanges obtains a database-generated id; both writes commit together.
        db.Orders.Add(order);
        await db.SaveChangesAsync(cancellationToken);

        var message = new PaymentRequested(Guid.NewGuid(), order.Id, order.UserId, order.Amount);
        db.Outbox.Add(OutboxMessage.Create(message.MessageId, QueueNames.PaymentRequests, message));
        await db.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);

        return Results.Created($"/orders/{order.Id}", order.ToResponse());
    }

    private static async Task<IResult> GetOrdersAsync(
        [FromHeader(Name = "X-User-Id")] long userId,
        OrdersDbContext db,
        CancellationToken cancellationToken)
    {
        if (userId <= 0)
        {
            return Results.Problem(statusCode: 400, title: "X-User-Id должен быть положительным.");
        }

        var orders = await db.Orders.AsNoTracking()
            .Where(x => x.UserId == userId)
            .OrderByDescending(x => x.Id)
            .ToListAsync(cancellationToken);

        return Results.Ok(orders.Select(x => x.ToResponse()).ToArray());
    }

    private static async Task<IResult> GetOrderAsync(
        [FromHeader(Name = "X-User-Id")] long userId,
        long orderId,
        OrdersDbContext db,
        CancellationToken cancellationToken)
    {
        if (userId <= 0 || orderId <= 0)
        {
            return Results.Problem(statusCode: 400, title: "Идентификаторы должны быть положительными.");
        }

        var order = await db.Orders.AsNoTracking()
            .SingleOrDefaultAsync(x => x.Id == orderId && x.UserId == userId, cancellationToken);

        return order is null
            ? Results.Problem(statusCode: 404, title: "Заказ не найден.")
            : Results.Ok(order.ToResponse());
    }
}
