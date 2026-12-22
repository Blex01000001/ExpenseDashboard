using Bunit;
using ExpenseDashboard.Domain.Reports;
using ExpenseDashboard.Web.Budgets;
using ExpenseDashboard.Web.Components.Pages;
using Microsoft.Extensions.DependencyInjection;
using BudgetsPage = ExpenseDashboard.Web.Components.Pages.Budgets;

namespace ExpenseDashboard.Tests.Components;

public class BudgetsPageTests : ComponentTestContext
{
    [Fact]
    public async Task Budgets_can_be_set_corrected_and_cleared()
    {
        await SeedAsync(Expense(new DateOnly(2026, 9, 1), 300m));
        var cut = Render<BudgetsPage>();
        cut.WaitForAssertion(() => Assert.Equal(2, cut.FindAll(".budget-row").Count));
        Assert.Contains("全部支出", cut.FindAll(".budget-row")[0].TextContent);
        Assert.Contains("300", cut.FindAll(".budget-row")[1].TextContent);
        Assert.Empty(cut.FindAll("select"));

        cut.FindAll(".budget-row input")[1].Change("12000");
        cut.WaitForAssertion(() => Assert.Equal("已儲存：「Diet」每月 12,000 TWD。", cut.Find(".save-status").TextContent));
        Assert.Equal("12,000", cut.FindAll(".budget-row input")[1].GetAttribute("value"));

        foreach (var invalid in new[] { "abc", "-5", "0", "9999999999" })
        {
            cut.FindAll(".budget-row input")[1].Change(invalid);
            cut.WaitForAssertion(() => Assert.Contains("沒有儲存", cut.Find(".save-error").TextContent));
        }
        using (var db = Database.CreateDbContext())
        {
            Assert.Equal(12000m, db.Budgets.Single().Amount);
        }

        cut.FindAll(".budget-row input")[1].Change("");
        cut.WaitForAssertion(() => Assert.Contains("「Diet」不限", cut.Find(".save-status").TextContent));
        Assert.Empty(cut.FindAll(".save-error"));
        using (var db = Database.CreateDbContext())
        {
            Assert.Empty(db.Budgets);
        }
    }

    [Fact]
    public async Task Month_card_and_month_dashboard_show_the_progress_only_when_budgets_exist()
    {
        await SeedAsync(
            Expense(new DateOnly(2026, 10, 1), 300m),
            Expense(new DateOnly(2026, 10, 2), 100m, "運動", null));

        var without = Render<Home>();
        without.WaitForAssertion(() => Assert.Single(without.FindAll(".month-card")));
        Assert.Empty(without.FindAll(".month-budget"));

        var budgets = Services.GetRequiredService<BudgetService>();
        await budgets.SetAsync("TWD", Budget.Total, 1000m);
        await budgets.SetAsync("TWD", "Diet", 200m);
        await budgets.SetAsync("TWD", "運動", 100m);

        var home = Render<Home>();
        home.WaitForAssertion(() => Assert.Single(home.FindAll(".month-budget")));
        Assert.Contains("400 / 1,000 TWD", home.Find(".budget-amount").TextContent);
        Assert.Contains("已用 40%・剩 600", home.Find(".budget-note").TextContent);
        Assert.Equal("大類別預算：Diet 超支", home.Find(".month-budget p").TextContent);

        var month = Render<MonthDashboard>(p => p.Add(c => c.Year, 2026).Add(c => c.Month, 10));
        month.WaitForAssertion(() => Assert.Equal(["全部支出", "Diet", "運動"], month.FindAll(".budget-name").Select(e => e.TextContent)));
        Assert.Contains("已用 150%・超支 100", month.FindAll(".budget-note")[1].TextContent);
        Assert.Single(month.FindAll(".budget-track .over"));
    }
}
