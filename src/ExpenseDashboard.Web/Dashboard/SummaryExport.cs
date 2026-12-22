using System.Text;

namespace ExpenseDashboard.Web.Dashboard;

/// <summary>
/// 下載年度彙總 CSV：<c>/export/summary.csv?year=2026&amp;currency=TWD</c>（儀表板的「匯出 CSV」連結）。
/// 用一般 HTTP 端點而不是 JS interop：瀏覽器直接下載，不必把檔案內容經過 SignalR 傳送。
/// </summary>
public static class SummaryExport
{
    public const string Path = "/export/summary.csv";

    public static string Href(DashboardFilter filter) =>
        $"{Path.TrimStart('/')}?year={filter.Year}&currency={Uri.EscapeDataString(filter.Currency)}";

    public static async Task<IResult> GetAsync(
        int year, string currency, DashboardService dashboard, CancellationToken cancellationToken)
    {
        var csv = await dashboard.LoadSummaryCsvAsync(new DashboardFilter(year, currency), cancellationToken);
        if (csv is null)
        {
            return Results.NotFound();
        }

        // Excel 要有 BOM 才會用 UTF-8 開啟，否則中文變亂碼。
        byte[] content = [.. Encoding.UTF8.Preamble, .. Encoding.UTF8.GetBytes(csv)];
        return Results.File(content, "text/csv; charset=utf-8", $"expense-summary-{year}-{currency}.csv");
    }
}
