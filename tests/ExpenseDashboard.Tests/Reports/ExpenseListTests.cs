using ExpenseDashboard.Domain.Reports;

namespace ExpenseDashboard.Tests.Reports;

public class ExpenseListTests
{
    private static readonly ExpenseRow[] Rows =
    [
        Row(5, 100m, "Diet", "午餐", "b"),
        Row(3, 300m, "Diet", "晚餐"),
        Row(5, 200m, "交通", "交通"),
        Row(1, 100m, "Diet", "晚餐", "a"),
        Row(5, 100m, "Diet", "午餐", "a"),
    ];

    [Fact]
    public void Date_descending_puts_the_largest_amount_first_within_a_day()
    {
        var result = ExpenseList.Apply(Rows, ExpenseSort.DateDescending, ExpenseFilter.All);

        Assert.Equal([5, 5, 5, 3, 1], result.Select(r => r.Date.Day));
        Assert.Equal([200m, 100m, 100m], result.Take(3).Select(r => r.Amount));
        // 同日同額：依類別、備註，順序固定。
        Assert.Equal(["a", "b"], result.Skip(1).Take(2).Select(r => r.Note));
    }

    [Fact]
    public void Date_ascending_starts_from_the_first_day()
    {
        var result = ExpenseList.Apply(Rows, ExpenseSort.DateAscending, ExpenseFilter.All);

        Assert.Equal([1, 3, 5, 5, 5], result.Select(r => r.Date.Day));
        Assert.Equal(200m, result[2].Amount);
    }

    [Fact]
    public void Amount_sorts_break_ties_by_newest_date()
    {
        var descending = ExpenseList.Apply(Rows, ExpenseSort.AmountDescending, ExpenseFilter.All);
        Assert.Equal([300m, 200m, 100m, 100m, 100m], descending.Select(r => r.Amount));
        Assert.Equal([5, 5, 1], descending.Skip(2).Select(r => r.Date.Day));

        var ascending = ExpenseList.Apply(Rows, ExpenseSort.AmountAscending, ExpenseFilter.All);
        Assert.Equal([100m, 100m, 100m, 200m, 300m], ascending.Select(r => r.Amount));
        Assert.Equal([5, 5, 1], ascending.Take(3).Select(r => r.Date.Day));
    }

    [Fact]
    public void Filters_by_major_category_or_by_a_category_within_it()
    {
        var rows = Rows.Append(Row(2, 50m, "娛樂", "晚餐")).ToList();

        var diet = ExpenseList.Apply(rows, ExpenseSort.DateDescending, new ExpenseFilter("Diet", null));
        Assert.Equal(4, diet.Count);
        Assert.All(diet, r => Assert.Equal("Diet", r.MajorCategory));

        // 同名類別在不同大類別底下不會混在一起。
        var dinner = ExpenseList.Apply(rows, ExpenseSort.DateDescending, new ExpenseFilter("Diet", "晚餐"));
        Assert.Equal([300m, 100m], dinner.Select(r => r.Amount));

        Assert.Empty(ExpenseList.Apply(rows, ExpenseSort.DateDescending, new ExpenseFilter("不存在", null)));
    }

    [Fact]
    public void Filters_by_date()
    {
        var result = ExpenseList.Apply(Rows, ExpenseSort.DateDescending, ExpenseFilter.All with { Date = new DateOnly(2025, 3, 5) });

        Assert.Equal([200m, 100m, 100m], result.Select(r => r.Amount));
    }

    [Theory]
    [InlineData("coffee", new[] { 1, 2 })]   // 備註，不分大小寫
    [InlineData("  coffee ", new[] { 1, 2 })]
    [InlineData("晚", new[] { 2, 3 })]        // 備註或類別
    [InlineData("沒有這個", new int[0])]
    [InlineData("  ", new[] { 1, 2, 3 })]
    [InlineData(null, new[] { 1, 2, 3 })]
    public void Filters_by_keyword_in_note_or_category(string? keyword, int[] expectedDays)
    {
        ExpenseRow[] rows =
        [
            Row(1, 10m, "Diet", "午餐", "Coffee 與三明治"),
            Row(2, 10m, "Diet", "午餐", "晚點喝的 COFFEE"),
            Row(3, 10m, "Diet", "晚餐"),
        ];

        var result = ExpenseList.Apply(rows, ExpenseSort.DateAscending, ExpenseFilter.All with { Keyword = keyword });

        Assert.Equal(expectedDays, result.Select(r => r.Date.Day));
    }

    [Theory]
    [InlineData(null, null, new[] { 1, 2, 3 })]
    [InlineData(2, null, new[] { 2, 3 })]
    [InlineData(null, 2, new[] { 1, 2 })]
    [InlineData(2, 2, new[] { 2 })]
    [InlineData(3, 1, new int[0])]
    public void Filters_by_period_including_both_ends(int? from, int? to, int[] expectedDays)
    {
        var filter = ExpenseFilter.All with
        {
            From = from is { } f ? new DateOnly(2025, 3, f) : null,
            To = to is { } t ? new DateOnly(2025, 3, t) : null,
        };

        var result = ExpenseList.Apply([Row(1, 1m, "A", "a"), Row(2, 1m, "A", "a"), Row(3, 1m, "A", "a")], ExpenseSort.DateAscending, filter);

        Assert.Equal(expectedDays, result.Select(r => r.Date.Day));
    }

    [Fact]
    public void Filters_by_account()
    {
        ExpenseRow[] rows = [Row(1, 1m, "A", "a") with { Account = "現金" }, Row(2, 1m, "A", "a") with { Account = "信用卡" }];

        var row = Assert.Single(ExpenseList.Apply(rows, ExpenseSort.DateAscending, ExpenseFilter.All with { Account = "信用卡" }));

        Assert.Equal(2, row.Date.Day);
    }

    [Fact]
    public void Category_groups_are_ordered_by_amount()
    {
        var groups = ExpenseList.CategoryGroups([Row(1, 10m, "A", "a1"), Row(1, 20m, "A", "a2"), Row(1, 100m, "B", "b")]);

        Assert.Equal(["B:b", "A:a2,a1"], groups.Select(g => $"{g.Name}:{string.Join(",", g.Categories)}"));
    }

    [Fact]
    public void All_conditions_must_match()
    {
        var filter = new ExpenseFilter("Diet", "午餐") { Date = new DateOnly(2025, 3, 5), Keyword = "A" };

        var row = Assert.Single(ExpenseList.Apply(Rows, ExpenseSort.DateDescending, filter));
        Assert.Equal("a", row.Note);
    }

    private static ExpenseRow Row(int day, decimal amount, string major, string category, string? note = null) =>
        new(new DateOnly(2025, 3, day), major, category, note, amount);
}
