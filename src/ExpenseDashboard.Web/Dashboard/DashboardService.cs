using ExpenseDashboard.Domain.Reports;
using ExpenseDashboard.Domain.Rules;
using ExpenseDashboard.Domain.Transactions;
using ExpenseDashboard.Web.Data;
using Microsoft.EntityFrameworkCore;

namespace ExpenseDashboard.Web.Dashboard;

public sealed record DashboardFilter(int Year, string Currency);

public sealed record DashboardOptions(IReadOnlyList<int> Years, IReadOnlyList<string> Currencies)
{
    /// <summary>預設篩選：最新一年；有 TWD 就用 TWD，否則用筆數最多的貨幣。沒有任何支出時為 null。</summary>
    public DashboardFilter? DefaultFilter() =>
        Years.Count == 0
            ? null
            : new DashboardFilter(
                Years[0],
                Currencies.Contains(DashboardService.DefaultCurrency) || Currencies.Count == 0
                    ? DashboardService.DefaultCurrency
                    : Currencies[0]);
}

public sealed record MonthFilter(int Year, int Month, string Currency);

/// <param name="FeaturedMajorCategories">與儀表板月卡片相同的年度前幾名大類別，讓同一個大類別在兩個頁面同色。</param>
/// <param name="HasPrevious">資料中是否還有比這個月更早的月份（決定「上個月」導覽是否可按）。</param>
/// <param name="HasNext">資料中是否還有比這個月更晚的月份。</param>
/// <param name="Budgets">這個月各項預算的進度；沒設定預算時為空。</param>
public sealed record MonthPageData(
    MonthDetail Detail,
    IReadOnlyList<string> FeaturedMajorCategories,
    bool HasPrevious,
    bool HasNext,
    IReadOnlyList<BudgetProgress> Budgets);

/// <param name="FeaturedMajorCategories">圓餅圖固定配色的大類別（年度前幾名，依序），每張月卡片共用。</param>
/// <param name="Budgets">各月份（1–12，只有 <paramref name="Months"/> 裡的）的預算進度；沒設定預算時各月皆為空。</param>
public sealed record DashboardData(
    YearSummary Year,
    YearComparison YearComparison,
    IReadOnlyList<MonthAnalysis> Months,
    IReadOnlyList<MonthValue> MonthlyTotals,
    IReadOnlyList<TrendItem> TrendItems,
    IReadOnlyList<string> FeaturedMajorCategories,
    IReadOnlyDictionary<int, IReadOnlyList<BudgetProgress>> Budgets);

/// <summary>
/// 從資料庫取出指定年份與貨幣的支出，套用使用者設定的「類別 → 大類別」（<see cref="CategoryMapping"/>），
/// 再交給 <see cref="DashboardCalculator"/> 彙總。
/// </summary>
public class DashboardService(IDbContextFactory<ExpenseDbContext> dbFactory, TimeProvider timeProvider)
{
    public const string DefaultCurrency = "TWD";

    /// <summary>有支出的年份（新到舊）與貨幣（筆數多到少）。</summary>
    public async Task<DashboardOptions> GetOptionsAsync(CancellationToken cancellationToken = default)
    {
        await using var db = await dbFactory.CreateDbContextAsync(cancellationToken);
        var expenses = db.Transactions.Where(t => t.Type == TransactionType.Expense);

        var years = await expenses
            .Select(t => t.Date.Year)
            .Distinct()
            .OrderByDescending(y => y)
            .ToListAsync(cancellationToken);

        var currencies = await expenses
            .GroupBy(t => t.Currency)
            .OrderByDescending(g => g.Count())
            .ThenBy(g => g.Key)
            .Select(g => g.Key)
            .ToListAsync(cancellationToken);

        return new DashboardOptions(years, currencies);
    }

    public async Task<DashboardData> LoadAsync(DashboardFilter filter, CancellationToken cancellationToken = default)
    {
        await using var db = await dbFactory.CreateDbContextAsync(cancellationToken);

        // 多撈前一整年：1 月的「較上月」與每月的「較去年同月」都需要。
        var from = new DateOnly(filter.Year - 1, 1, 1);
        var to = new DateOnly(filter.Year, 12, 31);
        var transactions = await db.Transactions
            .AsNoTracking()
            .Where(t => t.Type == TransactionType.Expense
                        && t.Currency == filter.Currency
                        && t.Date >= from
                        && t.Date <= to)
            .ToListAsync(cancellationToken);

        CategoryMapping.Apply(transactions, await db.CategoryMappings.AsNoTracking().ToListAsync(cancellationToken));

        var budgets = await LoadBudgetsAsync(db, filter.Currency, cancellationToken);
        var rules = await db.KeywordRules.AsNoTracking().ToListAsync(cancellationToken);

        // 開始記帳日不分貨幣與收支：某個貨幣年中才第一次用到，不代表那時才開始記帳。
        var firstRecorded = await db.Transactions
            .OrderBy(t => t.Date)
            .Select(t => (DateOnly?)t.Date)
            .FirstOrDefaultAsync(cancellationToken);

        var today = DateOnly.FromDateTime(timeProvider.GetLocalNow().DateTime);
        var months = DashboardCalculator.AnalyzeMonths(transactions, filter.Year, today);

        return new DashboardData(
            DashboardCalculator.SummarizeYear(filter.Year, months),
            DashboardCalculator.CompareWithPreviousYear(transactions, filter.Year, today, firstRecorded),
            months,
            DashboardCalculator.MonthlyTotals(transactions, filter.Year, today),
            DashboardCalculator.TrendItems(transactions, filter.Year, today, rules),
            DashboardCalculator.FeaturedMajorCategories(transactions, filter.Year),
            months.ToDictionary(m => m.Month, m => BudgetCalculator.Progress(transactions, budgets, m.Year, m.Month)));
    }

    private static Task<List<Budget>> LoadBudgetsAsync(
        ExpenseDbContext db, string currency, CancellationToken cancellationToken) =>
        db.Budgets.AsNoTracking().Where(b => b.Currency == currency).ToListAsync(cancellationToken);

    /// <summary>匯出用的年度彙總表（<see cref="SummaryCsv"/>），數字與儀表板一致；該年沒有支出時為 null。</summary>
    public async Task<string?> LoadSummaryCsvAsync(DashboardFilter filter, CancellationToken cancellationToken = default)
    {
        await using var db = await dbFactory.CreateDbContextAsync(cancellationToken);
        var transactions = await db.Transactions
            .AsNoTracking()
            .Where(t => t.Type == TransactionType.Expense && t.Currency == filter.Currency && t.Date.Year == filter.Year)
            .ToListAsync(cancellationToken);
        CategoryMapping.Apply(transactions, await db.CategoryMappings.AsNoTracking().ToListAsync(cancellationToken));
        return SummaryCsv.Build(transactions, filter.Year, filter.Currency);
    }

    /// <summary>交易明細頁的資料：這個貨幣的全部支出（不分期間，順序不固定，由 <see cref="ExpenseList"/> 排序）。</summary>
    public async Task<IReadOnlyList<ExpenseRow>> LoadExpensesAsync(string currency, CancellationToken cancellationToken = default)
    {
        await using var db = await dbFactory.CreateDbContextAsync(cancellationToken);
        var transactions = await db.Transactions
            .AsNoTracking()
            .Where(t => t.Type == TransactionType.Expense && t.Currency == currency)
            .ToListAsync(cancellationToken);
        CategoryMapping.Apply(transactions, await db.CategoryMappings.AsNoTracking().ToListAsync(cancellationToken));
        return transactions.Select(t => DashboardCalculator.ToExpenseRow(t) with { Account = t.Account }).ToList();
    }

    /// <summary>每月儀表板的資料：該月、上個月、去年同月，以及用來固定大類別顏色的年度前幾名。</summary>
    public async Task<MonthPageData> LoadMonthAsync(MonthFilter filter, CancellationToken cancellationToken = default)
    {
        await using var db = await dbFactory.CreateDbContextAsync(cancellationToken);

        // 與 LoadAsync 同一段範圍（前一整年到該年底）：涵蓋 1 月的上個月、去年同月與年度前幾名。
        var from = new DateOnly(filter.Year - 1, 1, 1);
        var to = new DateOnly(filter.Year, 12, 31);
        var expenses = db.Transactions.Where(t => t.Type == TransactionType.Expense && t.Currency == filter.Currency);
        var transactions = await expenses
            .AsNoTracking()
            .Where(t => t.Date >= from && t.Date <= to)
            .ToListAsync(cancellationToken);
        CategoryMapping.Apply(transactions, await db.CategoryMappings.AsNoTracking().ToListAsync(cancellationToken));

        var dates = expenses.Select(t => t.Date);
        var earliest = await dates.OrderBy(d => d).Select(d => (DateOnly?)d).FirstOrDefaultAsync(cancellationToken);
        var latest = await dates.OrderByDescending(d => d).Select(d => (DateOnly?)d).FirstOrDefaultAsync(cancellationToken);

        var first = new DateOnly(filter.Year, filter.Month, 1);
        var today = DateOnly.FromDateTime(timeProvider.GetLocalNow().DateTime);
        return new MonthPageData(
            DashboardCalculator.AnalyzeMonth(transactions, filter.Year, filter.Month, today),
            DashboardCalculator.FeaturedMajorCategories(transactions, filter.Year),
            earliest is { } e && e < first,
            latest is { } l && l >= first.AddMonths(1),
            BudgetCalculator.Progress(
                transactions, await LoadBudgetsAsync(db, filter.Currency, cancellationToken), filter.Year, filter.Month));
    }
}
