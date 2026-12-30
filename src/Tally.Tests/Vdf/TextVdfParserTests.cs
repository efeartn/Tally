using Tally.Core.Vdf;
using Xunit;

namespace Tally.Tests.Vdf;

public sealed class TextVdfParserTests
{
    [Fact]
    public void Parse_ModernLibraryFoldersAndComments_ParsesNestedSections()
    {
        const string vdf = """
            // Steam library descriptor
            "libraryfolders"
            {
                "0"
                {
                    "path"      "C:\\Program Files (x86)\\Steam"
                    "apps"
                    {
                        "440"   "123456"
                    }
                }
                "1"
                {
                    "path"      "D:\\SteamLibrary"
                }
            }
            """;

        var root = TextVdfParser.Parse(vdf);
        var folders = root["libraryfolders"];
        Assert.NotNull(folders);
        Assert.Equal(@"C:\Program Files (x86)\Steam", folders!["0"]!["path"]!.Value);
        Assert.Equal("123456", folders["0"]!["apps"]!["440"]!.Value);
        Assert.Equal(@"D:\SteamLibrary", folders["1"]!["path"]!.Value);
    }

    [Fact]
    public void Parse_EscapedQuotesAndMultilineValues_ParsesCleanly()
    {
        const string vdf = "\"UserLocalConfigStore\"\n{\n\t\"Note\"\t\"Line1\nLine2 with \\\"quotes\\\"\"\n}";
        var root = TextVdfParser.Parse(vdf);
        string? note = root["UserLocalConfigStore"]?["Note"]?.Value;
        Assert.Equal("Line1\nLine2 with \"quotes\"", note);
    }

    [Fact]
    public void Parse_UnclosedBraceOrQuote_ThrowsFormatException()
    {
        Assert.Throws<FormatException>(() => TextVdfParser.Parse("\"Root\"\n{\n\t\"k\" \"v\""));
        Assert.Throws<FormatException>(() => TextVdfParser.Parse("\"Root\"\n{\n\t\"k\" \"unterminated\n}"));
        Assert.Throws<FormatException>(() => TextVdfParser.Parse("\"Root\" { } }"));
    }

    [Fact]
    public void Parse_MixedUnescapedAndEscapedQuotedStrings_TracksLineAndColumn()
    {
        const string vdf = "\"Root\"\n{\n\t\"plain\" \"simple value\"\n\t\"esc\" \"a\\nb\\tc\\r\\\\d\\x\\\"e\\\"\"\n\t\"multi\" \"line1\nline2\"\n}";
        var root = TextVdfParser.Parse(vdf)["Root"]!;
        Assert.Equal("simple value", root["plain"]!.Value);
        Assert.Equal("a\nb\tc\r\\d\\x\"e\"", root["esc"]!.Value);
        Assert.Equal("line1\nline2", root["multi"]!.Value);

        var ex = Assert.Throws<FormatException>(() => TextVdfParser.Parse("\"Root\"\n{\n\t\"k\" \"v1\nv2\" } }"));
        Assert.Contains("line 4", ex.Message);
    }

    [Fact]
    public void Parse_EscapedStringAtStartOfLargeDocument_ParsesCleanly()
    {
        string escaped = "\"line\\nwith\\t\\\"escapes\\\"\\\\path\"";
        string padding = string.Concat(Enumerable.Repeat("\t\"k\" \"value\"\n", 2000));
        string vdf = "\"Root\"\n{\n\t\"first\" " + escaped + "\n" + padding + "}";
        var root = TextVdfParser.Parse(vdf)["Root"]!;
        Assert.Equal("line\nwith\t\"escapes\"\\path", root["first"]!.Value);
        Assert.Equal(2001, root.Children.Count);
    }
}
