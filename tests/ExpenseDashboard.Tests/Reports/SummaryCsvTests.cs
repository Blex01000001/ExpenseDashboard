using ExpenseDashboard.Domain.Import;
using ExpenseDashboard.Domain.Reports;
using ExpenseDashboard.Domain.Transactions;

namespace ExpenseDashboard.Tests.Reports;

public class SummaryCsvTests
{
    [Fact]
    public void Lists_major_categories_by_month_with_totals()
    {
        var csv = SummaryCsv.Build(
            [
                New(100.5m, 2, "Diet"),
                New(1000m, 4, "Diet"),
                New(2000m, 4, null, "房租"),
                New(9999m, 5, "Diet", type: TransactionType.Income),
                TestTransactions.Create(1m, new DateOnly(2024, 1, 1)),
            ],
            2025,
            "TWD");

        // 中間沒有支出的月份也列出，讓欄位連續。
        Assert.Equal(
            "2025 年大類別（TWD）,2月,3月,4月,合計\r\n"
            + "房租,0,0,2000,2000\r\n"
            + "Diet,100.5,0,1000,1100.5\r\n"
            + "合計,100.5,0,3000,3100.5\r\n",
            csv);
    }

    [Theory]
    [InlineData("吃,喝", "吃,喝")]
    [InlineData("「\"引號\"」", "「\"引號\"」")]
    [InlineData("=1+1", "'=1+1")]   // 不可被試算表當成公式
    [InlineData("@SUM", "'@SUM")]
    public void Names_survive_csv_and_cannot_become_formulas(string name, string expected)
    {
        var csv = SummaryCsv.Build([New(1m, 1, name)], 2025, "TWD")!;

        Assert.Equal(expected, CsvReader.Read(new StringReader(csv)).ElementAt(1).Fields[0]);
    }

    [Fact]
    public void A_year_without_expenses_has_no_table()
    {
        Assert.Null(SummaryCsv.Build([New(1m, 1, "Diet", type: TransactionType.Income)], 2025, "TWD"));
    }

    private static Transaction New(
        decimal amount, int month, string? major, string category = "午餐", TransactionType type = TransactionType.Expense) =>
        TestTransactions.Create(amount, new DateOnly(2025, month, 3), category, major, type: type);
}
