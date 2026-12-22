using ExpenseDashboard.Domain.Rules;
using ExpenseDashboard.Domain.Transactions;
using ExpenseDashboard.Web.Data;
using Microsoft.EntityFrameworkCore;

namespace ExpenseDashboard.Web.Categories;

/// <summary>
/// 一個沒有大類別的類別，與它目前歸入的大類別（null＝沒有設定，直接當大類別）。
/// 筆數與金額只算沒有大類別的支出（全部年份、全部貨幣）；已設定但目前沒有這種支出時為 0。
/// </summary>
public sealed record CategoryGroupRow(string Category, string? MajorCategory, int Count, decimal Total);

/// <param name="MajorCategories">可以選的既有大類別（CSV 裡的與已設定的），依名稱排序。</param>
public sealed record CategoryGroups(IReadOnlyList<CategoryGroupRow> Rows, IReadOnlyList<string> MajorCategories);

/// <summary>「類別 → 大類別」對應的讀取與設定；套用規則見 <see cref="CategoryMapping.Apply"/>。</summary>
public class CategoryMappingService(IDbContextFactory<ExpenseDbContext> dbFactory)
{
    /// <summary>所有沒有大類別的類別與已設定的對應，依金額由大到小。</summary>
    public async Task<CategoryGroups> ListAsync(CancellationToken cancellationToken = default)
    {
        await using var db = await dbFactory.CreateDbContextAsync(cancellationToken);
        var expenses = db.Transactions.Where(t => t.Type == TransactionType.Expense);
        var mappings = await db.CategoryMappings
            .AsNoTracking()
            .ToDictionaryAsync(m => m.Category, m => m.MajorCategory, StringComparer.Ordinal, cancellationToken);
        var totals = await expenses
            .Where(t => t.MajorCategory == null)
            .GroupBy(t => t.Category)
            .Select(g => new { Category = g.Key, Count = g.Count(), Total = g.Sum(t => t.Amount) })
            .ToListAsync(cancellationToken);
        var csvMajors = await expenses
            .Where(t => t.MajorCategory != null)
            .Select(t => t.MajorCategory!)
            .Distinct()
            .ToListAsync(cancellationToken);

        var rows = totals
            .Select(t => new CategoryGroupRow(t.Category, mappings.GetValueOrDefault(t.Category), t.Count, t.Total))
            .Concat(mappings
                .Where(m => totals.All(t => t.Category != m.Key))
                .Select(m => new CategoryGroupRow(m.Key, m.Value, 0, 0)))
            .OrderByDescending(r => r.Total)
            .ThenBy(r => r.Category, StringComparer.Ordinal)
            .ToList();

        return new CategoryGroups(
            rows,
            csvMajors.Union(mappings.Values, StringComparer.Ordinal).Order(StringComparer.Ordinal).ToList());
    }

    /// <summary>設定類別歸入的大類別；<paramref name="majorCategory"/> 空白表示取消設定。名稱頭尾空白會去掉。</summary>
    public async Task SetAsync(string category, string? majorCategory, CancellationToken cancellationToken = default)
    {
        var major = majorCategory?.Trim() ?? string.Empty;
        ArgumentOutOfRangeException.ThrowIfGreaterThan(major.Length, CategoryMapping.MaxNameLength, nameof(majorCategory));

        await using var db = await dbFactory.CreateDbContextAsync(cancellationToken);
        var mapping = await db.CategoryMappings.SingleOrDefaultAsync(m => m.Category == category, cancellationToken);
        if (major.Length == 0)
        {
            if (mapping is not null)
            {
                db.CategoryMappings.Remove(mapping);
            }
        }
        else
        {
            mapping ??= db.CategoryMappings.Add(new CategoryMapping { Category = category }).Entity;
            mapping.MajorCategory = major;
        }
        await db.SaveChangesAsync(cancellationToken);
    }
}
