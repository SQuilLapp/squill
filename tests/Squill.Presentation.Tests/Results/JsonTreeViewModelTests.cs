using System.Diagnostics;
using System.Text;
using Squill.Presentation.Results;
using Xunit;

namespace Squill.Presentation.Tests.Results;

public sealed class JsonTreeViewModelTests
{
    private static async Task<JsonTreeViewModel> Tree(string json, long max = JsonTreeViewModel.DefaultMaxBytes)
    {
        var tree = await JsonTreeViewModel.CreateAsync(json, max);
        Assert.Equal(JsonTreeStatus.Ready, tree.Status);
        return tree;
    }

    private static string Array(int count) => "[" + string.Join(',', Enumerable.Range(0, count)) + "]";

    [Fact]
    public async Task Root_IsExpandedWithItsFirstLevelOnly()
    {
        using var tree = await Tree("""{"a":{"b":[1,2]},"c":"x"}""");
        var root = tree.Root!;
        Assert.Equal("{2}", root.Preview);
        Assert.Equal(2, root.CreatedCount);
        var a = root.Children[0];
        Assert.Equal("$.a", a.Path);
        Assert.Equal(1, a.ChildCount);
        Assert.Equal(0, a.CreatedCount);
        Assert.Empty(a.Children);
        Assert.Equal("\"x\"", root.Children[1].Preview);
    }

    [Fact]
    public async Task Expand_CreatesChildrenOnlyThen()
    {
        using var tree = await Tree("""{"a":{"b":[1,2]}}""");
        var a = tree.Root!.Children[0];
        a.IsExpanded = true;
        var b = Assert.Single(a.Children);
        Assert.Equal("$.a.b", b.Path);
        Assert.Equal(0, b.CreatedCount);
        b.IsExpanded = true;
        Assert.Equal("$.a.b[1]", b.Children[1].Path);
    }

    [Fact]
    public async Task Paging_ShowsFiveHundredAtATimeWithAMoreRow()
    {
        using var tree = await Tree(Array(1_200));
        var root = tree.Root!;
        Assert.Equal(500, root.CreatedCount);
        Assert.Equal(501, root.Children.Count);
        var more = root.Children[^1];
        Assert.True(more.IsMoreRow);
        Assert.Contains("500", more.MoreText, StringComparison.Ordinal);
        more.ShowMore();
        Assert.Equal(1_000, root.CreatedCount);
        Assert.Equal(1_001, root.Children.Count);
        root.Children[^1].ShowMore();
        Assert.Equal(1_200, root.CreatedCount);
        Assert.Equal(1_200, root.Children.Count);
        Assert.False(root.Children[^1].IsMoreRow);
    }

    [Fact]
    public async Task Paging_ObjectKeepsItsOrder()
    {
        var json = "{" + string.Join(',', Enumerable.Range(0, 700).Select(i => $"\"k{i}\":{i}")) + "}";
        using var tree = await Tree(json);
        tree.Root!.Children[^1].ShowMore();
        Assert.Equal("k0", tree.Root.Children[0].Key);
        Assert.Equal("k699", tree.Root.Children[^1].Key);
        Assert.Equal(700, tree.Root.Children.Count);
    }

    [Theory]
    [InlineData("""{"a b":1}""", "$['a b']")]
    [InlineData("""{"it's":1}""", "$['it\\'s']")]
    [InlineData("""{"1a":1}""", "$['1a']")]
    public async Task Path_QuotesUnusualKeys(string json, string path)
    {
        using var tree = await Tree(json);
        Assert.Equal(path, tree.Root!.Children[0].Path);
    }

    [Fact]
    public async Task Preview_CapsLongStrings()
    {
        using var tree = await Tree($"\"{new string('x', 500)}\"");
        Assert.Equal(200 + 3, tree.Root!.Preview.Length);
    }

    [Fact]
    public async Task Search_FindsKeysAndValuesAndRevealsAcrossPages()
    {
        var items = string.Join(',', Enumerable.Range(0, 800).Select(i => $"{{\"id\":{i},\"name\":\"item{i}\"}}"));
        using var tree = await Tree($"{{\"items\":[{items}]}}");
        var byValue = await tree.SearchAsync("ITEM799", TestContext.Current.CancellationToken);
        var hit = Assert.Single(byValue.Hits);
        Assert.Equal("$.items[799].name", hit.Path);
        Assert.False(byValue.IsCapped);

        var node = tree.Reveal(hit)!;
        Assert.Equal("$.items[799].name", node.Path);
        Assert.Same(node, tree.SelectedNode);
        Assert.True(tree.Root!.Children[0].IsExpanded);
        Assert.Equal(800, tree.Root.Children[0].CreatedCount);

        var byKey = await tree.SearchAsync("name", TestContext.Current.CancellationToken);
        Assert.Equal(800, byKey.Hits.Count);
    }

    [Fact]
    public async Task Search_IsCappedAtAThousandHits()
    {
        using var tree = await Tree(Array(3_000));
        var result = await tree.SearchAsync("1", TestContext.Current.CancellationToken);
        Assert.Equal(JsonTreeViewModel.MaxHits, result.Hits.Count);
        Assert.True(result.IsCapped);
    }

    [Fact]
    public async Task TooLarge_BuildsNoTree()
    {
        var tree = await JsonTreeViewModel.CreateAsync(Array(100), 50);
        Assert.Equal(JsonTreeStatus.TooLarge, tree.Status);
        Assert.Null(tree.Root);
        Assert.NotNull(tree.Message);
        Assert.Empty((await tree.SearchAsync("1", TestContext.Current.CancellationToken)).Hits);
    }

    [Fact]
    public async Task Invalid_FallsBackToText()
    {
        var tree = await JsonTreeViewModel.CreateAsync("{\"a\":");
        Assert.Equal(JsonTreeStatus.Invalid, tree.Status);
        Assert.Null(tree.Root);
    }

    [Fact]
    public async Task CopyCommands_RaiseTheTextToCopy()
    {
        using var tree = await Tree("""{"a":{"b":"hi"}}""");
        var copied = new List<string>();
        tree.CopyRequested += (_, text) => copied.Add(text);
        tree.CopyValueCommand.Execute(null);
        Assert.Empty(copied);

        var b = tree.Reveal((await tree.SearchAsync("hi", TestContext.Current.CancellationToken)).Hits[0])!;
        Assert.Equal("$.a.b", b.Path);
        tree.CopyValueCommand.Execute(null);
        tree.CopyPathCommand.Execute(null);
        tree.SelectedNode = tree.Root!.Children[0];
        tree.CopySubtreeCommand.Execute(null);
        Assert.Equal(["hi", "$.a.b", """{"b":"hi"}"""], copied);
    }

    [Fact]
    public async Task LargeGeoJson_FirstLevelIsReadyQuicklyOffTheCallingThread()
    {
        var sb = new StringBuilder("{\"type\":\"FeatureCollection\",\"features\":[");
        for (var i = 0; sb.Length < 20_000_000; i++)
        {
            if (i > 0)
                sb.Append(',');
            sb.Append("{\"type\":\"Feature\",\"properties\":{\"id\":").Append(i)
                .Append("},\"geometry\":{\"type\":\"Polygon\",\"coordinates\":[[[1.5,2.5],[3.5,4.5],[5.5,6.5],[7.5,8.5],[1.5,2.5]]]}}");
        }

        sb.Append("]}");
        var json = sb.ToString();
        var watch = Stopwatch.StartNew();
        var pending = JsonTreeViewModel.CreateAsync(json);
        var returned = watch.ElapsedMilliseconds;
        using var tree = await pending;
        watch.Stop();
        Assert.Equal(2, tree.Root!.CreatedCount);
        var features = tree.Root.Children[1];
        features.IsExpanded = true;
        Assert.Equal(500, features.CreatedCount);
        Assert.True(returned < 50, $"CreateAsync blocked the caller for {returned} ms");
        Assert.True(watch.ElapsedMilliseconds < 1_000, $"first level ready after {watch.ElapsedMilliseconds} ms");
    }
}
