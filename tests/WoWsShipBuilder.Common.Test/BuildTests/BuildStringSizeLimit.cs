using System.IO.Compression;
using System.Text;
using FluentAssertions;
using Microsoft.Extensions.Logging.Abstractions;
using WoWsShipBuilder.Features.Builds;

namespace WoWsShipBuilder.Test.BuildTests;

[TestFixture]
public class BuildStringSizeLimit
{
    [Test]
    public void CreateBuildFromString_CompressedContentAboveLimit_ThrowsWithoutDecompressingAll()
    {
        // A valid build padded with whitespace: about 27 KB as string, 20 MB decompressed.
        string buildString = Compress(PadBuild(20 * 1024 * 1024));
        buildString.Length.Should().BeLessThan(Build.MaxBuildStringLength);
        long allocatedBefore = GC.GetAllocatedBytesForCurrentThread();

        var act = () => Build.CreateBuildFromString(buildString, NullLogger.Instance);

        act.Should().Throw<FormatException>();
        (GC.GetAllocatedBytesForCurrentThread() - allocatedBefore).Should().BeLessThan(10 * 1024 * 1024);
    }

    [Test]
    public void CreateBuildFromString_StringAboveLimit_Throws()
    {
        string buildString = "PJSD108;;;;;;;4;" + new string('a', Build.MaxBuildStringLength);

        var act = () => Build.CreateBuildFromString(buildString, NullLogger.Instance);

        act.Should().Throw<FormatException>();
    }

    [Test]
    public void CreateBuildFromString_CompressedContentBelowLimit_BuildCreated()
    {
        string buildString = Compress(PadBuild(Build.MaxBuildStringLength / 2));

        var build = Build.CreateBuildFromString(buildString, NullLogger.Instance);

        build.BuildName.Should().Be("test-build");
    }

    /// <summary>
    /// Decompresses a valid build string from <see cref="BuildDeserialization"/> and adds whitespace before its closing brace.
    /// </summary>
    private static string PadBuild(int padding)
    {
        const string validBuild = "bJBLTsMwEIbv4nWRbNoF6a6xKqCIENV9qELImipWahE/ZDsCCXEyFhyJKzBOyI7lfP/MfKP5+fr+IGWvu6YCo8iSJBXT1TkDMiPiov29bdQ7BvVGlJTdIK0gaWcRbcCDRfDomr5TkSyfsWu/KhiTJaNytd1JsXviD9iC/C7zExhITrJisRipyFT0bqzWxXycXVe3f7MvM7L3bYBmEGDFwSfQ2V/zI6Us3/mqu26KnY29gfN0ED9RWkgeIF54UG91UEb3JuswQdNWtcr+k8yl8C4lFSaOu4VuLUyi4WsHFeLwjOvPXwAAAP//AwA=";
        using var input = new MemoryStream(Convert.FromBase64String(validBuild));
        using var deflate = new DeflateStream(input, CompressionMode.Decompress);
        using var reader = new StreamReader(deflate, Encoding.UTF8);
        string json = reader.ReadToEnd().TrimEnd();
        return json[..^1] + new string(' ', padding) + "}";
    }

    private static string Compress(string content)
    {
        using var output = new MemoryStream();
        using (var deflate = new DeflateStream(output, CompressionLevel.SmallestSize))
        {
            deflate.Write(Encoding.UTF8.GetBytes(content));
        }

        return Convert.ToBase64String(output.ToArray());
    }
}
