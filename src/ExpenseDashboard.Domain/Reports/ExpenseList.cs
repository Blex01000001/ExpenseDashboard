namespace ExpenseDashboard.Domain.Reports;

/// <summary>每月儀表板「全部支出」列表的排序方式。</summary>
public enum ExpenseSort
{
    /// <summary>日期新到舊（預設）。</summary>
    DateDescending,
    DateAscending,
    AmountDescending,
    AmountAscending,
}

/// <summary>
/// 支出列表的篩選（每月儀表板「全部支出」與交易明細頁）：兩者皆為 null 表示全部；只有 <see cref="MajorCategory"/> 表示整個大類別；
/// 兩者都有表示該大類別底下的單一類別（不同大類別可能有同名類別）。
/// 其他屬性是另外的條件，所有條件要同時符合。
/// </summary>
public sealed record ExpenseFilter(string? MajorCategory, string? Category)
{
    public static readonly ExpenseFilter All = new(null, null);

    /// <summary>只看這一天；null 表示不限。</summary>
    public DateOnly? Date { get; init; }

    /// <summary>期間的第一天與最後一天（都包含）；null 表示那一端不限。</summary>
    public DateOnly? From { get; init; }

    public DateOnly? To { get; init; }

    /// <summary>只看這個帳戶；null 表示不限。</summary>
    public string? Account { get; init; }

    /// <summary>備註或類別包含這段文字（不分大小寫，忽略頭尾空白）；null 或空白表示不限。</summary>
    public string? Keyword { get; init; }

    public bool Matches(ExpenseRow row) =>
        (MajorCategory is null || row.MajorCategory == MajorCategory)
        && (Category is null || row.Category == Category)
        && (Date is null || row.Date == Date)
        && (From is null || row.Date >= From)
        && (To is null || row.Date <= To)
        && (Account is null || row.Account == Account)
        && MatchesKeyword(row);

    private bool MatchesKeyword(ExpenseRow row)
    {
        var keyword = Keyword?.Trim();
        return string.IsNullOrEmpty(keyword)
            || row.Category.Contains(keyword, StringComparison.OrdinalIgnoreCase)
            || row.Note?.Contains(keyword, StringComparison.OrdinalIgnoreCase) == true;
    }
}

/// <summary>篩選選單的一個大類別與底下的類別。</summary>
public sealed record CategoryGroup(string Name, IReadOnlyList<string> Categories);

/// <summary>支出列表的篩選與排序（純計算）。</summary>
public static class ExpenseList
{
    /// <summary>這些支出裡出現的大類別與類別，都依金額由大到小。</summary>
    public static IReadOnlyList<CategoryGroup> CategoryGroups(IEnumerable<ExpenseRow> rows) =>
        ByAmount(rows, r => r.MajorCategory)
            .Select(major => new CategoryGroup(major.Key, ByAmount(major, r => r.Category).Select(c => c.Key).ToList()))
            .ToList();

    private static IEnumerable<IGrouping<string, ExpenseRow>> ByAmount(IEnumerable<ExpenseRow> rows, Func<ExpenseRow, string> key) => rows
        .GroupBy(key, StringComparer.Ordinal)
        .OrderByDescending(g => g.Sum(r => r.Amount))
        .ThenBy(g => g.Key, StringComparer.Ordinal);

    /// <summary>
    /// 篩選後排序。次要排序固定，讓同值的列順序穩定：
    /// 日期排序時同一天金額大到小；金額排序時同金額日期新到舊；最後依類別、備註。
    /// </summary>
    public static IReadOnlyList<ExpenseRow> Apply(IEnumerable<ExpenseRow> rows, ExpenseSort sort, ExpenseFilter filter)
    {
        var filtered = rows.Where(filter.Matches);
        var ordered = sort switch
        {
            ExpenseSort.DateAscending => filtered.OrderBy(r => r.Date).ThenByDescending(r => r.Amount),
            ExpenseSort.AmountDescending => filtered.OrderByDescending(r => r.Amount).ThenByDescending(r => r.Date),
            ExpenseSort.AmountAscending => filtered.OrderBy(r => r.Amount).ThenByDescending(r => r.Date),
            _ => filtered.OrderByDescending(r => r.Date).ThenByDescending(r => r.Amount),
        };
        return ordered
            .ThenBy(r => r.Category, StringComparer.Ordinal)
            .ThenBy(r => r.Note ?? string.Empty, StringComparer.Ordinal)
            .ToList();
    }
}
