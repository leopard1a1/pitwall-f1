using PitWall.Contracts;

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
    {
        var registry = new GameCodecRegistry();
        registry.Register(new F125Codec());
        return registry;
    }
}

