using ExpenseDashboard.Domain.Reports;
using ExpenseDashboard.Domain.Rules;
using ExpenseDashboard.Domain.Transactions;
using ExpenseDashboard.Tests.Data;
using ExpenseDashboard.Web.Dashboard;

namespace ExpenseDashboard.Tests.Dashboard;

public class DashboardServiceTests
{
    [Fact]
    public async Task Options_list_expense_years_newest_first_and_currencies_by_frequency()
    {
        using var database = await SeedAsync(
            New(new DateOnly(2024, 6, 1), 10m),
            New(new DateOnly(2025, 1, 1), 10m),
            New(new DateOnly(2025, 2, 1), 10m, currency: "JPY"),
            New(new DateOnly(2023, 3, 1), 10m),
            New(new DateOnly(2022, 3, 1), 10m, type: TransactionType.Income));

        var options = await CreateService(database).GetOptionsAsync();

        Assert.Equal([2025, 2024, 2023], options.Years);
        Assert.Equal(["TWD", "JPY"], options.Currencies);
    }

    [Fact]
    public async Task Summary_csv_covers_one_year_and_currency_with_grouped_categories()
    {
        using var database = await SeedAsync(
            New(new DateOnly(2024, 12, 31), 999m),
            New(new DateOnly(2025, 1, 1), 10m),
            New(new DateOnly(2025, 12, 31), 5m, currency: "JPY"),
            TestTransactions.Create(7m, new DateOnly(2025, 1, 2), "跑步", null));
        await using (var db = database.CreateDbContext())
        {
            db.CategoryMappings.Add(new CategoryMapping { Category = "跑步", MajorCategory = "運動" });
            await db.SaveChangesAsync();
        }
        var service = CreateService(database);

        var csv = await service.LoadSummaryCsvAsync(new DashboardFilter(2025, "TWD"));

        Assert.Contains("運動,7,7\r\n合計,17,17\r\n", csv);
        Assert.Null(await service.LoadSummaryCsvAsync(new DashboardFilter(2023, "TWD")));
    }

    [Fact]
    public async Task LoadMonth_uses_previous_month_and_last_year_and_reports_neighbouring_months()
    {
        using var database = await SeedAsync(
            New(new DateOnly(2024, 10, 3), 50m),
            New(new DateOnly(2025, 9, 20), 200m),
            New(new DateOnly(2025, 10, 5), 300m),
            New(new DateOnly(2025, 10, 6), 100m, currency: "JPY"),
            New(new DateOnly(2025, 11, 1), 10m));

        var data = await CreateService(database).LoadMonthAsync(new MonthFilter(2025, 10, "TWD"));

        Assert.Equal(300m, data.Detail.Total);
        Assert.Equal(200m, data.Detail.PreviousTotal);
        Assert.Equal(50m, data.Detail.PreviousYearTotal);
        Assert.True(data.HasPrevious);
        Assert.True(data.HasNext);
    }

    [Fact]
    public async Task LoadMonth_has_no_neighbours_at_the_ends_of_the_data()
    {
        using var database = await SeedAsync(New(new DateOnly(2025, 3, 1), 10m), New(new DateOnly(2025, 5, 1), 10m));
        var service = CreateService(database);

        var first = await service.LoadMonthAsync(new MonthFilter(2025, 3, "TWD"));
        var last = await service.LoadMonthAsync(new MonthFilter(2025, 5, "TWD"));

        Assert.False(first.HasPrevious);
        Assert.True(first.HasNext);
        Assert.True(last.HasPrevious);
        Assert.False(last.HasNext);
    }

    [Fact]
    public async Task LoadMonth_without_data_is_empty()
    {
        using var database = new SqliteTestDatabase();

        var data = await CreateService(database).LoadMonthAsync(new MonthFilter(2025, 3, "TWD"));

        Assert.Equal(0m, data.Detail.Total);
        Assert.False(data.HasPrevious);
        Assert.False(data.HasNext);
    }

    [Fact]
    public async Task Options_are_empty_without_data()
    {
        using var database = new SqliteTestDatabase();

        var options = await CreateService(database).GetOptionsAsync();

        Assert.Empty(options.Years);
        Assert.Empty(options.Currencies);
    }

    [Fact]
    public async Task Year_filter_includes_both_ends_of_the_year()
    {
        using var database = await SeedAsync(
            New(new DateOnly(2024, 12, 31), 1m),
            New(new DateOnly(2025, 1, 1), 2m),
            New(new DateOnly(2025, 12, 31), 4m),
            New(new DateOnly(2026, 1, 1), 8m));

        var data = await CreateService(database).LoadAsync(new DashboardFilter(2025, "TWD"));

        Assert.Equal(6m, data.Year.Total);
        Assert.Equal(2, data.Year.Count);
        Assert.Equal(12, data.Months.Count);
        Assert.Equal("2025/01", data.Months[0].Label);
        Assert.Equal("2025/12", data.Months[^1].Label);
    }

    [Fact]
    public async Task January_change_uses_the_previous_december()
    {
        using var database = await SeedAsync(
            New(new DateOnly(2024, 12, 15), 100m),
            New(new DateOnly(2025, 1, 15), 150m));

        var data = await CreateService(database).LoadAsync(new DashboardFilter(2025, "TWD"));

        Assert.Equal(0.5m, Assert.Single(data.Months).ChangeRatio);
        Assert.Equal(150m, data.Year.Total);
    }

    [Fact]
    public async Task Year_over_year_uses_the_whole_previous_year()
    {
        using var database = await SeedAsync(
            New(new DateOnly(2024, 6, 15), 200m),
            New(new DateOnly(2025, 6, 15), 300m));

        var data = await CreateService(database).LoadAsync(new DashboardFilter(2025, "TWD"));

        Assert.Equal(0.5m, Assert.Single(data.Months).YearOverYearRatio);
    }

    [Fact]
    public async Task Year_comparison_starts_when_recording_began_in_any_currency()
    {
        using var database = await SeedAsync(
            New(new DateOnly(2024, 3, 1), 10m, currency: "TWD"),
            New(new DateOnly(2024, 6, 15), 100m, currency: "JPY"),
            New(new DateOnly(2025, 2, 1), 999m, currency: "JPY"),
            New(new DateOnly(2025, 4, 1), 300m, currency: "JPY"));

        var data = await CreateService(database).LoadAsync(new DashboardFilter(2025, "JPY"));

        Assert.Equal(new DateOnly(2025, 3, 1), data.YearComparison.PeriodStart);
        Assert.Equal(2m, data.YearComparison.Ratio);
    }

    [Fact]
    public async Task Monthly_totals_leave_future_months_empty()
    {
        using var database = await SeedAsync(New(new DateOnly(2025, 2, 1), 10m));

        var data = await CreateService(database, today: new DateOnly(2025, 3, 20))
            .LoadAsync(new DashboardFilter(2025, "TWD"));

        Assert.Equal([0m, 10m, 0m, null], data.MonthlyTotals.Take(4).Select(m => m.Total));
    }

    [Fact]
    public async Task Keyword_rules_become_trend_items()
    {
        using var database = await SeedAsync(
            New(new DateOnly(2025, 1, 1), 300m, category: "ゲーム", majorCategory: null, note: "Steam 特價"),
            New(new DateOnly(2025, 1, 2), 100m, category: "晚餐"));
        await using (var db = database.CreateDbContext())
        {
            db.KeywordRules.Add(new KeywordRule { Name = "遊戲", Keywords = ["steam"] });
            await db.SaveChangesAsync();
        }

        var data = await CreateService(database).LoadAsync(new DashboardFilter(2025, "TWD"));

        var keyword = Assert.Single(data.TrendItems, i => i.Kind == TrendItemKind.Keyword);
        Assert.Equal("遊戲", keyword.Name);
        Assert.Equal(300m, keyword.YearTotal);
        Assert.Equal(["ゲーム", "Diet"], data.FeaturedMajorCategories);
    }

    [Fact]
    public async Task Current_month_daily_average_uses_the_clock()
    {
        using var database = await SeedAsync(New(new DateOnly(2025, 10, 1), 500m));

        var data = await CreateService(database, today: new DateOnly(2025, 10, 5))
            .LoadAsync(new DashboardFilter(2025, "TWD"));

        Assert.Equal(100m, Assert.Single(data.Months).DailyAverage);
    }

    [Fact]
    public async Task Currency_filter_never_mixes_currencies()
    {
        using var database = await SeedAsync(
            New(new DateOnly(2025, 1, 1), 100m, currency: "TWD"),
            New(new DateOnly(2025, 1, 2), 5m, currency: "USD"));

        var data = await CreateService(database).LoadAsync(new DashboardFilter(2025, "USD"));

        Assert.Equal(5m, data.Year.Total);
        Assert.Equal(5m, data.TrendItems.Single(i => i.Kind == TrendItemKind.Category).YearTotal);
    }

    [Fact]
    public async Task Year_without_expenses_is_empty()
    {
        using var database = await SeedAsync(New(new DateOnly(2025, 1, 1), 100m));

        var data = await CreateService(database).LoadAsync(new DashboardFilter(2024, "TWD"));

        Assert.Equal(0, data.Year.Count);
        Assert.Empty(data.Months);
        Assert.Empty(data.TrendItems);
        Assert.Empty(data.FeaturedMajorCategories);
    }

    [Fact]
    public async Task Year_breakdowns_exclude_income_and_the_previous_year()
    {
        using var database = await SeedAsync(
            New(new DateOnly(2025, 1, 1), 300m, category: "房租", majorCategory: "Home"),
            New(new DateOnly(2025, 1, 2), 100m, category: "午餐", majorCategory: "Diet"),
            New(new DateOnly(2025, 1, 3), 1000m, category: "薪水", majorCategory: "Income", type: TransactionType.Income),
            New(new DateOnly(2024, 12, 3), 999m, category: "去年", majorCategory: "Old"));

        var data = await CreateService(database).LoadAsync(new DashboardFilter(2025, "TWD"));

        Assert.Equal(["Home", "Diet"], data.FeaturedMajorCategories);
        Assert.Equal(["m:Home", "m:Diet", "c:房租", "c:午餐"], data.TrendItems.Select(i => i.Id));
        Assert.Equal(400m, data.Year.Total);
    }

    private static DashboardService CreateService(SqliteTestDatabase database, DateOnly? today = null) =>
        new(database, new FixedTimeProvider(today ?? new DateOnly(2030, 1, 1)));

    private static async Task<SqliteTestDatabase> SeedAsync(params Transaction[] transactions)
    {
        var database = new SqliteTestDatabase();
        await using var db = database.CreateDbContext();
        db.Transactions.AddRange(transactions);
        await db.SaveChangesAsync();
        return database;
    }

    private static Transaction New(
        DateOnly date,
        decimal amount,
        string currency = "TWD",
        string category = "午餐",
        string? majorCategory = "Diet",
        TransactionType type = TransactionType.Expense,
        string? note = null) =>
        TestTransactions.Create(amount, date, category, majorCategory, note, currency: currency, type: type);
}
