using ExpenseDashboard.Domain.Rules;
using ExpenseDashboard.Domain.Transactions;

namespace ExpenseDashboard.Domain.Reports;

/// <summary>某分類的支出合計；<see cref="Share"/> 為占該期間總支出比例（0–1）。</summary>
public sealed record CategoryTotal(string Name, decimal Amount, decimal Share);

/// <summary>年度花費摘要。<see cref="MonthCount"/> 為有分析的月份數（第一個到最後一個有資料的月份）。</summary>
public sealed record YearSummary(
    int Year,
    decimal Total,
    int Count,
    int MonthCount,
    decimal MonthlyAverage,
    MonthAnalysis? PeakMonth);

/// <summary>
/// 年度「較去年同期」：<see cref="PeriodStart"/> 到 <see cref="PeriodEnd"/>（皆為今年的日期）的支出，對比去年同一段日期。
/// 平常從 1/1 起算；去年年中才開始記帳時，兩年都從去年開始記帳的那一天起算（使用者指定），避免比例偏高。
/// <see cref="Ratio"/> 為增減比例（0.1 = 多 10%），去年同期沒有支出、或還沒有可比的期間時為 null。
/// </summary>
public sealed record YearComparison(
    DateOnly PeriodStart, DateOnly PeriodEnd, decimal CurrentTotal, decimal PreviousTotal, decimal? Ratio)
{
    /// <summary>兩年是否有重疊的可比期間；今年還沒到去年開始記帳的那一天、或今年才開始記帳時為 false。</summary>
    public bool HasPeriod => PeriodStart <= PeriodEnd;

    /// <summary>是否因為去年年中才開始記帳而不是從 1/1 起算。</summary>
    public bool StartsLate => PeriodStart.DayOfYear > 1;
}

/// <summary>
/// 單月花費分析。<see cref="ChangeRatio"/> 為相對上月、<see cref="YearOverYearRatio"/> 為相對去年同月的
/// 增減比例（0.1 = 多 10%），比較基準沒有支出時為 null。
/// <see cref="MajorCategories"/> 是給圓餅圖用的大類別分布：只列年度前幾名的大類別，其餘併入「其他」。
/// </summary>
public sealed record MonthAnalysis(
    int Year,
    int Month,
    decimal Total,
    int Count,
    decimal DailyAverage,
    decimal? ChangeRatio,
    decimal? YearOverYearRatio,
    IReadOnlyList<CategoryTotal> MajorCategories)
{
    public string Label => $"{Year}/{Month:00}";
}

/// <summary>年度每月花費；尚未到來的月份 <see cref="Total"/> 為 null（圖上不畫），已過去但沒花費的月份為 0。</summary>
public sealed record MonthValue(int Month, decimal? Total)
{
    public string Label => $"{Month} 月";
}

/// <summary>某一天的花費；<see cref="Cumulative"/> 是當月 1 日到這天的累計。尚未到來的日子兩者皆為 null。</summary>
public sealed record DayValue(int Day, decimal? Amount, decimal? Cumulative);

/// <summary>每月儀表板的大類別（含底下各類別，皆依金額由大到小）；<see cref="Share"/> 為占當月總支出比例。</summary>
public sealed record MajorCategoryBreakdown(string Name, decimal Amount, decimal Share, IReadOnlyList<CategoryTotal> Categories);

/// <summary>單筆支出（「最高單筆支出」與「全部支出」列表用）。<see cref="MajorCategory"/> 規則同大類別分布（沒有大類別時等於類別）。</summary>
public sealed record ExpenseRow(DateOnly Date, string MajorCategory, string Category, string? Note, decimal Amount)
{
    /// <summary>帳戶；只有交易明細頁會填。</summary>
    public string? Account { get; init; }
}

/// <summary>
/// 每月儀表板的資料。<see cref="Expenses"/> 是當月全部支出（日期新到舊，同一天金額大到小），排序與篩選見 <see cref="ExpenseList"/>。
///<see cref="ChangeRatio"/>／<see cref="YearOverYearRatio"/> 規則同 <see cref="MonthAnalysis"/>（比較基準沒有支出時為 null）。
/// <see cref="Days"/> 為當月每一天（1 日到月底）；<see cref="PreviousCumulative"/> 是上個月同一天的累計，
/// 與 <see cref="Days"/> 等長，上個月沒有那一天（例如 3 月 31 日對 2 月）時為 null。
/// </summary>
public sealed record MonthDetail(
    int Year,
    int Month,
    decimal Total,
    int Count,
    decimal DailyAverage,
    decimal PreviousTotal,
    decimal? ChangeRatio,
    decimal PreviousYearTotal,
    decimal? YearOverYearRatio,
    IReadOnlyList<DayValue> Days,
    IReadOnlyList<decimal?> PreviousCumulative,
    DayValue? PeakDay,
    IReadOnlyList<MajorCategoryBreakdown> MajorCategories,
    IReadOnlyList<ExpenseRow> TopExpenses,
    IReadOnlyList<ExpenseRow> Expenses);

public enum TrendItemKind
{
    MajorCategory,
    Category,
    /// <summary>備註關鍵字規則（<see cref="KeywordRule"/>）。</summary>
    Keyword,
    /// <summary>CSV「標籤」欄的單一標籤（拆法見 <see cref="TagCalculator.SplitTags"/>）。</summary>
    Tag,
}

/// <summary>
/// 可在趨勢折線圖上選擇的項目（大類別、類別、備註關鍵字規則或標籤）。<see cref="Monthly"/> 固定 12 筆（1–12 月），
/// 規則同 <see cref="MonthValue"/>：未來月份為 null，沒花費的月份為 0。
/// </summary>
public sealed record TrendItem(TrendItemKind Kind, string Name, decimal YearTotal, IReadOnlyList<decimal?> Monthly)
{
    /// <summary>關鍵字規則的資料庫 Id；其他種類為 null。</summary>
    public int? RuleId { get; init; }

    /// <summary>
    /// 穩定的識別字串，用來記住使用者的選擇（例如 <c>c:運動</c>、<c>m:Diet</c>、<c>k:3</c>、<c>t:旅行</c>）。
    /// 關鍵字規則用 Id 而不是名稱，改名後選擇仍然有效。
    /// </summary>
    public string Id => Kind switch
    {
        TrendItemKind.MajorCategory => $"m:{Name}",
        TrendItemKind.Keyword => $"k:{RuleId}",
        TrendItemKind.Tag => $"t:{Name}",
        _ => $"c:{Name}",
    };

    public string DisplayName => Kind switch
    {
        TrendItemKind.MajorCategory => $"{Name}（大類別）",
        TrendItemKind.Keyword => $"{Name}（備註）",
        TrendItemKind.Tag => $"{Name}（標籤）",
        _ => Name,
    };
}

/// <summary>
/// 儀表板的彙總計算，只看支出（收支區分為「收」的紀錄一律忽略）。
/// 呼叫端負責先篩好貨幣，這裡不混算不同貨幣。
/// </summary>
public static class DashboardCalculator
{
    public const string UncategorizedName = "未分類";
    public const string OtherName = "其他";

    /// <summary>每張月卡片圓餅圖固定列出的年度前幾名大類別（其餘併入「其他」）。</summary>
    public const int FeaturedMajorCategoryCount = 5;

    /// <summary>每月儀表板「最高單筆支出」列出的筆數。</summary>
    public const int TopExpenseCount = 10;

    /// <summary>
    /// 逐月分析 <paramref name="year"/> 年的支出，範圍是該年第一個到最後一個有支出的月份，
    /// 中間沒有支出的月份也會出現（金額為 0）。月份由舊到新。
    /// <paramref name="transactions"/> 應包含前一年的資料，用來計算「較上月」（1 月）與「較去年同月」。
    /// </summary>
    /// <param name="today">用來判斷進行中的月份：當月的日均只除到今天為止的天數。</param>
    public static IReadOnlyList<MonthAnalysis> AnalyzeMonths(IEnumerable<Transaction> transactions, int year, DateOnly today)
    {
        var expenses = Expenses(transactions).ToList();
        var byMonth = expenses
            .GroupBy(t => new DateOnly(t.Date.Year, t.Date.Month, 1))
            .ToDictionary(g => g.Key, g => g.ToList());

        var monthsInYear = byMonth.Keys.Where(m => m.Year == year).ToList();
        if (monthsInYear.Count == 0)
        {
            return [];
        }

        var featured = FeaturedMajorCategories(expenses.Where(t => t.Date.Year == year));

        var result = new List<MonthAnalysis>();
        for (var month = monthsInYear.Min(); month <= monthsInYear.Max(); month = month.AddMonths(1))
        {
            var items = byMonth.GetValueOrDefault(month) ?? [];
            var total = items.Sum(t => t.Amount);

            result.Add(new MonthAnalysis(
                month.Year,
                month.Month,
                total,
                items.Count,
                total / DaysCounted(month, today),
                Ratio(total, MonthTotal(byMonth, month.AddMonths(-1))),
                Ratio(total, MonthTotal(byMonth, month.AddYears(-1))),
                BreakdownByMajorCategory(items, featured)));
        }
        return result;
    }

    /// <summary>
    /// 單月詳細分析（每月儀表板）。<paramref name="transactions"/> 需包含上個月與去年同月的資料。
    /// 日均規則同 <see cref="AnalyzeMonths"/>：進行中的月份只除到今天為止的天數；尚未到來的月份每日資料皆為 null。
    /// </summary>
    public static MonthDetail AnalyzeMonth(IEnumerable<Transaction> transactions, int year, int month, DateOnly today)
    {
        var expenses = Expenses(transactions).ToList();
        var first = new DateOnly(year, month, 1);
        var inMonth = expenses.Where(t => t.Date.Year == year && t.Date.Month == month).ToList();
        var total = inMonth.Sum(t => t.Amount);
        var previousTotal = MonthSum(expenses, first.AddMonths(-1));
        var previousYearTotal = MonthSum(expenses, first.AddYears(-1));

        var days = DateTime.DaysInMonth(year, month);
        var shownDays = IsFuture(year, month, today) ? 0 : (year == today.Year && month == today.Month ? today.Day : days);
        var dayValues = CumulativeByDay(inMonth, days, shownDays);

        var previous = first.AddMonths(-1);
        var previousDays = DateTime.DaysInMonth(previous.Year, previous.Month);
        var previousCumulative = CumulativeByDay(
                expenses.Where(t => t.Date.Year == previous.Year && t.Date.Month == previous.Month).ToList(), previousDays, previousDays)
            .Select(d => d.Cumulative)
            .Concat(Enumerable.Repeat<decimal?>(null, Math.Max(0, days - previousDays)))
            .Take(days)
            .ToList();

        var majors = inMonth
            .GroupBy(MajorCategoryName, StringComparer.Ordinal)
            .Select(g =>
            {
                var amount = g.Sum(t => t.Amount);
                var categories = g
                    .GroupBy(CategoryName, StringComparer.Ordinal)
                    .Select(c => new CategoryTotal(c.Key, c.Sum(t => t.Amount), total == 0 ? 0 : c.Sum(t => t.Amount) / total))
                    .Where(c => c.Amount > 0)
                    .OrderByDescending(c => c.Amount)
                    .ThenBy(c => c.Name, StringComparer.Ordinal)
                    .ToList();
                return new MajorCategoryBreakdown(g.Key, amount, total == 0 ? 0 : amount / total, categories);
            })
            .Where(m => m.Amount > 0)
            .OrderByDescending(m => m.Amount)
            .ThenBy(m => m.Name, StringComparer.Ordinal)
            .ToList();

        var top = inMonth
            .OrderByDescending(t => t.Amount)
            .ThenByDescending(t => t.Date)
            .ThenBy(t => t.Category, StringComparer.Ordinal)
            .Take(TopExpenseCount)
            .Select(ToExpenseRow)
            .ToList();

        var all = ExpenseList.Apply(inMonth.Select(ToExpenseRow), ExpenseSort.DateDescending, ExpenseFilter.All);

        return new MonthDetail(
            year,
            month,
            total,
            inMonth.Count,
            total / DaysCounted(first, today),
            previousTotal,
            Ratio(total, previousTotal),
            previousYearTotal,
            Ratio(total, previousYearTotal),
            dayValues,
            previousCumulative,
            dayValues.Where(d => d.Amount > 0).MaxBy(d => d.Amount),
            majors,
            top,
            all);
    }

    /// <summary>由 <see cref="AnalyzeMonths"/> 的結果彙總出年度摘要。</summary>
    public static YearSummary SummarizeYear(int year, IReadOnlyList<MonthAnalysis> months)
    {
        var total = months.Sum(m => m.Total);
        var peak = months.Where(m => m.Total > 0).MaxBy(m => m.Total);
        return new YearSummary(
            year,
            total,
            months.Sum(m => m.Count),
            months.Count,
            months.Count == 0 ? 0 : total / months.Count,
            peak);
    }

    /// <summary>
    /// 年度較去年同期。進行中的年度比到 <paramref name="today"/>（去年同一天；2/29 對應 2/28），
    /// 已結束的年度比整年。<paramref name="transactions"/> 需包含前一年的資料。
    /// </summary>
    /// <param name="firstRecorded">
    /// 開始記帳的日期（所有資料中最早的一筆，不分貨幣）；晚於去年 1/1 時，兩年都從這一天起算。null 表示從 1/1 起算。
    /// </param>
    public static YearComparison CompareWithPreviousYear(
        IEnumerable<Transaction> transactions, int year, DateOnly today, DateOnly? firstRecorded = null)
    {
        var periodEnd = year == today.Year ? today : new DateOnly(year, 12, 31);
        var previousEnd = periodEnd.AddYears(-1);
        var previousStart = new DateOnly(year - 1, 1, 1);
        if (firstRecorded > previousStart)
        {
            previousStart = firstRecorded.Value;
        }
        var periodStart = previousStart.AddYears(1);
        var expenses = Expenses(transactions).ToList();

        var current = expenses
            .Where(t => t.Date >= periodStart && t.Date <= periodEnd)
            .Sum(t => t.Amount);
        var previous = expenses
            .Where(t => t.Date >= previousStart && t.Date <= previousEnd)
            .Sum(t => t.Amount);

        return new YearComparison(periodStart, periodEnd, current, previous, Ratio(current, previous));
    }

    /// <summary><paramref name="year"/> 年 1–12 月每月的總花費。</summary>
    public static IReadOnlyList<MonthValue> MonthlyTotals(IEnumerable<Transaction> transactions, int year, DateOnly today)
    {
        var monthly = MonthlySeries(Expenses(transactions).Where(t => t.Date.Year == year), year, today);
        return monthly.Select((total, i) => new MonthValue(i + 1, total)).ToList();
    }

    /// <summary>
    /// 折線圖可選的項目，依序為：大類別、類別、標籤（皆只列該年有支出的，依年度總額由大到小；
    /// 標籤規則同 <see cref="TagCalculator.Summarize"/>，一筆多個標籤會算進每一個）、
    /// 備註關鍵字規則（全部列出，即使該年沒有符合的支出，依年度總額再依名稱排序）。
    /// 各附 12 個月的花費。大類別只列 CSV 中真的有填大類別的；沒有大類別的類別在「類別」組已經有一模一樣的線。
    /// </summary>
    public static IReadOnlyList<TrendItem> TrendItems(
        IEnumerable<Transaction> transactions, int year, DateOnly today, IEnumerable<KeywordRule>? rules = null)
    {
        var inYear = Expenses(transactions).Where(t => t.Date.Year == year).ToList();

        IEnumerable<TrendItem> ItemsBy(TrendItemKind kind, IEnumerable<Transaction> source, Func<Transaction, string> key) => source
            .GroupBy(key, StringComparer.Ordinal)
            .Select(g => new TrendItem(kind, g.Key, g.Sum(t => t.Amount), MonthlySeries(g, year, today)))
            .Where(i => i.YearTotal > 0)
            .OrderByDescending(i => i.YearTotal)
            .ThenBy(i => i.Name, StringComparer.Ordinal);

        var tagItems = TagCalculator.Summarize(inYear, year, today).Tags
            .Where(tag => tag.Total > 0)
            .Select(tag => new TrendItem(TrendItemKind.Tag, tag.Name, tag.Total, tag.Monthly));

        var keywordItems = (rules ?? [])
            .Select(rule =>
            {
                var matched = inYear.Where(t => rule.Matches(t.Note)).ToList();
                return new TrendItem(TrendItemKind.Keyword, rule.Name, matched.Sum(t => t.Amount), MonthlySeries(matched, year, today))
                {
                    RuleId = rule.Id,
                };
            })
            .OrderByDescending(i => i.YearTotal)
            .ThenBy(i => i.Name, StringComparer.Ordinal);

        return ItemsBy(TrendItemKind.MajorCategory, inYear.Where(t => t.MajorCategory is not null), MajorCategoryName)
            .Concat(ItemsBy(TrendItemKind.Category, inYear, CategoryName))
            .Concat(tagItems)
            .Concat(keywordItems)
            .ToList();
    }

    /// <summary>年度花費最多的前幾名大類別（依序），月卡片圓餅圖用它固定每個大類別的顏色。</summary>
    public static IReadOnlyList<string> FeaturedMajorCategories(IEnumerable<Transaction> transactions, int year) =>
        FeaturedMajorCategories(Expenses(transactions).Where(t => t.Date.Year == year));

    /// <summary>年度花費最多的前 <paramref name="count"/> 個類別（小分類），作為折線圖的預設選擇。</summary>
    public static IReadOnlyList<TrendItem> DefaultTrendItems(IReadOnlyList<TrendItem> items, int count = 3) =>
        items.Where(i => i.Kind == TrendItemKind.Category).Take(count).ToList();

    private static IEnumerable<Transaction> Expenses(IEnumerable<Transaction> transactions) =>
        transactions.Where(t => t.Type == TransactionType.Expense);

    /// <summary>沒有大類別的類別（例如「運動」）直接用類別名稱當大類別，不全部擠進同一個「未分類」。</summary>
    public static ExpenseRow ToExpenseRow(Transaction t) => new(t.Date, MajorCategoryName(t), CategoryName(t), t.Note, t.Amount);

    internal static string MajorCategoryName(Transaction t) => t.MajorCategory ?? CategoryName(t);

    private static string CategoryName(Transaction t) => string.IsNullOrEmpty(t.Category) ? UncategorizedName : t.Category;

    private static decimal MonthTotal(Dictionary<DateOnly, List<Transaction>> byMonth, DateOnly month) =>
        byMonth.GetValueOrDefault(month)?.Sum(t => t.Amount) ?? 0;

    private static decimal MonthSum(IEnumerable<Transaction> expenses, DateOnly month) =>
        expenses.Where(t => t.Date.Year == month.Year && t.Date.Month == month.Month).Sum(t => t.Amount);

    /// <summary>該月每一天的花費與累計；超過 <paramref name="shownDays"/> 的日子為 null。</summary>
    private static List<DayValue> CumulativeByDay(IReadOnlyCollection<Transaction> inMonth, int days, int shownDays)
    {
        var daily = new decimal[days];
        foreach (var t in inMonth)
        {
            daily[t.Date.Day - 1] += t.Amount;
        }

        var result = new List<DayValue>(days);
        decimal running = 0;
        for (var day = 1; day <= days; day++)
        {
            if (day > shownDays)
            {
                result.Add(new DayValue(day, null, null));
                continue;
            }
            running += daily[day - 1];
            result.Add(new DayValue(day, daily[day - 1], running));
        }
        return result;
    }

    private static decimal? Ratio(decimal current, decimal baseline) =>
        baseline == 0 ? null : (current - baseline) / baseline;

    private static int DaysCounted(DateOnly month, DateOnly today) =>
        month.Year == today.Year && month.Month == today.Month
            ? today.Day
            : DateTime.DaysInMonth(month.Year, month.Month);

    /// <summary>今天之後的月份算「尚未到來」。</summary>
    private static bool IsFuture(int year, int month, DateOnly today) =>
        year > today.Year || (year == today.Year && month > today.Month);

    private static decimal?[] MonthlySeries(IEnumerable<Transaction> expenses, int year, DateOnly today)
    {
        var sums = new decimal[12];
        foreach (var t in expenses)
        {
            sums[t.Date.Month - 1] += t.Amount;
        }
        return Enumerable.Range(1, 12)
            .Select(m => IsFuture(year, m, today) ? (decimal?)null : sums[m - 1])
            .ToArray();
    }

    private static IReadOnlyList<string> FeaturedMajorCategories(IEnumerable<Transaction> expenses) => expenses
        .GroupBy(MajorCategoryName, StringComparer.Ordinal)
        .Select(g => (Name: g.Key, Amount: g.Sum(t => t.Amount)))
        .Where(g => g.Amount > 0)
        .OrderByDescending(g => g.Amount)
        .ThenBy(g => g.Name, StringComparer.Ordinal)
        .Take(FeaturedMajorCategoryCount)
        .Select(g => g.Name)
        .ToList();

    /// <summary>
    /// 依「大類別」分布，只列 <paramref name="featured"/> 中的大類別（依其順序，金額為 0 的略過），
    /// 其他大類別合併成最後一項「其他」。
    /// </summary>
    private static IReadOnlyList<CategoryTotal> BreakdownByMajorCategory(
        IReadOnlyCollection<Transaction> expenses, IReadOnlyList<string> featured)
    {
        var total = expenses.Sum(t => t.Amount);
        if (total == 0)
        {
            return [];
        }

        var sums = expenses
            .GroupBy(MajorCategoryName, StringComparer.Ordinal)
            .ToDictionary(g => g.Key, g => g.Sum(t => t.Amount), StringComparer.Ordinal);

        var result = featured
            .Where(name => sums.GetValueOrDefault(name) > 0)
            .Select(name => new CategoryTotal(name, sums[name], sums[name] / total))
            .ToList();

        var rest = total - result.Sum(c => c.Amount);
        if (rest > 0)
        {
            result.Add(new CategoryTotal(OtherName, rest, rest / total));
        }
        return result;
    }
}
