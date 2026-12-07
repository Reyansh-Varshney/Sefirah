using NAudio.CoreAudioApi;
using NAudio.Wave;
using System.Runtime.InteropServices;

namespace Sefirah.Platforms.Windows.Calling;

internal sealed class CallRecording
{
    private readonly CaptureTrack microphone;
    private readonly CaptureTrack output;
    private readonly CancellationTokenSource stop = new();
    private readonly Task capture;
    private readonly string destination;
    private readonly long startTime = CaptureClock.Now;
    private long stopTime;

    public static string RootFolder => Path.Combine(ApplicationData.Current.LocalFolder.Path, "Recordings");
    public TimeSpan Elapsed => TimeSpan.FromTicks(CaptureClock.Now - startTime);

    public CallRecording(Action<Exception> onFailure)
    {
        Directory.CreateDirectory(RootFolder);
        var name = $"{DateTime.Now:yyyy-MM-dd_HH-mm-ss}_{Guid.NewGuid():N}";
        destination = Path.Combine(RootFolder, $"{name}.wav");

        using var devices = new MMDeviceEnumerator();
        CaptureTrack? input = null;
        CaptureTrack? render = null;
        try
        {
            input = new CaptureTrack(devices, DataFlow.Capture, destination + ".mic.tmp", startTime);
            render = new CaptureTrack(devices, DataFlow.Render, destination + ".output.tmp", startTime);
            input.Start();
            render.Start();
            microphone = input;
            output = render;
            capture = Task.Run(() => CaptureAsync(onFailure));
        }
        catch
        {
            try { input?.Dispose(); }
            finally
            {
                render?.Dispose();
                stop.Dispose();
            }

            throw;
        }
    }

    private async Task CaptureAsync(Action<Exception> onFailure)
    {
        try
        {
            while (!stop.IsCancellationRequested)
            {
                microphone.ReadPackets();
                output.ReadPackets();
                if (CaptureClock.ToFrames(CaptureClock.Now - startTime) >= StereoRecordingWriter.MaxFrames)
                    throw new IOException("The WAV recording reached its size limit.");

                await Task.Delay(10, stop.Token).ConfigureAwait(false);
            }
        }
        catch (OperationCanceledException) when (stop.IsCancellationRequested)
        {
            // Flush already queued packets. The WAV is trimmed to the exact stop timestamp.
            try
            {
                microphone.ReadPackets();
                output.ReadPackets();
            }
            catch (Exception ex)
            {
                onFailure(ex);
            }
        }
        catch (Exception ex)
        {
            onFailure(ex);
        }
    }

    public async Task<bool> StopAsync()
    {
        if (Interlocked.CompareExchange(ref stopTime, CaptureClock.Now, 0) != 0)
            throw new InvalidOperationException("Recording is already stopping.");

        stop.Cancel();
        await capture.ConfigureAwait(false);
        try
        {
            var frames = CaptureClock.ToFrames(stopTime - startTime);
            return await Task.Run(() =>
            {
                using (microphone)
                using (output)
                {
                    microphone.StopCapture();
                    output.StopCapture();
                    StereoRecordingWriter.Save(destination, microphone.Samples, output.Samples, frames);
                    return microphone.HasAudio && output.HasAudio;
                }
            }).ConfigureAwait(false);
        }
        finally
        {
            stop.Dispose();
        }
    }

    private sealed class CaptureTrack : IDisposable
    {
        private readonly MMDevice device;
        private readonly AudioClient client;
        private readonly AudioCaptureClient packets;
        private readonly AudioTimeline timeline;
        private readonly int channels;
        private readonly float gain;
        private float[] packet = [];
        private short[] mono = [];
        private bool started;

        public Stream Samples => timeline.Samples;
        public bool HasAudio => timeline.HasAudio;

        public CaptureTrack(MMDeviceEnumerator devices, DataFlow flow, string path, long startTime)
        {
            device = devices.GetDefaultAudioEndpoint(flow, Role.Communications);
            try
            {
                client = device.AudioClient;
                var flags = AudioClientStreamFlags.AutoConvertPcm | AudioClientStreamFlags.SrcDefaultQuality;
                if (flow == DataFlow.Render)
                    flags |= AudioClientStreamFlags.Loopback;

                channels = client.MixFormat.Channels;
                gain = flow == DataFlow.Render ? 0.75f : 1f;
                var format = channels <= 2
                    ? WaveFormat.CreateIeeeFloatWaveFormat(CaptureClock.SampleRate, channels)
                    : new WaveFormatExtensible(CaptureClock.SampleRate, 32, channels);
                client.Initialize(AudioClientShareMode.Shared, flags, 1_000_000, 0, format, Guid.Empty);
                packets = client.AudioCaptureClient;
                var stream = new FileStream(path, FileMode.CreateNew, FileAccess.ReadWrite, FileShare.None,
                    65536, FileOptions.DeleteOnClose);
                timeline = new AudioTimeline(stream, startTime);
            }
            catch
            {
                client?.Dispose();
                device.Dispose();
                throw;
            }
        }

        public void Start()
        {
            client.Start();
            started = true;
        }

        public void ReadPackets()
        {
            while (packets.GetNextPacketSize() > 0)
            {
                var pointer = packets.GetBuffer(out var frames, out var flags, out var deviceFrame, out var timestamp);
                if (frames == 0) return;

                int sampleCount = checked(frames * channels);
                bool silent = (flags & AudioClientBufferFlags.Silent) != 0;
                try
                {
                    if (!silent)
                    {
                        if (packet.Length < sampleCount)
                            packet = new float[sampleCount];
                        Marshal.Copy(pointer, packet, 0, sampleCount);
                    }
                }
                finally
                {
                    packets.ReleaseBuffer(frames);
                }

                if (mono.Length < frames)
                    mono = new short[frames];
                if (silent)
                    mono.AsSpan(0, frames).Clear();
                else
                    RecordingSamples.Downmix(packet.AsSpan(0, sampleCount), mono.AsSpan(0, frames), channels, gain);

                bool hasTimestamp = (flags & AudioClientBufferFlags.TimestampError) == 0;
                bool discontinuity = (flags & AudioClientBufferFlags.DataDiscontinuity) != 0;
                timeline.Append(MemoryMarshal.AsBytes(mono.AsSpan(0, frames)), timestamp, deviceFrame, hasTimestamp, discontinuity);
            }
        }

        public void StopCapture()
        {
            if (!started) return;
            started = false;
            client.Stop();
        }

        public void Dispose()
        {
            try { StopCapture(); }
            finally
            {
                try { client.Dispose(); }
                finally
                {
                    device.Dispose();
                    timeline.Samples.Dispose();
                }
            }
        }
    }
}
