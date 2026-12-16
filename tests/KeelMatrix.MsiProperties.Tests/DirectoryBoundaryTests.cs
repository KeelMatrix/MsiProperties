using Version = OpenMcdf.Version;

namespace KeelMatrix.MsiProperties.Tests;

public sealed class DirectoryBoundaryTests
{
    [Theory]
    [InlineData(Version.V3, false, "present")]
    [InlineData(Version.V3, true, "present")]
    [InlineData(Version.V3, true, "empty-stream")]
    [InlineData(Version.V3, true, "no-data")]
    [InlineData(Version.V3, true, "no-table")]
    [InlineData(Version.V4, false, "present")]
    [InlineData(Version.V4, true, "present")]
    [InlineData(Version.V4, true, "empty-stream")]
    [InlineData(Version.V4, true, "no-data")]
    [InlineData(Version.V4, true, "no-table")]
    public void ReadsMetadataWhenLookupReachesTheLastDirectorySector(
        Version version, bool finalSlot, string layout)
    {
        byte[] bytes = WriteFixture(version, finalSlot, layout);
        byte[] original = bytes.ToArray();
        long entryEnd = finalSlot ? bytes.Length : bytes.Length - 128;
        var seeks = new List<long>();
        using var input = new ObservedStream(bytes) { AfterSeek = seeks.Add };
        var result = MsiPropertyReader.Read(input);

        Assert.Equal(layout == "no-table" ? MsiReadStatus.MissingPropertyTable : MsiReadStatus.Success, result.Status);
        Assert.Equal(layout == "no-table" ? MsiDiagnosticCode.TableAbsent : MsiDiagnosticCode.None, result.DiagnosticCode);
        if (layout == "present")
            Assert.Equal(new KeyValuePair<string, string>("ProductName", "  Example [Untouched]\t "), Assert.Single(result.Properties));
        else
            Assert.Empty(result.Properties);

        if (version == Version.V3)
            Assert.Contains(entryEnd, seeks);
        else
            Assert.Contains((entryEnd - 8, 8), input.Reads);
        Assert.True(input.Open);
        Assert.Equal(original, bytes);
    }

    [Fact]
    public void ObservesCancellationDuringASeekToTheEndOfTheDirectory()
    {
        byte[] bytes = WriteFixture(Version.V3, finalSlot: true, "present");
        byte[] original = bytes.ToArray();
        using var source = new CancellationTokenSource();
        using var input = new ObservedStream(bytes)
        {
            AfterSeek = destination =>
            {
                if (destination == bytes.Length)
                    source.Cancel();
            },
        };

        var error = Assert.Throws<OperationCanceledException>(() => MsiPropertyReader.Read(input, cancellationToken: source.Token));
        Assert.Equal(source.Token, error.CancellationToken);
        Assert.True(input.Open);
        Assert.Equal(original, bytes);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void PreservesCallerIoFailureDuringASeekToTheEndOfTheDirectory(bool alsoCancel)
    {
        byte[] bytes = WriteFixture(Version.V3, finalSlot: true, "present");
        byte[] original = bytes.ToArray();
        var fault = new EndOfStreamException("Caller seek failed");
        using var source = new CancellationTokenSource();
        using var input = new ObservedStream(bytes)
        {
            AfterSeek = destination =>
            {
                if (destination != bytes.Length)
                    return;
                if (alsoCancel)
                    source.Cancel();
                throw fault;
            },
        };

        Assert.Same(fault, Assert.Throws<EndOfStreamException>(() => MsiPropertyReader.Read(input, cancellationToken: source.Token)));
        Assert.True(input.Open);
        Assert.Equal(original, bytes);
    }

    private static byte[] WriteFixture(Version version, bool finalSlot, string layout)
    {
        var fixture = new MsiFixture { Version = version };
        var streams = fixture.Streams;
        byte[] properties = streams["Property"];
        streams.Remove("Property");
        if (layout == "no-table")
        {
            streams["_Tables"] = [];
            streams["_Columns"] = [];
        }

        // Put the lookup entry in the final physical slot or the slot just before it.
        int padding = (version == Version.V3 ? 2 : 58) - (finalSlot ? 0 : 1);
        for (int index = 0; index < padding; index++)
            streams.Add($"Aux{index}", []);

        if (layout is "present" or "empty-stream")
            streams.Add("Property", layout == "present" ? properties : []);
        else
            // Sort next to the encoded Property name so an unsuccessful lookup visits this entry.
            streams.Add("\u4840\u4559\u44f2\u4568\u4738", []);

        return fixture.Write();
    }
}
