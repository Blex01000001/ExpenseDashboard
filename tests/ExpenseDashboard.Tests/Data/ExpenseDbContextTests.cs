using ExpenseDashboard.Domain.Transactions;
using ExpenseDashboard.Web.Data;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace ExpenseDashboard.Tests.Data;

public class ExpenseDbContextTests
{
    [Fact]
    public void Migrations_cover_the_current_model()
    {
        using var database = new SqliteTestDatabase();
        using var db = database.CreateDbContext();

        Assert.False(db.Database.HasPendingModelChanges());
    }

    [Fact]
    public async Task Keyword_rules_saved_before_excluded_keywords_existed_still_load()
    {
        await using var connection = new SqliteConnection("Data Source=:memory:");
        await connection.OpenAsync();
        await using var db = new ExpenseDbContext(new DbContextOptionsBuilder<ExpenseDbContext>().UseSqlite(connection).Options);
        await db.GetService<IMigrator>().MigrateAsync("AddKeywordRules");
        await db.Database.ExecuteSqlAsync($"INSERT INTO KeywordRules (Name, Keywords) VALUES ('遊戲', '[\"Steam\"]')");

        await db.Database.MigrateAsync();

        var rule = await db.KeywordRules.SingleAsync();
        Assert.Equal(["Steam"], rule.Keywords);
        Assert.Empty(rule.ExcludedKeywords);
    }

    [Fact]
    public async Task Transaction_round_trips_through_sqlite()
    {
        using var database = new SqliteTestDatabase();
        var transaction = NewTransaction(amount: 550m);

        await using (var db = database.CreateDbContext())
        {
            db.Transactions.Add(transaction);
            await db.SaveChangesAsync();
        }

        await using (var db = database.CreateDbContext())
        {
            var saved = await db.Transactions.SingleAsync();
            Assert.Equal(transaction.ExternalId, saved.ExternalId);
            Assert.Equal(new DateOnly(2025, 1, 19), saved.Date);
            Assert.Equal(550m, saved.Amount);
            Assert.Equal(TransactionType.Expense, saved.Type);
            Assert.Equal(new DateTime(2025, 1, 19, 19, 55, 9), saved.UpdatedAt);
        }
    }

    [Fact]
    public async Task ExternalId_must_be_unique()
    {
        using var database = new SqliteTestDatabase();
        var externalId = Guid.NewGuid();

        await using var db = database.CreateDbContext();
        db.Transactions.Add(NewTransaction(externalId: externalId));
        db.Transactions.Add(NewTransaction(externalId: externalId));

        await Assert.ThrowsAsync<DbUpdateException>(() => db.SaveChangesAsync());
    }

    [Fact]
    public async Task Decimal_amounts_can_be_summed_in_sqlite()
    {
        using var database = new SqliteTestDatabase();

        await using var db = database.CreateDbContext();
        db.Transactions.AddRange(NewTransaction(amount: 25m), NewTransaction(amount: 30.5m));
        await db.SaveChangesAsync();

        Assert.Equal(55.5m, await db.Transactions.SumAsync(t => t.Amount));
    }

    private static Transaction NewTransaction(Guid? externalId = null, decimal amount = 100m) =>
        TestTransactions.Create(amount, new DateOnly(2025, 1, 19), "晚餐", externalId: externalId,
            updatedAt: new DateTime(2025, 1, 19, 19, 55, 9));
}
