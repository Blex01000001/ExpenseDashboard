using ExpenseDashboard.Domain.Rules;

namespace ExpenseDashboard.Tests.Rules;

public class CategoryMappingTests
{
    [Fact]
    public void Fills_only_transactions_without_a_major_category()
    {
        var game = TestTransactions.Create(category: "遊戲", majorCategory: null);
        var gameWithMajor = TestTransactions.Create(category: "遊戲", majorCategory: "Fun");
        var other = TestTransactions.Create(category: "書籍", majorCategory: null);

        CategoryMapping.Apply([game, gameWithMajor, other], [Map("遊戲", "娛樂")]);

        Assert.Equal("娛樂", game.MajorCategory);
        Assert.Equal("Fun", gameWithMajor.MajorCategory);
        Assert.Null(other.MajorCategory);
    }

    [Fact]
    public void A_category_that_others_are_grouped_into_joins_that_group()
    {
        var gym = TestTransactions.Create(category: "健身", majorCategory: null);
        var sport = TestTransactions.Create(category: "運動", majorCategory: null);

        CategoryMapping.Apply([gym, sport], [Map("健身", "運動")]);

        Assert.Equal("運動", gym.MajorCategory);
        Assert.Equal("運動", sport.MajorCategory);
    }

    [Fact]
    public void Mappings_are_not_chained()
    {
        var a = TestTransactions.Create(category: "A", majorCategory: null);
        var b = TestTransactions.Create(category: "B", majorCategory: null);

        CategoryMapping.Apply([a, b], [Map("A", "B"), Map("B", "C")]);

        Assert.Equal("B", a.MajorCategory);
        Assert.Equal("C", b.MajorCategory);
    }

    private static CategoryMapping Map(string category, string major) => new() { Category = category, MajorCategory = major };
}
