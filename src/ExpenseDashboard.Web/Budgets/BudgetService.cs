using ExpenseDashboard.Domain.Reports;
using ExpenseDashboard.Domain.Rules;
using ExpenseDashboard.Domain.Transactions;
using ExpenseDashboard.Web.Data;
using Microsoft.EntityFrameworkCore;

namespace ExpenseDashboard.Web.Budgets;

/// <summary>預算設定頁的一列；<see cref="LastMonth"/> 是上個月的花費，給設定金額時參考。</summary>
public sealed record BudgetRow(string MajorCategory, decimal? Limit, decimal LastMonth);

/// <summary>每月預算的讀取與設定；進度計算見 <see cref="BudgetCalculator"/>。</summary>
public class BudgetService(IDbContextFactory<ExpenseDbContext> dbFactory, TimeProvider timeProvider)
{
    public const decimal MaxAmount = 999_999_999m;

    /// <summary>
    /// 可設定的項目：全部支出在最前，其次是最近 12 個月（含本月）有花費的大類別，依這段期間的金額由大到小，
    /// 最後是已設定預算但最近沒有花費的大類別（才能取消）。
    /// </summary>
    public async Task<IReadOnlyList<BudgetRow>> ListAsync(string currency, CancellationToken cancellationToken = default)
    {
        var today = DateOnly.FromDateTime(timeProvider.GetLocalNow().DateTime);
        var thisMonth = new DateOnly(today.Year, today.Month, 1);
        var lastMonth = thisMonth.AddMonths(-1);
        var from = thisMonth.AddMonths(-11);

        await using var db = await dbFactory.CreateDbContextAsync(cancellationToken);
        var transactions = await db.Transactions
            .AsNoTracking()
            .Where(t => t.Type == TransactionType.Expense && t.Currency == currency && t.Date >= from)
            .ToListAsync(cancellationToken);
        CategoryMapping.Apply(transactions, await db.CategoryMappings.AsNoTracking().ToListAsync(cancellationToken));
        var limits = await db.Budgets
            .AsNoTracking()
            .Where(b => b.Currency == currency)
            .ToDictionaryAsync(b => b.MajorCategory, b => b.Amount, StringComparer.Ordinal, cancellationToken);

        var recent = BudgetCalculator.SpentByMajorCategory(transactions);
        var last = BudgetCalculator.SpentByMajorCategory(transactions.Where(t => t.Date >= lastMonth && t.Date < thisMonth));

        BudgetRow Row(string major, decimal spent) =>
            new(major, limits.TryGetValue(major, out var limit) ? limit : null, spent);

        return recent.Keys
            .Union(limits.Keys.Where(k => k != Budget.Total), StringComparer.Ordinal)
            .OrderByDescending(major => recent.GetValueOrDefault(major))
            .ThenBy(major => major, StringComparer.Ordinal)
            .Select(major => Row(major, last.GetValueOrDefault(major)))
            .Prepend(Row(Budget.Total, last.Values.Sum()))
            .ToList();
    }

    /// <summary>設定每月上限；<paramref name="amount"/> 為 null 表示取消。</summary>
    public async Task SetAsync(string currency, string majorCategory, decimal? amount, CancellationToken cancellationToken = default)
    {
        if (amount is <= 0 or > MaxAmount)
        {
            throw new ArgumentOutOfRangeException(nameof(amount));
        }

        await using var db = await dbFactory.CreateDbContextAsync(cancellationToken);
        var budget = await db.Budgets.SingleOrDefaultAsync(
            b => b.Currency == currency && b.MajorCategory == majorCategory, cancellationToken);
        if (amount is null)
        {
            if (budget is not null)
            {
                db.Budgets.Remove(budget);
            }
        }
        else
        {
            budget ??= db.Budgets.Add(new Budget { Currency = currency, MajorCategory = majorCategory }).Entity;
            budget.Amount = amount.Value;
        }
        await db.SaveChangesAsync(cancellationToken);
    }
}
