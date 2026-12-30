using PitWall.Contracts;
using PitWall.Core;

namespace PitWall.Telemetry.Tests;

public sealed class TelemetrySupportGuardTests
{
    [Fact]
    public void Codec_capability_real_capture_flags_match_the_compiled_support_catalog()
    {
        IGameCodec[] codecs = [new F125Codec(), new F124Codec(), new F123Codec()];

        foreach (var codec in codecs)
        {
            var entry = TelemetrySupportCatalog.Default.Resolve(codec.Game);
            Assert.Equal(entry.RealCaptureSigned, codec.Capabilities.Source.VerifiedByRealCapture);
            Assert.Equal(entry.CodecVersion, codec.Version);
        }

        Assert.False(TelemetrySupportCatalog.Default.Resolve(GameTitle.F1_25).RealCaptureSigned);
        Assert.False(TelemetrySupportCatalog.Default.Resolve(GameTitle.F1_24).RealCaptureSigned);
        Assert.True(TelemetrySupportCatalog.Default.Resolve(GameTitle.F1_23).RealCaptureSigned);
    }
}
