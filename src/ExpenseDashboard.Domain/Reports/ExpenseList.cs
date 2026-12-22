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
/// 「全部支出」列表的類別篩選：兩者皆為 null 表示全部；只有 <see cref="MajorCategory"/> 表示整個大類別；
/// 兩者都有表示該大類別底下的單一類別（不同大類別可能有同名類別）。
/// <see cref="Date"/> 與 <see cref="Keyword"/> 是另外的條件，所有條件要同時符合。
/// </summary>
public sealed record ExpenseFilter(string? MajorCategory, string? Category)
{
    public static readonly ExpenseFilter All = new(null, null);

    /// <summary>只看這一天；null 表示不限。</summary>
    public DateOnly? Date { get; init; }

    /// <summary>備註或類別包含這段文字（不分大小寫，忽略頭尾空白）；null 或空白表示不限。</summary>
    public string? Keyword { get; init; }

    public bool Matches(ExpenseRow row) =>
        (MajorCategory is null || row.MajorCategory == MajorCategory)
        && (Category is null || row.Category == Category)
        && (Date is null || row.Date == Date)
        && MatchesKeyword(row);

    private bool MatchesKeyword(ExpenseRow row)
    {
        var keyword = Keyword?.Trim();
        return string.IsNullOrEmpty(keyword)
            || row.Category.Contains(keyword, StringComparison.OrdinalIgnoreCase)
            || row.Note?.Contains(keyword, StringComparison.OrdinalIgnoreCase) == true;
    }
}

/// <summary>「全部支出」列表的篩選與排序（純計算）。</summary>
public static class ExpenseList
{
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
