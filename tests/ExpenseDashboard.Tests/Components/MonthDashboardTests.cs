using Bunit;
using ExpenseDashboard.Domain.Reports;
using ExpenseDashboard.Web.Components.Pages;
using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.DependencyInjection;

namespace ExpenseDashboard.Tests.Components;

public class MonthDashboardTests : ComponentTestContext
{
    [Fact]
    public async Task Shows_summary_comparisons_breakdown_and_top_expenses()
    {
        await SeedAsync(
            Expense(new DateOnly(2025, 10, 3), 100m),
            Expense(new DateOnly(2026, 9, 20), 200m),
            Expense(new DateOnly(2026, 10, 2), 300m, category: "晚餐", note: "生日聚餐"),
            Expense(new DateOnly(2026, 10, 5), 100m, category: "午餐"),
            Expense(new DateOnly(2026, 10, 6), 100m, category: "運動", majorCategory: null));

        var cut = RenderMonth(2026, 10);

        cut.WaitForAssertion(() => Assert.NotNull(cut.Find(".year-card")));
        var summary = cut.Find(".year-card");
        Assert.Contains("2026/10 花費", summary.TextContent);
        Assert.Equal("500 TWD", cut.Find(".hero-value").TextContent);
        Assert.Equal("▲ 150%", summary.QuerySelector(".change-up")!.TextContent.Trim());
        Assert.Contains("上月 200 TWD", summary.TextContent);
        Assert.Contains("2025 年 10 月 100 TWD", summary.TextContent);
        Assert.Contains("10/2・300 TWD", summary.TextContent);
        Assert.Single(cut.FindAll(".page-header .badge"));

        // 大類別依金額排序，點開可看類別。
        Assert.Equal(["Diet", "運動"], cut.FindAll(".breakdown-name").Select(e => e.TextContent.Trim()));
        Assert.Equal(["晚餐", "午餐"], cut.FindAll(".breakdown")[0].QuerySelectorAll(".breakdown-categories li > span:first-child").Select(e => e.TextContent));
        Assert.Equal("80.0%", cut.FindAll(".breakdown-share")[0].TextContent);

        var rows = cut.FindAll(".top-expenses tbody tr");
        Assert.Equal(["2026/10/02", "2026/10/06", "2026/10/05"], rows.Select(r => r.QuerySelector(".expense-date")!.TextContent));
        Assert.Equal("生日聚餐", rows[0].QuerySelector(".expense-note")!.TextContent);
    }

    [Fact]
    public async Task Lists_all_expenses_with_sorting_and_category_filter()
    {
        await SeedAsync(
            Expense(new DateOnly(2026, 10, 2), 300m, category: "晚餐"),
            Expense(new DateOnly(2026, 10, 5), 100m, category: "午餐"),
            Expense(new DateOnly(2026, 10, 6), 50m, category: "運動", majorCategory: null),
            Expense(new DateOnly(2026, 10, 9), 20m, category: "晚餐"),
            Expense(new DateOnly(2026, 9, 9), 999m));

        var cut = RenderMonth(2026, 10);
        cut.WaitForAssertion(() => Assert.NotNull(cut.Find(".all-expenses")));

        string[] Dates() => cut.FindAll(".all-expenses tbody tr .expense-date").Select(e => e.TextContent).ToArray();

        // 預設日期新到舊，只有當月。
        Assert.Equal(["2026/10/09", "2026/10/06", "2026/10/05", "2026/10/02"], Dates());
        Assert.Equal("4 筆・470 TWD", cut.Find(".list-total").TextContent);

        cut.Find("select[aria-label=排序]").Change(nameof(ExpenseSort.AmountAscending));
        Assert.Equal(["2026/10/09", "2026/10/06", "2026/10/05", "2026/10/02"], Dates());
        cut.Find("select[aria-label=排序]").Change(nameof(ExpenseSort.DateAscending));
        Assert.Equal(["2026/10/02", "2026/10/05", "2026/10/06", "2026/10/09"], Dates());

        // 篩選選單：多類別的大類別有群組（全部＋各類別），單一類別的大類別只有一個選項。
        var filter = cut.Find("select[aria-label=類別篩選]");
        Assert.Equal(["全部類別", "全部Diet", "晚餐", "午餐", "運動"], filter.QuerySelectorAll("option").Select(o => o.TextContent));
        Assert.Equal("Diet", filter.QuerySelector("optgroup")!.GetAttribute("label"));

        string ValueOf(string label) => cut.Find("select[aria-label=類別篩選]").QuerySelectorAll("option").First(o => o.TextContent == label).GetAttribute("value")!;

        cut.Find("select[aria-label=類別篩選]").Change(ValueOf("晚餐"));
        Assert.Equal(["2026/10/02", "2026/10/09"], Dates());
        Assert.Equal("2 筆・320 TWD", cut.Find(".list-total").TextContent);

        cut.Find("select[aria-label=類別篩選]").Change(ValueOf("全部Diet"));
        Assert.Equal(3, Dates().Length);

        // 篩選不影響單筆最高支出。
        Assert.Equal(4, cut.FindAll(".top-expenses tbody tr").Count);
    }

    [Fact]
    public async Task Search_and_day_filter_combine_and_can_be_cleared()
    {
        await SeedForFilteringAsync();
        var cut = RenderMonth(2026, 10);
        cut.WaitForAssertion(() => Assert.NotNull(cut.Find(".all-expenses")));
        Assert.Empty(ClearButtons(cut));

        cut.Find("input[type=search]").Input("BOB");
        Assert.Equal("2 筆・320 TWD", cut.Find(".list-total").TextContent);

        Assert.Equal(["全部日期", "10/2", "10/5", "10/9"], cut.FindAll("select[aria-label=日期篩選] option").Select(o => o.TextContent));
        cut.Find("select[aria-label=日期篩選]").Change("9");
        Assert.Equal("1 筆・20 TWD", cut.Find(".list-total").TextContent);

        cut.Find("input[type=search]").Input("沒有這個");
        Assert.Contains("沒有符合條件的支出", cut.Markup);
        Assert.Empty(cut.FindAll(".all-expenses"));

        Assert.Single(ClearButtons(cut)).Click();
        Assert.Equal("4 筆・470 TWD", cut.Find(".list-total").TextContent);
        Assert.Equal("0", cut.Find("select[aria-label=日期篩選]").GetAttribute("value"));
        Assert.Empty(ClearButtons(cut));
    }

    [Fact]
    public async Task Clicking_a_day_shows_only_that_day_and_replaces_other_filters()
    {
        await SeedForFilteringAsync();
        var cut = RenderMonth(2026, 10);
        cut.WaitForAssertion(() => Assert.NotNull(cut.Find(".all-expenses")));
        cut.Find("input[type=search]").Input("Bob");

        // 位置換算在瀏覽器端，這裡指定回傳的索引（0 起算）；真的點圖由 scripts/check-ui.cjs 驗證。
        var dayIndexAt = JSInterop.SetupModule("./Components/Pages/MonthDailyChart.razor.js").Setup<int>("dayIndexAt", _ => true);
        void ClickChart(int dayIndex)
        {
            dayIndexAt.SetResult(dayIndex);
            cut.Find(".daily-chart > div").Click();
        }

        ClickChart(4);
        Assert.Equal("2 筆・150 TWD", cut.Find(".list-total").TextContent);
        Assert.Equal("5", cut.Find("select[aria-label=日期篩選]").GetAttribute("value"));

        // 沒有支出的日子、圖例等沒有對應日期的地方不動作。
        ClickChart(5);
        ClickChart(-1);
        Assert.Equal("2 筆・150 TWD", cut.Find(".list-total").TextContent);

        // 最高花費日。
        cut.Find(".year-card .link-button").Click();
        Assert.Equal("1 筆・300 TWD", cut.Find(".list-total").TextContent);
    }

    [Fact]
    public async Task Clicking_a_category_filters_the_expense_list()
    {
        await SeedForFilteringAsync();
        var cut = RenderMonth(2026, 10);
        cut.WaitForAssertion(() => Assert.NotNull(cut.Find(".all-expenses")));

        void ClickCategory(string text) =>
            cut.FindAll(".breakdown .link-button").First(b => b.TextContent == text).Click();

        ClickCategory("晚餐");
        Assert.Equal("2 筆・320 TWD", cut.Find(".list-total").TextContent);
        ClickCategory("查看全部Diet支出");
        Assert.Equal("3 筆・420 TWD", cut.Find(".list-total").TextContent);
        // 只有一個類別的大類別。
        ClickCategory("運動");
        Assert.Equal("1 筆・50 TWD", cut.Find(".list-total").TextContent);
        Assert.Single(cut.FindAll(".breakdown-all"));
    }

    [Fact]
    public async Task Changing_month_resets_the_filters()
    {
        await SeedForFilteringAsync();
        await SeedAsync(Expense(new DateOnly(2026, 9, 1), 10m));
        var cut = RenderMonth(2026, 10);
        cut.WaitForAssertion(() => Assert.NotNull(cut.Find(".all-expenses")));
        cut.Find("input[type=search]").Input("Bob");
        cut.Find("select[aria-label=日期篩選]").Change("9");

        cut.Render(p => p.Add(c => c.Month, 9));

        cut.WaitForAssertion(() => Assert.Equal("1 筆・10 TWD", cut.Find(".list-total").TextContent));
        Assert.Empty(ClearButtons(cut));
    }

    private Task SeedForFilteringAsync() => SeedAsync(
        Expense(new DateOnly(2026, 10, 2), 300m, category: "晚餐", note: "和 Bob 聚餐"),
        Expense(new DateOnly(2026, 10, 5), 100m, category: "午餐"),
        Expense(new DateOnly(2026, 10, 5), 50m, category: "運動", majorCategory: null),
        Expense(new DateOnly(2026, 10, 9), 20m, category: "晚餐", note: "bob 請客"));

    private static IEnumerable<AngleSharp.Dom.IElement> ClearButtons(IRenderedComponent<MonthDashboard> cut) =>
        cut.FindAll(".list-controls button").Where(b => b.TextContent == "清除篩選");

    [Fact]
    public async Task Navigation_links_exist_only_toward_months_with_data()
    {
        await SeedAsync(Expense(new DateOnly(2026, 3, 1), 10m), Expense(new DateOnly(2026, 5, 1), 10m));

        var middle = RenderMonth(2026, 4);
        middle.WaitForAssertion(() => Assert.NotNull(middle.Find("a[aria-label=上個月]")));
        Assert.Equal("month/2026/3?currency=TWD", middle.Find("a[aria-label=上個月]").GetAttribute("href"));
        Assert.Equal("month/2026/5?currency=TWD", middle.Find("a[aria-label=下個月]").GetAttribute("href"));
        Assert.Contains("沒有 TWD 的支出紀錄", middle.Markup);

        var first = RenderMonth(2026, 3);
        first.WaitForAssertion(() => Assert.NotNull(first.Find("a[aria-label=下個月]")));
        Assert.Empty(first.FindAll("a[aria-label=上個月]"));
    }

    [Fact]
    public async Task Back_link_returns_to_the_same_year()
    {
        await SeedAsync(Expense(new DateOnly(2025, 3, 1), 10m));

        var cut = RenderMonth(2025, 3);

        cut.WaitForAssertion(() => Assert.NotNull(cut.Find(".hero-value")));
        Assert.Equal("/?year=2025&currency=TWD", cut.Find(".back-link").GetAttribute("href"));
    }

    [Theory]
    [InlineData(2026, 13)]
    [InlineData(2026, 0)]
    [InlineData(1800, 5)]
    public void An_impossible_month_is_not_found(int year, int month)
    {
        var cut = RenderMonth(year, month);

        Assert.Contains("找不到這個月份", cut.Markup);
    }

    [Fact]
    public async Task Dashboard_month_cards_link_to_their_month_dashboard_and_year_can_be_preselected()
    {
        await SeedAsync(Expense(new DateOnly(2025, 3, 10), 100m), Expense(new DateOnly(2026, 2, 1), 300m));

        Services.GetRequiredService<NavigationManager>().NavigateTo("/?year=2025&currency=TWD");

        var cut = Render<Home>();

        cut.WaitForAssertion(() => Assert.Contains("2025 年度花費", cut.Find(".year-card").TextContent));
        Assert.Equal("month/2025/3?currency=TWD", cut.Find(".month-card .card-link").GetAttribute("href"));
    }

    [Fact]
    public async Task The_currency_in_the_url_selects_which_currency_is_shown()
    {
        await SeedAsync(Expense(new DateOnly(2026, 10, 3), 100m), Expense(new DateOnly(2026, 10, 4), 900m, currency: "JPY"));
        Services.GetRequiredService<NavigationManager>().NavigateTo("/month/2026/10?currency=JPY");

        var cut = RenderMonth(2026, 10);

        cut.WaitForAssertion(() => Assert.Equal("900 JPY", cut.Find(".hero-value").TextContent));
        Assert.Contains("currency=JPY", cut.Find(".back-link").GetAttribute("href"));
    }

    private IRenderedComponent<MonthDashboard> RenderMonth(int year, int month) =>
        Render<MonthDashboard>(p => p.Add(c => c.Year, year).Add(c => c.Month, month));
}
