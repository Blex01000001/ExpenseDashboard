using Bunit;
using CategoriesPage = ExpenseDashboard.Web.Components.Pages.Categories;

namespace ExpenseDashboard.Tests.Components;

public class CategoriesPageTests : ComponentTestContext
{
    [Fact]
    public async Task A_category_can_be_grouped_and_ungrouped()
    {
        await SeedAsync(
            Expense(new DateOnly(2026, 10, 1), 300m, "遊戲", null),
            Expense(new DateOnly(2026, 10, 2), 100m));
        var cut = Render<CategoriesPage>();
        cut.WaitForAssertion(() => Assert.Single(cut.FindAll(".category-row")));
        Assert.Contains("遊戲", cut.Find(".category-row").TextContent);
        Assert.Equal(["Diet"], cut.FindAll("datalist option").Select(o => o.GetAttribute("value")));

        cut.Find(".category-row input").Change(" 娛樂 ");
        cut.WaitForAssertion(() => Assert.Equal("已儲存：「遊戲」歸入「娛樂」。", cut.Find(".save-status").TextContent));
        Assert.Equal("娛樂", cut.Find(".category-row input").GetAttribute("value"));
        Assert.Contains("娛樂", cut.FindAll("datalist option").Select(o => o.GetAttribute("value")));

        cut.Find(".category-row input").Change("");
        cut.WaitForAssertion(() => Assert.Contains("自己當大類別", cut.Find(".save-status").TextContent));
        using var db = Database.CreateDbContext();
        Assert.Empty(db.CategoryMappings);
    }

    [Fact]
    public async Task Nothing_to_group_is_explained()
    {
        await SeedAsync(Expense(new DateOnly(2026, 10, 2), 100m));

        var cut = Render<CategoriesPage>();

        cut.WaitForAssertion(() => Assert.Contains("目前沒有需要歸組的類別", cut.Markup));
    }
}
