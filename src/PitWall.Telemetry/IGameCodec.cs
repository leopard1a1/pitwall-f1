using PitWall.Contracts;
using PitWall.Core;

namespace PitWall.Telemetry;

public interface IGameCodec
{
    GameTitle Game { get; }
    string Version { get; }
    GameCodecCapabilities Capabilities { get; }
    CodecResult Decode(ReadOnlySpan<byte> datagram);
}

public sealed class GameCodecRegistry
{
    private readonly Dictionary<GameTitle, IGameCodec> _codecs = [];

    public GameCodecRegistry Register(IGameCodec codec)
    {
        ArgumentNullException.ThrowIfNull(codec);
        if (!_codecs.TryAdd(codec.Game, codec))
        {
            throw new InvalidOperationException($"已注册 {codec.Game} 的解码器。");
        }

        return this;
    }

    public IReadOnlyCollection<IGameCodec> All => _codecs.Values;

    public bool TryGet(GameTitle game, out IGameCodec codec) => _codecs.TryGetValue(game, out codec!);

    public CodecResult Decode(GameTitle selectedGame, ReadOnlySpan<byte> datagram)
    {
        if (!_codecs.TryGetValue(selectedGame, out var codec))
        {
            return CodecResult.Fail(TelemetryDecodeError.WrongGame, $"所选游戏 {selectedGame} 没有可用解码器。");
        }

        return codec.Decode(datagram);
    }

    public static GameCodecRegistry CreateDefault()
        => CreateFromSupport(TelemetrySupportCatalog.Default);

    /// <summary>
    /// Production and test hosts both build their registry from a support catalog. Only games whose
    /// compiled entry is live are registered here; a live claim without a codec fails startup rather
    /// than silently falling back to another game.
    /// </summary>
    public static GameCodecRegistry CreateFromSupport(TelemetrySupportCatalog support)
    {
        ArgumentNullException.ThrowIfNull(support);
        var registry = new GameCodecRegistry();
        foreach (var entry in support.Games)
        {
            if (entry.SupportKind != TelemetrySupportKind.LiveTelemetry)
            {
                continue;
            }

            IGameCodec codec = entry.Game switch
            {
                GameTitle.F1_25 => new F125Codec(),
                GameTitle.F1_24 => new F124Codec(),
                GameTitle.F1_23 => new F123Codec(),
                _ => throw new InvalidOperationException($"实时遥测声明缺少 {entry.Game} 的独立 Codec。"),
            };
            registry.Register(codec);
        }

        return registry;
    }
}
