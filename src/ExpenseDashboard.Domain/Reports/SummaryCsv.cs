using System.Globalization;
using System.Text;
using ExpenseDashboard.Domain.Transactions;

namespace ExpenseDashboard.Domain.Reports;

/// <summary>
/// 匯出用的年度彙總表：每列一個大類別（年度金額由大到小），每欄一個月份，最後一欄與最後一列是合計。
/// 月份範圍同儀表板月卡片（該年第一個到最後一個有支出的月份）；只有彙總數字，不含單筆明細。
/// </summary>
public static class SummaryCsv
{
    /// <summary>
    /// 產生 CSV 文字（CRLF 換行）；該年沒有支出時回傳 null。
    /// 呼叫端負責先篩好貨幣，寫檔時要加 BOM，Excel 才會用 UTF-8 開啟。
    /// </summary>
    public static string? Build(IEnumerable<Transaction> transactions, int year, string currency)
    {
        var expenses = transactions.Where(t => t.Type == TransactionType.Expense && t.Date.Year == year).ToList();
        if (expenses.Count == 0)
        {
            return null;
        }

        var first = expenses.Min(t => t.Date.Month);
        var months = Enumerable.Range(first, expenses.Max(t => t.Date.Month) - first + 1).ToList();
        var csv = new StringBuilder();

        // 月份寫「1月」而不是「2026/01」：Excel 會把後者自動轉成日期。
        AppendRow(csv, [$"{year} 年大類別（{currency}）", .. months.Select(m => $"{m}月"), "合計"]);
        var majors = expenses
            .GroupBy(DashboardCalculator.MajorCategoryName, StringComparer.Ordinal)
            .OrderByDescending(g => g.Sum(t => t.Amount))
            .ThenBy(g => g.Key, StringComparer.Ordinal);
        foreach (var major in majors)
        {
            AppendAmounts(csv, major.Key, major.ToList(), months);
        }
        AppendAmounts(csv, "合計", expenses, months);
        return csv.ToString();
    }

    private static void AppendAmounts(StringBuilder csv, string name, IReadOnlyCollection<Transaction> expenses, IEnumerable<int> months)
    {
        var amounts = months.Select(m => expenses.Where(t => t.Date.Month == m).Sum(t => t.Amount)).ToList();
        AppendRow(csv, [Text(name), .. amounts.Append(amounts.Sum()).Select(a => a.ToString("0.##", CultureInfo.InvariantCulture))]);
    }

    /// <summary>名稱以 = + - @ 開頭時，試算表會當成公式執行；前面加單引號讓它維持文字。</summary>
    private static string Text(string value) => value.Length > 0 && "=+-@\t\r".Contains(value[0]) ? "'" + value : value;

    private static void AppendRow(StringBuilder csv, IEnumerable<string> fields) =>
        csv.AppendJoin(',', fields.Select(Quote)).Append("\r\n");

    private static string Quote(string field) =>
        field.IndexOfAny([',', '"', '\r', '\n']) >= 0 ? $"\"{field.Replace("\"", "\"\"")}\"" : field;
}
