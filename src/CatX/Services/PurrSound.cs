using System.IO;
using System.Media;

namespace CatX.Services;

/// <summary>A quiet, locally synthesized purr; no downloaded audio or network access.</summary>
internal sealed class PurrSound : IDisposable
{
    private static PurrSound? _owner;
    private SoundPlayer? _player;
    private MemoryStream? _wave;
    private bool _failed;

    public void SetPlaying(bool playing)
    {
        if (!playing)
        {
            if (_owner == this) { _player?.Stop(); _owner = null; }
            return;
        }
        if (_failed || _owner == this) return;
        try
        {
            if (_player is null)
            {
                _wave = new MemoryStream(CreateWave());
                _player = new SoundPlayer(_wave);
                _player.Load();
            }
            _owner?.SetPlaying(false);
            _player.PlayLooping();
            _owner = this;
        }
        catch (Exception ex) when (ex is InvalidOperationException or IOException or System.TimeoutException)
        { _failed = true; }
    }

    internal static byte[] CreateWave()
    {
        const int rate = 22050, count = rate * 2;
        using var output = new MemoryStream();
        using var writer = new BinaryWriter(output);
        writer.Write("RIFF"u8); writer.Write(36 + count * 2); writer.Write("WAVEfmt "u8);
        writer.Write(16); writer.Write((short)1); writer.Write((short)1); writer.Write(rate);
        writer.Write(rate * 2); writer.Write((short)2); writer.Write((short)16);
        writer.Write("data"u8); writer.Write(count * 2);
        var random = new Random(42);
        double noise = 0;
        for (var i = 0; i < count; i++)
        {
            var t = (double)i / rate;
            noise = .88 * noise + .12 * (random.NextDouble() * 2 - 1);
            var pulse = .3 + .7 * Math.Pow(.5 + .5 * Math.Sin(Math.Tau * 26 * t), 2);
            var breath = .65 + .35 * Math.Sin(Math.PI * t) * Math.Sin(Math.PI * t);
            var edge = Math.Min(1, Math.Min(t, 2 - t) / .025);
            var sound = (Math.Sin(Math.Tau * 104 * t) * .45 + noise * 1.8) * pulse * breath * edge * .13;
            writer.Write((short)(sound * short.MaxValue));
        }
        return output.ToArray();
    }

    public void Dispose() { SetPlaying(false); _player?.Dispose(); _wave?.Dispose(); }
}
