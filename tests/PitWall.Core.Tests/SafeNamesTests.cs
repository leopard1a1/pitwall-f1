using PitWall.Storage;

namespace PitWall.Core.Tests;

public sealed class SafeNamesTests
{
    [Theory]
    [InlineData("CON", "_CON")]
    [InlineData("nul", "_nul")]
    [InlineData("COM1", "_COM1")]
    [InlineData("LPT9.txt", "_LPT9.txt")]
    [InlineData("CON .txt", "_CON .txt")]
    public void Windows_reserved_device_names_are_made_ordinary(string input, string expected)
    {
        Assert.Equal(expected, SafeNames.SanitizeSegment(input));
    }

    [Fact]
    public void Forbidden_characters_dots_and_spaces_are_removed_safely()
    {
        var value = SafeNames.SanitizeSegment("  巴林:正赛*?. ..  ");

        Assert.Equal("巴林_正赛__", value);
        Assert.DoesNotContain(':', value);
        Assert.False(value.EndsWith('.') || value.EndsWith(' '));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("...")]
    public void Empty_names_have_a_stable_fallback(string? input)
    {
        Assert.Equal("未命名", SafeNames.SanitizeSegment(input));
    }

    [Fact]
    public void Long_names_are_shortened_with_stable_hash_and_remain_unique_for_different_inputs()
    {
        var first = SafeNames.SanitizeSegment(new string('赛', 200) + "A");
        var second = SafeNames.SanitizeSegment(new string('赛', 200) + "B");

        Assert.True(first.Length <= 80);
        Assert.True(second.Length <= 80);
        Assert.NotEqual(first, second);
        Assert.Equal(first, SafeNames.SanitizeSegment(new string('赛', 200) + "A"));
    }

    [Fact]
    public void Duplicate_names_get_case_insensitive_suffixes()
    {
        var result = SafeNames.EnsureUniqueDirectoryName("Melbourne", ["MELBOURNE", "Melbourne_2"]);

        Assert.Equal("Melbourne_3", result);
    }

    [Theory]
    [InlineData("..")]
    [InlineData("../outside")]
    [InlineData("a/b")]
    [InlineData("a\\b")]
    [InlineData("C:\\absolute")]
    [InlineData("")]
    public void Path_segments_cannot_escape_root_or_be_nested(string segment)
    {
        using var temp = new TempDirectory();

        Assert.ThrowsAny<ArgumentException>(() => SafeNames.ResolveUnderRoot(temp.Path, segment));
    }

    [Fact]
    public void Resolving_safe_segments_stays_under_root()
    {
        using var temp = new TempDirectory();

        var path = SafeNames.ResolveUnderRoot(temp.Path, "比赛记录", "F1 25", "正赛");

        Assert.StartsWith(temp.Path, path, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void Unique_directory_creation_does_not_overwrite_an_existing_directory()
    {
        using var temp = new TempDirectory();
        var first = SafeNames.CreateUniqueDirectory(temp.Path, "正赛");
        File.WriteAllText(Path.Combine(first, "marker.txt"), "keep");

        var second = SafeNames.CreateUniqueDirectory(temp.Path, "正赛");

        Assert.Equal("正赛_2", Path.GetFileName(second));
        Assert.True(File.Exists(Path.Combine(first, "marker.txt")));
    }
}

