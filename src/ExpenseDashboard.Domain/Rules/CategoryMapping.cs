using ExpenseDashboard.Domain.Transactions;

namespace ExpenseDashboard.Domain.Rules;

/// <summary>
/// 使用者自訂的「類別 → 大類別」對應，給 CSV 沒填大類別的類別歸組用。
/// 只在統計時套用，不寫回交易資料：寫回的話，下次匯入會因為內容和匯出檔不同而被覆寫。
/// </summary>
public class CategoryMapping
{
    public const int MaxNameLength = 100;

    public int Id { get; set; }

    public string Category { get; set; } = string.Empty;

    public string MajorCategory { get; set; } = string.Empty;

    /// <summary>
    /// 替沒有大類別的交易補上對應的大類別；CSV 已有大類別的不動。
    /// 會直接修改 <paramref name="transactions"/>，只能用在不追蹤（AsNoTracking）的資料上。
    /// <para>
    /// 若某個類別本身就是別人歸入的大類別（例如「健身」歸到「運動」，而「運動」也是沒有大類別的類別），
    /// 它也算進同名的大類別，否則折線圖的「運動（大類別）」會漏掉它。只套用一層，不連鎖。
    /// </para>
    /// </summary>
    public static void Apply(IEnumerable<Transaction> transactions, IReadOnlyCollection<CategoryMapping> mappings)
    {
        if (mappings.Count == 0)
        {
            return;
        }

        var majorByCategory = mappings.ToDictionary(m => m.Category, m => m.MajorCategory, StringComparer.Ordinal);
        var majors = majorByCategory.Values.ToHashSet(StringComparer.Ordinal);
        foreach (var transaction in transactions.Where(t => t.MajorCategory is null))
        {
            if (majorByCategory.TryGetValue(transaction.Category, out var major))
            {
                transaction.MajorCategory = major;
            }
            else if (majors.Contains(transaction.Category))
            {
                transaction.MajorCategory = transaction.Category;
            }
        }
    }
}
