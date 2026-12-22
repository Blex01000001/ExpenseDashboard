using Bunit;
using ExpenseDashboard.Domain.Reports;
using ExpenseDashboard.Web.Components.Pages;

namespace ExpenseDashboard.Tests.Components;

public class DashboardPageTests : ComponentTestContext
{
    [Fact]
    public async Task Export_link_downloads_the_year_and_currency_on_screen()
    {
        Assert.Empty(Render<Home>().FindAll(".export-link"));
        await SeedAsync(Expense(new DateOnly(2025, 3, 1), 100m), Expense(new DateOnly(2026, 3, 1), 100m));

        var cut = Render<Home>();

        cut.WaitForAssertion(() => Assert.Equal("export/summary.csv?year=2026&currency=TWD", cut.Find(".export-link").GetAttribute("href")));
        Assert.True(cut.Find(".export-link").HasAttribute("download"));
        cut.Find("select[aria-label=年度]").Change("2025");
        cut.WaitForAssertion(() => Assert.Contains("year=2025", cut.Find(".export-link").GetAttribute("href")));
    }

    [Fact]
    public void Home_without_data_points_to_the_import_page()
    {
        var cut = Render<Home>();

        cut.WaitForAssertion(() => Assert.Contains("尚無資料", cut.Markup));
        Assert.Equal("import", cut.Find("main a, p a").GetAttribute("href"));
    }

    [Fact]
    public async Task Home_shows_year_card_with_year_over_year_and_month_cards_newest_first()
    {
        await SeedAsync(
            Expense(new DateOnly(2024, 12, 31), 1m),
            Expense(new DateOnly(2025, 3, 10), 100m),
            Expense(new DateOnly(2026, 2, 1), 300m),
            Expense(new DateOnly(2026, 10, 1), 200m));

        var cut = Render<Home>();

        cut.WaitForAssertion(() => Assert.NotNull(cut.Find(".year-card")));
        var yearCard = cut.Find(".year-card");
        Assert.Contains("2026 年度花費", yearCard.TextContent);
        Assert.Equal("500 TWD", cut.Find(".hero-value").TextContent);
        Assert.Equal("▲ 400%", yearCard.QuerySelector(".change-up")!.TextContent.Trim());
        Assert.Contains("2025 年 1/1–10/15", yearCard.TextContent);
        Assert.Equal(
            ["2026/10", "2026/09", "2026/08", "2026/07", "2026/06", "2026/05", "2026/04", "2026/03", "2026/02"],
            cut.FindAll(".month-card .card-label").Select(e => e.TextContent.Replace("進行中", "").Trim()));
        Assert.Single(cut.FindAll(".month-card .badge"));
    }

    [Fact]
    public async Task Year_over_year_shows_the_period_when_recording_began_last_year()
    {
        await SeedAsync(
            Expense(new DateOnly(2025, 3, 10), 100m),
            Expense(new DateOnly(2026, 2, 1), 300m),
            Expense(new DateOnly(2026, 10, 1), 200m));

        var cut = Render<Home>();

        cut.WaitForAssertion(() => Assert.NotNull(cut.Find(".year-card")));
        Assert.Equal("▲ 100%", cut.Find(".year-card .change-up").TextContent.Trim());
        Assert.Equal("（從開始記帳日起算 3/10–10/15：今年 200 TWD、2025 年 100 TWD）", cut.Find(".comparison-note").TextContent.Trim());
    }

    [Fact]
    public async Task Year_over_year_explains_when_last_year_has_nothing_to_compare()
    {
        await SeedAsync(Expense(new DateOnly(2026, 2, 1), 300m));

        var cut = Render<Home>();

        cut.WaitForAssertion(() => Assert.Contains("2025 年同期還沒開始記帳", cut.Find(".comparison-note").TextContent));
    }

    [Fact]
    public async Task Changing_the_year_reloads_the_cards()
    {
        await SeedAsync(Expense(new DateOnly(2025, 3, 10), 100m), Expense(new DateOnly(2026, 2, 1), 300m));
        var cut = Render<Home>();
        cut.WaitForAssertion(() => Assert.NotNull(cut.Find(".year-card")));

        cut.Find("select[aria-label=年度]").Change("2025");

        cut.WaitForAssertion(() => Assert.Contains("2025 年度花費", cut.Find(".year-card").TextContent));
        Assert.Equal(["2025/03"], cut.FindAll(".month-card .card-label").Select(e => e.TextContent.Trim()));
    }

    [Fact]
    public void Trend_card_starts_with_default_items_and_adds_and_removes_lines()
    {
        TrendItem Item(TrendItemKind kind, string name, decimal total) =>
            new(kind, name, total, Enumerable.Repeat<decimal?>(1m, 12).ToArray());
        IReadOnlyList<TrendItem> items =
        [
            Item(TrendItemKind.MajorCategory, "Diet", 900m),
            Item(TrendItemKind.Category, "晚餐", 500m),
            Item(TrendItemKind.Category, "午餐", 400m),
            new TrendItem(TrendItemKind.Keyword, "AI 服務", 50m, Enumerable.Repeat<decimal?>(0m, 12).ToArray()) { RuleId = 3 },
            Item(TrendItemKind.Tag, "旅行", 30m),
        ];

        var cut = Render<MonthlyTrendCard>(p => p
            .Add(c => c.MonthlyTotals, Enumerable.Range(1, 12).Select(m => new MonthValue(m, 10m)).ToList())
            .Add(c => c.Items, items)
            .Add(c => c.DefaultItems, DashboardCalculator.DefaultTrendItems(items))
            .Add(c => c.ChartKeyPrefix, "2026-TWD"));

        cut.WaitForAssertion(() => Assert.Equal(["晚餐", "午餐"], Chips(cut)));

        cut.Find(".trend-picker select").Change("k:3");
        Assert.Equal(["晚餐", "午餐", "AI 服務（備註）"], Chips(cut));
        Assert.Contains(cut.FindAll(".trend-picker optgroup"), g => g.GetAttribute("label") == "備註關鍵字");

        cut.Find(".trend-picker select").Change("t:旅行");
        Assert.Equal(["晚餐", "午餐", "AI 服務（備註）", "旅行（標籤）"], Chips(cut));
        Assert.Contains(cut.FindAll(".trend-picker optgroup"), g => g.GetAttribute("label") == "標籤");

        // 點項目暫時隱藏那條線：標籤還在，圖上的數列少一條；再點一次恢復。
        Assert.Equal(["none", "6", "2", "10"], cut.FindAll(".chip-line line").Select(l => l.GetAttribute("stroke-dasharray")));
        cut.FindAll(".chip-toggle")[1].Click();
        Assert.Equal(4, Chips(cut).Count);
        Assert.Equal("false", cut.FindAll(".chip-toggle")[1].GetAttribute("aria-pressed"));
        Assert.Single(cut.FindAll(".chip-hidden"));
        cut.FindAll(".chip-toggle")[1].Click();
        Assert.Empty(cut.FindAll(".chip-hidden"));

        cut.FindAll(".chip-remove")[0].Click();
        Assert.Equal(["午餐", "AI 服務（備註）", "旅行（標籤）"], Chips(cut));
        Assert.Contains(JSInterop.Invocations, i => i.Identifier == "localStorage.setItem");
    }

    private static List<string> Chips(IRenderedComponent<MonthlyTrendCard> cut) =>
        cut.FindAll(".chip").Select(c => c.TextContent.Replace("×", "").Trim()).ToList();
}
