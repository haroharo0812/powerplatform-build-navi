using PpNavi.Core.Generation;

namespace PpNavi.Tests;

public class ConditionTests
{
    private static readonly Dictionary<string, string> Choices = new(StringComparer.OrdinalIgnoreCase)
    {
        ["storage"] = "sharepoint",
        ["notify"] = "teams",
        ["license"] = "m365",
    };

    private static readonly HashSet<string> Features = new(StringComparer.OrdinalIgnoreCase) { "CANVAS_APP", "COMMON" };

    [Theory]
    [InlineData(null, true)]
    [InlineData("", true)]
    [InlineData("storage=sharepoint", true)]
    [InlineData("storage=dataverse", false)]
    [InlineData("notify=mail,teams", true)]
    [InlineData("notify=mail,both", false)]
    [InlineData("license!=m365", false)]
    [InlineData("license!=premium,unknown", true)]
    [InlineData("storage=sharepoint;notify=teams", true)]
    [InlineData("storage=sharepoint;notify=mail", false)]
    [InlineData("feature=CANVAS_APP", true)]
    [InlineData("feature=cloud_flow", false)]
    [InlineData("feature=CLOUD_FLOW,canvas_app", true)]
    [InlineData("feature!=CLOUD_FLOW", true)]
    [InlineData("STORAGE=SharePoint", true)]
    [InlineData("device=mobile", false)]
    [InlineData("device!=mobile", true)]
    public void 条件を評価できる(string? expression, bool expected)
    {
        Assert.Equal(expected, Condition.Parse(expression).Evaluate(Choices, Features));
    }

    [Theory]
    [InlineData("storage")]
    [InlineData("=sharepoint")]
    [InlineData("storage=")]
    [InlineData("storage=,")]
    public void 書式違いは例外(string expression)
    {
        Assert.Throws<FormatException>(() => Condition.Parse(expression));
    }

    [Fact]
    public void 空白と余分な区切りは無視する()
    {
        var condition = Condition.Parse(" storage = sharepoint , excel ;; notify=teams ");
        Assert.Equal(2, condition.Clauses.Count);
        Assert.Equal(["sharepoint", "excel"], condition.Clauses[0].Values);
        Assert.True(condition.Evaluate(Choices, Features));
    }

    [Fact]
    public void マスタとの照合で未知の値を見つける()
    {
        var master = SmallMaster.Load();
        var problems = Condition.Parse("storage=list,nas;feature=APP,GHOST;color=red").Validate(master).ToList();
        Assert.Contains(problems, p => p.Contains("storage=nas"));
        Assert.Contains(problems, p => p.Contains("GHOST"));
        Assert.Contains(problems, p => p.Contains("color"));
        Assert.Equal(3, problems.Count);
    }
}
