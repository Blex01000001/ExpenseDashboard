using ExpenseDashboard.Domain.Reports;
using ExpenseDashboard.Domain.Transactions;
using ExpenseDashboard.Tests.Data;
using ExpenseDashboard.Web.Budgets;
using ExpenseDashboard.Web.Categories;
using ExpenseDashboard.Web.Dashboard;

namespace ExpenseDashboard.Tests.Budgets;

public class BudgetServiceTests
{
    private static readonly FixedTimeProvider Clock = new(new DateOnly(2025, 10, 15));

    [Fact]
    public async Task Lists_the_total_then_recent_major_categories_with_last_month_spending()
    {
        using var database = await SeedAsync(
            New(100m, new DateOnly(2025, 10, 1), "Diet"),
            New(200m, new DateOnly(2025, 9, 30), "Diet"),
            New(900m, new DateOnly(2024, 11, 1), "Home"),
            New(999m, new DateOnly(2024, 10, 31), "Old"),
            New(50m, new DateOnly(2025, 9, 1), "Travel", currency: "JPY"));
        var service = new BudgetService(database, Clock);
        await service.SetAsync("TWD", "Gone", 10m);
        await service.SetAsync("TWD", "Diet", 500m);

        Assert.Equal(
            [
                new BudgetRow(Budget.Total, null, 200m),
                new BudgetRow("Home", null, 0m),
                new BudgetRow("Diet", 500m, 200m),
                new BudgetRow("Gone", 10m, 0m),
            ],
            await service.ListAsync("TWD"));
    }

    [Fact]
    public async Task Set_changes_and_clears_and_keeps_currencies_apart()
    {
        using var database = new SqliteTestDatabase();
        var service = new BudgetService(database, Clock);

        await service.SetAsync("TWD", Budget.Total, 100m);
        await service.SetAsync("TWD", Budget.Total, 250.5m);
        await service.SetAsync("JPY", Budget.Total, 9m);
        Assert.Equal(250.5m, Assert.Single(await service.ListAsync("TWD")).Limit);

        await service.SetAsync("TWD", Budget.Total, null);
        await service.SetAsync("TWD", Budget.Total, null);
        Assert.Null(Assert.Single(await service.ListAsync("TWD")).Limit);
        Assert.Equal(9m, Assert.Single(await service.ListAsync("JPY")).Limit);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-1)]
    [InlineData(1_000_000_000)]
    public async Task Amounts_out_of_range_are_rejected(int amount)
    {
        using var database = new SqliteTestDatabase();

        await Assert.ThrowsAsync<ArgumentOutOfRangeException>(
            () => new BudgetService(database, Clock).SetAsync("TWD", Budget.Total, amount));
    }

    [Fact]
    public async Task Both_dashboards_show_progress_with_grouped_categories()
    {
        using var database = await SeedAsync(
            New(300m, new DateOnly(2025, 9, 5), null, category: "遊戲"),
            New(100m, new DateOnly(2025, 10, 5), "娛樂"));
        await new CategoryMappingService(database).SetAsync("遊戲", "娛樂");
        var service = new BudgetService(database, Clock);
        await service.SetAsync("TWD", "娛樂", 200m);
        await service.SetAsync("JPY", "娛樂", 1m);
        var dashboard = new DashboardService(database, Clock);

        var year = await dashboard.LoadAsync(new DashboardFilter(2025, "TWD"));
        Assert.Equal(new BudgetProgress("娛樂", 200m, 300m), Assert.Single(year.Budgets[9]));
        Assert.Equal(new BudgetProgress("娛樂", 200m, 100m), Assert.Single(year.Budgets[10]));

        var month = await dashboard.LoadMonthAsync(new MonthFilter(2025, 9, "TWD"));
        Assert.Equal(new BudgetProgress("娛樂", 200m, 300m), Assert.Single(month.Budgets));
    }

    private static async Task<SqliteTestDatabase> SeedAsync(params Transaction[] transactions)
    {
        var database = new SqliteTestDatabase();
        await using var db = database.CreateDbContext();
        db.Transactions.AddRange(transactions);
        await db.SaveChangesAsync();
        return database;
    }

    private static Transaction New(
        decimal amount, DateOnly date, string? major, string category = "午餐", string currency = "TWD") =>
        TestTransactions.Create(amount, date, category, major, currency: currency);
}
