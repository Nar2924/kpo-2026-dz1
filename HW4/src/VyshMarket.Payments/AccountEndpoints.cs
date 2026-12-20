using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using VyshMarket.Contracts;

namespace VyshMarket.Payments;

public static class AccountEndpoints
{
    public static void MapAccountEndpoints(this WebApplication app)
    {
        app.MapPost("/accounts", CreateAccountAsync)
            .WithSummary("Создать счёт с нулевым балансом")
            .Produces<AccountResponse>(201)
            .ProducesProblem(400)
            .ProducesProblem(409);

        app.MapPost("/accounts/top-up", TopUpAsync)
            .WithSummary("Пополнить свой счёт")
            .WithDescription("Amount — положительная сумма в копейках.")
            .Produces<AccountResponse>()
            .ProducesProblem(400)
            .ProducesProblem(404)
            .ProducesProblem(409);

        app.MapGet("/accounts/balance", GetBalanceAsync)
            .WithSummary("Посмотреть текущий баланс в копейках")
            .Produces<AccountResponse>()
            .ProducesProblem(400)
            .ProducesProblem(404);
    }

    private static async Task<IResult> CreateAccountAsync(
        [FromHeader(Name = "X-User-Id")] long userId,
        PaymentsDbContext db,
        CancellationToken cancellationToken)
    {
        if (userId <= 0)
        {
            return Results.Problem(statusCode: 400, title: "X-User-Id должен быть положительным.");
        }

        var inserted = await db.Database.ExecuteSqlInterpolatedAsync($"""
            INSERT INTO accounts (user_id, balance) VALUES ({userId}, 0)
            ON CONFLICT (user_id) DO NOTHING
            """, cancellationToken);

        return inserted == 1
            ? Results.Created("/accounts/balance", new AccountResponse(userId, 0))
            : Results.Problem(statusCode: 409, title: "Счёт уже существует.");
    }

    private static async Task<IResult> TopUpAsync(
        [FromHeader(Name = "X-User-Id")] long userId,
        MoneyRequest request,
        PaymentsDbContext db,
        CancellationToken cancellationToken)
    {
        if (userId <= 0 || request.Amount <= 0)
        {
            return Results.Problem(statusCode: 400, title: "Укажите положительный X-User-Id и сумму в копейках.");
        }

        await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);
        var amount = request.Amount;
        var maximumBalanceBeforeTopUp = long.MaxValue - amount;
        var updated = await db.Accounts
            .Where(x => x.UserId == userId && x.Balance <= maximumBalanceBeforeTopUp)
            .ExecuteUpdateAsync(setters => setters.SetProperty(x => x.Balance, x => x.Balance + amount),
                cancellationToken);

        if (updated == 0)
        {
            var exists = await db.Accounts.AnyAsync(x => x.UserId == userId, cancellationToken);
            return exists
                ? Results.Problem(statusCode: 409, title: "Превышен допустимый размер баланса.")
                : Results.Problem(statusCode: 404, title: "Счёт не найден.");
        }

        // The UPDATE holds the row lock until commit, so this is the balance after our top-up.
        var balance = await db.Accounts.Where(x => x.UserId == userId)
            .Select(x => x.Balance).SingleAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        return Results.Ok(new AccountResponse(userId, balance));
    }

    private static async Task<IResult> GetBalanceAsync(
        [FromHeader(Name = "X-User-Id")] long userId,
        PaymentsDbContext db,
        CancellationToken cancellationToken)
    {
        if (userId <= 0)
        {
            return Results.Problem(statusCode: 400, title: "X-User-Id должен быть положительным.");
        }

        var account = await db.Accounts.AsNoTracking()
            .SingleOrDefaultAsync(x => x.UserId == userId, cancellationToken);

        return account is null
            ? Results.Problem(statusCode: 404, title: "Счёт не найден.")
            : Results.Ok(new AccountResponse(account.UserId, account.Balance));
    }
}
