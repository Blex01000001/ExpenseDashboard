using ExpenseDashboard.Domain.Reports;
using ExpenseDashboard.Domain.Transactions;
using ExpenseDashboard.Tests.Data;
using ExpenseDashboard.Web.Categories;
using ExpenseDashboard.Web.Dashboard;
using ExpenseDashboard.Web.Import;
using Microsoft.EntityFrameworkCore;

namespace ExpenseDashboard.Tests.Categories;

public class CategoryMappingServiceTests
{
    [Fact]
    public async Task Lists_categories_without_a_major_category_by_amount()
    {
        using var database = await SeedAsync(
            New(100m, "運動", null),
            New(300m, "遊戲", null),
            New(50m, "遊戲", null),
            New(70m, "午餐", "Diet"),
            New(999m, "薪水", null, TransactionType.Income));

        var groups = await new CategoryMappingService(database).ListAsync();

        Assert.Equal(
            [new CategoryGroupRow("遊戲", null, 2, 350m), new CategoryGroupRow("運動", null, 1, 100m)],
            groups.Rows);
        Assert.Equal(["Diet"], groups.MajorCategories);
    }

    [Fact]
    public async Task Set_adds_changes_and_clears_a_mapping()
    {
        using var database = await SeedAsync(New(300m, "遊戲", null));
        var service = new CategoryMappingService(database);

        await service.SetAsync("遊戲", " 娛樂 ");
        Assert.Equal("娛樂", Assert.Single((await service.ListAsync()).Rows).MajorCategory);
        Assert.Equal(["娛樂"], (await service.ListAsync()).MajorCategories);

        await service.SetAsync("遊戲", "休閒");
        Assert.Equal("休閒", Assert.Single((await service.ListAsync()).Rows).MajorCategory);

        await service.SetAsync("遊戲", "  ");
        await service.SetAsync("遊戲", null);
        Assert.Null(Assert.Single((await service.ListAsync()).Rows).MajorCategory);
    }

    [Fact]
    public async Task A_mapping_without_matching_expenses_is_still_listed_so_it_can_be_cleared()
    {
        using var database = new SqliteTestDatabase();
        var service = new CategoryMappingService(database);

        await service.SetAsync("舊類別", "娛樂");

        Assert.Equal(new CategoryGroupRow("舊類別", "娛樂", 0, 0m), Assert.Single((await service.ListAsync()).Rows));
    }

    [Fact]
    public async Task Both_dashboards_use_the_mapping_and_the_stored_records_stay_unchanged()
    {
        var game = New(300m, "遊戲", null);
        using var database = await SeedAsync(game, New(100m, "電影", "娛樂"), New(50m, "午餐", "Diet"));
        await new CategoryMappingService(database).SetAsync("遊戲", "娛樂");
        var dashboard = new DashboardService(database, new FixedTimeProvider(new DateOnly(2030, 1, 1)));

        var year = await dashboard.LoadAsync(new DashboardFilter(2025, "TWD"));
        Assert.Equal(["娛樂", "Diet"], year.FeaturedMajorCategories);
        Assert.Equal(400m, year.TrendItems.Single(i => i is { Kind: TrendItemKind.MajorCategory, Name: "娛樂" }).YearTotal);
        Assert.Equal(400m, Assert.Single(year.Months).MajorCategories[0].Amount);

        var month = await dashboard.LoadMonthAsync(new MonthFilter(2025, 1, "TWD"));
        Assert.Equal(["遊戲", "電影"], month.Detail.MajorCategories[0].Categories.Select(c => c.Name));
        Assert.Equal(["娛樂", "Diet"], month.FeaturedMajorCategories);

        // 沒有寫回交易：重新匯入同一筆不會被當成有變動。
        await using (var db = database.CreateDbContext())
        {
            Assert.Null((await db.Transactions.SingleAsync(t => t.Category == "遊戲")).MajorCategory);
        }
        var again = TestTransactions.Create(300m, category: "遊戲", majorCategory: null, externalId: game.ExternalId);
        Assert.Equal(new ImportSummary(0, 0, 1), (await new TransactionImporter(database).ImportAsync([again])).Summary);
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
        decimal amount, string category, string? majorCategory, TransactionType type = TransactionType.Expense) =>
        TestTransactions.Create(amount, category: category, majorCategory: majorCategory, type: type);
}
