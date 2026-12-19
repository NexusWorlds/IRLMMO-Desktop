using System.IO;
using System.Runtime.InteropServices;

namespace IRLMMO.Desktop;

// Uses a separate output queue so decompression cannot hold up short combat cues.
internal sealed class PackedMusic : IDisposable
{
    readonly CueMixer output = new();
    readonly object gate = new();
    string track = "";
    double gain;
    bool finished;
    int block, position;
    byte[] buffer = [];

    internal PackedMusic() => output.StreamSource = Fill;
    internal int Submitted => output.Submitted;
    internal void Set(string name, double volume, bool play = true)
    {
        lock (gate)
        {
            if (track != name)
            {
                track = name;
                block = position = 0;
                buffer = [];
                finished = false;
            }
            gain = Math.Clamp(volume, 0, 1);
            if (finished || gain == 0 || name.Length == 0) return;
        }
        if (play) output.Wake();
    }

    internal bool Fill(short[] target)
    {
        lock (gate)
        {
            if (gain == 0 || track.Length == 0 || finished) return false;
            int written = 0;
            try
            {
                while (written < target.Length)
                {
                    if (position == buffer.Length)
                    {
                        string prefix = "audio/" + track + "/";
                        if (!MediaArchive.Has(prefix + block))
                        {
                            if (block == 0 || track is "music_battle_victory" or "music_battle_failure")
                            {
                                finished = true;
                                Array.Clear(target, written, target.Length - written);
                                return written > 0;
                            }
                            block = 0;
                        }
                        buffer = MediaArchive.Read(prefix + block++);
                        if (buffer.Length % 4 != 0) throw new InvalidDataException("Partial stereo frame");
                        position = 0;
                    }
                    var samples = MemoryMarshal.Cast<byte, short>(buffer.AsSpan(position));
                    int count = Math.Min(samples.Length, target.Length - written);
                    for (int i = 0; i < count; i++) target[written++] = (short)Math.Round(samples[i] * gain);
                    position += count * 2;
                }
                return true;
            }
            catch (Exception e) when (e is IOException or InvalidDataException or UnauthorizedAccessException)
            {
                finished = true;
                return false;
            }
        }
    }

    public void Dispose() => output.Dispose();
}
