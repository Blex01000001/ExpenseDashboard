using ExpenseDashboard.Domain.Transactions;

namespace ExpenseDashboard.Domain.Reports;

/// <summary>
/// 每月花費上限。每個月（包含過去的月份）都用同一個金額，超支或剩下的都不結轉到下個月（使用者選定的規則）。
/// </summary>
public class Budget
{
    /// <summary><see cref="MajorCategory"/> 的這個值代表「全部支出」。不用 null：SQLite 的唯一索引不會擋重複的 null。</summary>
    public const string Total = "";

    public int Id { get; set; }

    public string Currency { get; set; } = string.Empty;

    /// <summary>大類別名稱（規則同儀表板：沒有大類別的類別用類別名稱），或 <see cref="Total"/>。</summary>
    public string MajorCategory { get; set; } = Total;

    public decimal Amount { get; set; }
}

/// <summary>某個月某項預算的使用進度；<see cref="MajorCategory"/> 為 <see cref="Budget.Total"/> 時是全部支出。</summary>
public sealed record BudgetProgress(string MajorCategory, decimal Limit, decimal Spent)
{
    public bool IsTotal => MajorCategory == Budget.Total;

    /// <summary>已使用比例（1 = 剛好用完）。</summary>
    public decimal Ratio => Spent / Limit;

    public bool IsOver => Spent > Limit;

    /// <summary>剩餘金額；超支時為負。</summary>
    public decimal Remaining => Limit - Spent;
}

public static class BudgetCalculator
{
    /// <summary>
    /// 某個月每項預算的進度：全部支出在最前，其次依使用比例由高到低。沒有花費的預算也列出（已用 0）。
    /// 呼叫端負責讓 <paramref name="transactions"/> 與 <paramref name="budgets"/> 是同一個貨幣。
    /// </summary>
    public static IReadOnlyList<BudgetProgress> Progress(
        IEnumerable<Transaction> transactions, IReadOnlyCollection<Budget> budgets, int year, int month)
    {
        if (budgets.Count == 0)
        {
            return [];
        }

        var spent = SpentByMajorCategory(transactions.Where(t => t.Date.Year == year && t.Date.Month == month));
        return budgets
            .Select(b => new BudgetProgress(
                b.MajorCategory,
                b.Amount,
                b.MajorCategory == Budget.Total ? spent.Values.Sum() : spent.GetValueOrDefault(b.MajorCategory)))
            .OrderByDescending(p => p.IsTotal)
            .ThenByDescending(p => p.Ratio)
            .ThenBy(p => p.MajorCategory, StringComparer.Ordinal)
            .ToList();
    }

    /// <summary>各大類別的支出合計（忽略收入），大類別規則同儀表板。</summary>
    public static Dictionary<string, decimal> SpentByMajorCategory(IEnumerable<Transaction> transactions) => transactions
        .Where(t => t.Type == TransactionType.Expense)
        .GroupBy(DashboardCalculator.MajorCategoryName, StringComparer.Ordinal)
        .ToDictionary(g => g.Key, g => g.Sum(t => t.Amount), StringComparer.Ordinal);
}
