using NAudio.Wave;

namespace Sefirah.Platforms.Windows.Calling;

internal static class CaptureClock
{
    public const int SampleRate = 48000;

    // WASAPI reports the same performance counter as Stopwatch, scaled to 100 ns ticks.
    public static long Now => (long)((Int128)Stopwatch.GetTimestamp() * TimeSpan.TicksPerSecond / Stopwatch.Frequency);
    public static long ToFrames(long ticks) => (long)Math.Round(ticks * (SampleRate / (double)TimeSpan.TicksPerSecond));
}

internal sealed class AudioTimeline(Stream samples, long startTime)
{
    private long? anchorFrame;
    private long anchorDeviceFrame;
    private long? nextDeviceFrame;
    private long nextTimelineFrame;

    public Stream Samples { get; } = samples;
    public bool HasAudio { get; private set; }

    public void Append(ReadOnlySpan<byte> pcm, long timestamp, long deviceFrame, bool hasTimestamp, bool discontinuity = false)
    {
        long frame;
        if (hasTimestamp)
        {
            frame = CaptureClock.ToFrames(timestamp - startTime);
            // The endpoint clock identifies contiguous samples even when its QPC timestamps jitter.
            // Keep small timing corrections from turning into sharp silence or dropped samples.
            if (!discontinuity && deviceFrame == nextDeviceFrame &&
                Math.Abs(frame - nextTimelineFrame) <= CaptureClock.SampleRate / 1000)
                frame = nextTimelineFrame;
            anchorFrame = frame;
            anchorDeviceFrame = deviceFrame;
        }
        else if (anchorFrame is { } lastAnchor)
        {
            frame = lastAnchor + deviceFrame - anchorDeviceFrame;
        }
        else
        {
            // Without an initial clock anchor these samples cannot be placed reliably.
            return;
        }

        int packetFrames = pcm.Length / sizeof(short);
        nextDeviceFrame = deviceFrame + packetFrames;
        nextTimelineFrame = frame + packetFrames;

        // Drop pre-start samples and overlaps. Seeking forward preserves timestamped gaps as silence.
        long nextFrame = Samples.Length / sizeof(short);
        long skip = Math.Max(0, nextFrame - frame);
        if (skip >= packetFrames) return;

        frame += skip;
        long available = StereoRecordingWriter.MaxFrames - frame;
        if (available <= 0) return;

        int frames = (int)Math.Min(packetFrames - skip, available);
        pcm = pcm.Slice((int)skip * sizeof(short), frames * sizeof(short));
        Samples.Position = frame * sizeof(short);
        Samples.Write(pcm);
        HasAudio |= pcm.IndexOfAnyExcept((byte)0) >= 0;
    }
}

internal static class RecordingSamples
{
    public static void Downmix(ReadOnlySpan<float> source, Span<short> destination, int channels, float gain)
    {
        for (int frame = 0; frame < destination.Length; frame++)
        {
            float sum = 0;
            foreach (float sample in source.Slice(frame * channels, channels))
            {
                if (float.IsFinite(sample))
                    sum += sample;
            }

            float level = Math.Clamp(sum / channels * gain, -1f, 1f);
            destination[frame] = (short)MathF.Round(level * short.MaxValue);
        }
    }
}

internal static class StereoRecordingWriter
{
    // Leave room in the WAV container for its header and format chunks.
    public const long MaxFrames = (uint.MaxValue - 1024L) / (2 * sizeof(short));

    public static void Save(string destination, Stream microphone, Stream output, long frames)
    {
        const int bufferFrames = 8192;
        var left = new byte[bufferFrames * sizeof(short)];
        var right = new byte[left.Length];
        var stereo = new byte[2 * left.Length];
        string temporaryOutput = destination + ".partial";
        frames = Math.Clamp(frames, 0, MaxFrames);
        microphone.Position = 0;
        output.Position = 0;

        try
        {
            using (var sink = new WaveFileWriter(temporaryOutput, new WaveFormat(CaptureClock.SampleRate, 16, 2)))
            {
                while (frames > 0)
                {
                    int channelBytes = (int)Math.Min(frames, bufferFrames) * sizeof(short);
                    Array.Clear(left);
                    Array.Clear(right);
                    microphone.ReadAtLeast(left.AsSpan(0, channelBytes), channelBytes, throwOnEndOfStream: false);
                    output.ReadAtLeast(right.AsSpan(0, channelBytes), channelBytes, throwOnEndOfStream: false);

                    for (int i = 0; i < channelBytes; i += sizeof(short))
                    {
                        left.AsSpan(i, sizeof(short)).CopyTo(stereo.AsSpan(i * 2));
                        right.AsSpan(i, sizeof(short)).CopyTo(stereo.AsSpan(i * 2 + sizeof(short)));
                    }

                    sink.Write(stereo, 0, channelBytes * 2);
                    frames -= channelBytes / sizeof(short);
                }
            }

            File.Move(temporaryOutput, destination);
        }
        catch
        {
            File.Delete(temporaryOutput);
            throw;
        }
    }
}
