using ExpenseDashboard.Domain.Reports;
using ExpenseDashboard.Domain.Transactions;

namespace ExpenseDashboard.Tests.Reports;

public class BudgetCalculatorTests
{
    [Fact]
    public void Progress_counts_only_expenses_of_that_month_with_the_total_first()
    {
        Transaction[] transactions =
        [
            New(300m, 3, "Diet"),
            New(100m, 3, null, category: "運動"),
            New(999m, 2, "Diet"),
            New(5000m, 3, "Income", type: TransactionType.Income),
        ];
        Budget[] budgets = [Limit("運動", 80m), Limit("Diet", 400m), Limit("Home", 500m), Limit(Budget.Total, 1000m)];

        var progress = BudgetCalculator.Progress(transactions, budgets, 2025, 3);

        // 全部支出在前，其次依使用比例；沒有大類別的類別用類別名稱；沒花費的也列出。
        Assert.Equal([(Budget.Total, 400m), ("運動", 100m), ("Diet", 300m), ("Home", 0m)], progress.Select(p => (p.MajorCategory, p.Spent)));
        Assert.Equal((0.4m, false, 600m), (progress[0].Ratio, progress[0].IsOver, progress[0].Remaining));
        Assert.Equal((true, -20m), (progress[1].IsOver, progress[1].Remaining));
    }

    [Fact]
    public void Spending_exactly_the_limit_is_not_over()
    {
        var progress = Assert.Single(BudgetCalculator.Progress([New(100m, 3, "Diet")], [Limit("Diet", 100m)], 2025, 3));

        Assert.False(progress.IsOver);
        Assert.Equal(1m, progress.Ratio);
    }

    [Fact]
    public void No_budgets_means_no_progress()
    {
        Assert.Empty(BudgetCalculator.Progress([New(100m, 3, "Diet")], [], 2025, 3));
    }

    private static Budget Limit(string major, decimal amount) => new() { Currency = "TWD", MajorCategory = major, Amount = amount };

    private static Transaction New(
        decimal amount, int month, string? major, string category = "午餐", TransactionType type = TransactionType.Expense) =>
        TestTransactions.Create(amount, new DateOnly(2025, month, 5), category, major, type: type);
}
