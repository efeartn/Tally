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
}
