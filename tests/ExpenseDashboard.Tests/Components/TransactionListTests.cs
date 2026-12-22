using Bunit;
using ExpenseDashboard.Domain.Transactions;
using ExpenseDashboard.Web.Categories;
using ExpenseDashboard.Web.Components.Pages;
using Microsoft.Extensions.DependencyInjection;

namespace ExpenseDashboard.Tests.Components;

public class TransactionListTests : ComponentTestContext
{
    [Fact]
    public void Without_data_it_points_to_the_import_page()
    {
        var cut = Render<TransactionList>();

        cut.WaitForAssertion(() => Assert.Contains("尚無資料", cut.Markup));
    }

    [Fact]
    public async Task Filters_across_months_combine_and_can_be_cleared()
    {
        await SeedAsync(
            New(new DateOnly(2025, 3, 1), 100m, "午餐", "Diet", "公司聚餐", "現金"),
            New(new DateOnly(2025, 9, 1), 200m, "晚餐", "Diet", "家庭聚餐", "信用卡"),
            New(new DateOnly(2026, 2, 1), 400m, "晚餐", "Diet", "朋友聚餐", "信用卡"),
            New(new DateOnly(2026, 3, 1), 800m, "跑步", null, null, "信用卡"),
            TestTransactions.Create(9999m, new DateOnly(2026, 3, 2), type: TransactionType.Income));
        await Services.GetRequiredService<CategoryMappingService>().SetAsync("跑步", "運動");

        var cut = RenderPage();
        AssertTotal(cut, "4 筆・合計 1,500 TWD");
        Assert.Equal("2026/03/01", cut.Find(".expense-date").TextContent);
        Assert.Empty(cut.FindAll("select[aria-label=貨幣]"));
        Assert.Equal(["全部期間", "2026 年", "2025 年", "自訂期間"], Options(cut, "期間"));
        Assert.Equal(["全部帳戶", "信用卡", "現金"], Options(cut, "帳戶篩選"));
        // 大類別套用類別歸組。
        Assert.Equal(["全部類別", "運動", "全部Diet", "晚餐", "午餐"], Options(cut, "類別篩選"));

        cut.Find("input[type=search]").Input("聚餐");
        AssertTotal(cut, "3 筆・合計 700 TWD");
        Select(cut, "帳戶篩選", "信用卡");
        AssertTotal(cut, "2 筆・合計 600 TWD");
        Select(cut, "期間", "2025 年");
        AssertTotal(cut, "1 筆・合計 200 TWD");
        Select(cut, "類別篩選", "午餐");
        AssertTotal(cut, "0 筆・合計 0 TWD");
        Assert.Contains("沒有符合條件的支出", cut.Markup);

        cut.FindAll("button").Single(b => b.TextContent == "清除篩選").Click();
        AssertTotal(cut, "4 筆・合計 1,500 TWD");
        Assert.DoesNotContain("清除篩選", cut.Markup);
    }

    [Fact]
    public async Task Custom_period_starts_from_the_selected_year_and_explains_a_reversed_range()
    {
        await SeedAsync(
            Expense(new DateOnly(2025, 1, 1), 1m), Expense(new DateOnly(2025, 6, 1), 2m), Expense(new DateOnly(2026, 1, 1), 4m));
        var cut = RenderPage();
        Assert.Empty(cut.FindAll("input[type=date]"));

        Select(cut, "期間", "2025 年");
        Select(cut, "期間", "自訂期間");
        Assert.Equal(["2025-01-01", "2025-12-31"], cut.FindAll("input[type=date]").Select(i => i.GetAttribute("value")));
        AssertTotal(cut, "2 筆・合計 3 TWD");

        cut.Find("input[aria-label=開始日期]").Change("2025-06-01");
        AssertTotal(cut, "1 筆・合計 2 TWD");
        cut.Find("input[aria-label=結束日期]").Change("");
        AssertTotal(cut, "2 筆・合計 6 TWD");
        cut.Find("input[aria-label=結束日期]").Change("2025-05-01");
        Assert.Contains("開始日期晚於結束日期", cut.Markup);
    }

    [Fact]
    public async Task Long_lists_show_the_first_page_but_total_everything()
    {
        await SeedAsync(Enumerable.Range(0, 230).Select(i => Expense(new DateOnly(2026, 1, 1).AddDays(i), 1m)).ToArray());
        var cut = RenderPage();
        AssertTotal(cut, "230 筆・合計 230 TWD");
        Assert.Equal(100, cut.FindAll("tbody tr").Count);

        cut.Find(".show-more").Click();
        Assert.Contains("還有 30 筆", cut.Find(".show-more").TextContent);
        cut.Find(".show-more").Click();
        Assert.Equal(230, cut.FindAll("tbody tr").Count);
        Assert.Empty(cut.FindAll(".show-more"));

        // 換條件後回到第一頁。
        Select(cut, "期間", "2026 年");
        Assert.Equal(100, cut.FindAll("tbody tr").Count);
    }

    [Fact]
    public async Task Currencies_are_listed_separately()
    {
        await SeedAsync(Expense(new DateOnly(2026, 1, 1), 1m), Expense(new DateOnly(2026, 1, 1), 50m, currency: "JPY"));
        var cut = RenderPage();
        AssertTotal(cut, "1 筆・合計 1 TWD");

        cut.Find("select[aria-label=貨幣]").Change("JPY");
        cut.WaitForAssertion(() => AssertTotal(cut, "1 筆・合計 50 JPY"));
    }

    private IRenderedComponent<TransactionList> RenderPage()
    {
        var cut = Render<TransactionList>();
        cut.WaitForElement(".list-total");
        return cut;
    }

    private static void AssertTotal(IRenderedComponent<TransactionList> cut, string expected) =>
        Assert.Equal(expected, cut.Find(".list-total").TextContent);

    private static IEnumerable<string> Options(IRenderedComponent<TransactionList> cut, string label) =>
        cut.FindAll($"select[aria-label={label}] option").Select(o => o.TextContent);

    private static void Select(IRenderedComponent<TransactionList> cut, string label, string option) =>
        cut.Find($"select[aria-label={label}]").Change(
            cut.FindAll($"select[aria-label={label}] option").Single(o => o.TextContent == option).GetAttribute("value")!);

    private static Transaction New(DateOnly date, decimal amount, string category, string? major, string? note, string account) =>
        TestTransactions.Create(amount, date, category, major, note, account: account);
}
