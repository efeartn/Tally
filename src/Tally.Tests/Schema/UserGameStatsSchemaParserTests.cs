using System.Text;
using Tally.Core.Models;
using Tally.Core.Schema;
using Tally.Core.Vdf;
using Xunit;

namespace Tally.Tests.Schema;

public sealed class UserGameStatsSchemaParserTests
{
    [Fact]
    public void Parse_ModernAndLegacySchemaFormats_ExtractsAchievementsStatsAndLocalization()
    {
        byte[] binary = BuildSampleSchema();
        var vdf = BinaryVdfParser.Parse(binary);

        var parsedDe = UserGameStatsSchemaParser.Parse(vdf, 440, "german");
        Assert.Equal("Sample Game", parsedDe.GameName);
        Assert.Equal(2, parsedDe.Achievements.Count);

        var firstAch = parsedDe.Achievements[0];
        Assert.Equal("ACH_WIN", firstAch.Id);
        Assert.Equal("Gewinner", firstAch.DisplayName);
        Assert.Equal("Gewinne ein Match", firstAch.Description);
        Assert.False(firstAch.IsHidden);
        Assert.False(firstAch.IsProtected);
        Assert.Equal("win.jpg", firstAch.IconUnlocked);
        Assert.Equal("win_gray.jpg", firstAch.IconLocked);

        var hiddenAch = parsedDe.Achievements[1];
        Assert.Equal("ACH_SECRET", hiddenAch.Id);
        // Missing german entry falls back to english, ignoring "token"
        Assert.Equal("Secret Finder", hiddenAch.DisplayName);
        Assert.Equal("Find the hidden room", hiddenAch.Description);
        Assert.True(hiddenAch.IsHidden);
        Assert.True(hiddenAch.IsProtected);
        // Empty icon_gray falls back to icon
        Assert.Equal("secret.jpg", hiddenAch.IconLocked);

        Assert.Equal(2, parsedDe.Stats.Count);
        var killsStat = parsedDe.Stats[0];
        Assert.Equal("kills", killsStat.Id);
        Assert.Equal(StatKind.Integer, killsStat.Kind);
        Assert.Equal(0, killsStat.MinValue);
        Assert.Equal(4294967295d, killsStat.MaxChange);
        Assert.Equal(10000, killsStat.MaxValue);
        Assert.True(killsStat.IncrementOnly);
        Assert.False(killsStat.IsProtected);

        var avgStat = parsedDe.Stats[1];
        Assert.Equal("accuracy", avgStat.Id);
        Assert.Equal(StatKind.AverageRate, avgStat.Kind);
        Assert.True(avgStat.SetByTrustedGameServer);
        Assert.True(avgStat.IsProtected);
    }

    private static byte[] BuildSampleSchema()
    {
        using var ms = new MemoryStream();
        using var bw = new BinaryWriter(ms, Encoding.UTF8, leaveOpen: true);

        StartMap(bw, "440");
        WriteStr(bw, "gamename", "Sample Game");
        StartMap(bw, "stats");

        // Stat 1: modern string type ACHIEVEMENTS with two "bits" blocks
        StartMap(bw, "1");
        WriteStr(bw, "type", "ACHIEVEMENTS");
        StartMap(bw, "bits");
        StartMap(bw, "0");
        WriteStr(bw, "name", "ACH_WIN");
        StartMap(bw, "display");
        StartMap(bw, "name");
        WriteStr(bw, "token", "TOK_1");
        WriteStr(bw, "english", "Winner");
        WriteStr(bw, "german", "Gewinner");
        EndMap(bw);
        StartMap(bw, "desc");
        WriteStr(bw, "english", "Win a match");
        WriteStr(bw, "german", "Gewinne ein Match");
        EndMap(bw);
        WriteInt(bw, "hidden", 0);
        WriteStr(bw, "icon", "win.jpg");
        WriteStr(bw, "icon_gray", "win_gray.jpg");
        EndMap(bw); // display
        EndMap(bw); // 0
        EndMap(bw); // bits

        StartMap(bw, "bits");
        StartMap(bw, "1");
        WriteStr(bw, "name", "ACH_SECRET");
        WriteInt(bw, "permission", 2);
        StartMap(bw, "display");
        StartMap(bw, "name");
        WriteStr(bw, "token", "TOK_2");
        WriteStr(bw, "english", "Secret Finder");
        EndMap(bw);
        StartMap(bw, "desc");
        WriteStr(bw, "english", "Find the hidden room");
        EndMap(bw);
        WriteStr(bw, "hidden", "1");
        WriteStr(bw, "icon", "secret.jpg");
        EndMap(bw); // display
        EndMap(bw); // 1
        EndMap(bw); // bits
        EndMap(bw); // 1

        // Stat 2: legacy type_int = 1 (Integer) with uint32 string maxchange
        StartMap(bw, "2");
        WriteInt(bw, "type_int", 1);
        WriteStr(bw, "name", "kills");
        WriteInt(bw, "min", 0);
        WriteInt(bw, "max", 10000);
        WriteStr(bw, "maxchange", "4294967295");
        WriteInt(bw, "incrementonly", 1);
        StartMap(bw, "display");
        WriteStr(bw, "name", "Total Kills");
        EndMap(bw);
        EndMap(bw);

        // Stat 3: AverageRate protected by trusted game server
        StartMap(bw, "3");
        WriteStr(bw, "type", "AVGRATE");
        WriteStr(bw, "name", "accuracy");
        WriteFloat(bw, "min", 0f);
        WriteFloat(bw, "max", 100f);
        WriteInt(bw, "bSetByTrustedGS", 1);
        StartMap(bw, "display");
        WriteStr(bw, "name", "Accuracy");
        EndMap(bw);
        EndMap(bw);

        EndMap(bw); // stats
        EndMap(bw); // 440
        EndMap(bw); // root
        bw.Flush();
        return ms.ToArray();
    }

    private static void StartMap(BinaryWriter bw, string name)
    {
        bw.Write((byte)BinaryVdfType.None);
        WriteCString(bw, name);
    }

    private static void EndMap(BinaryWriter bw) => bw.Write((byte)BinaryVdfType.End);

    private static void WriteStr(BinaryWriter bw, string name, string value)
    {
        bw.Write((byte)BinaryVdfType.String);
        WriteCString(bw, name);
        WriteCString(bw, value);
    }

    private static void WriteInt(BinaryWriter bw, string name, int value)
    {
        bw.Write((byte)BinaryVdfType.Int32);
        WriteCString(bw, name);
        bw.Write(value);
    }

    private static void WriteFloat(BinaryWriter bw, string name, float value)
    {
        bw.Write((byte)BinaryVdfType.Float32);
        WriteCString(bw, name);
        bw.Write(value);
    }

    private static void WriteCString(BinaryWriter bw, string value)
    {
        bw.Write(Encoding.UTF8.GetBytes(value));
        bw.Write((byte)0);
    }
}
