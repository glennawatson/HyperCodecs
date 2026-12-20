// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Diagnostics;
using System.Runtime.CompilerServices;

namespace HyperCodecs.Platform.Audio.AndroidMedia;

/// <summary>Writes interleaved float samples directly to the Android output stream.</summary>
[DebuggerDisplay("AAudioStreamingOutput: {_rate} Hz, {_channels} channels")]
internal sealed class AAudioStreamingOutput : IStreamingAudioOutput
{
    /// <summary>First Android API with AAudio.</summary>
    private const int MinimumApi = 26;

    /// <summary>AAudio must never close a stream concurrently with a write.</summary>
    private readonly Lock _gate = new();

    /// <summary>Owned stream while playing.</summary>
    private AAudioStreamHandle? _stream;

    /// <summary>Frames per second.</summary>
    private int _rate;

    /// <summary>Samples per frame.</summary>
    private int _channels;

    /// <inheritdoc/>
    public bool IsAvailable => OperatingSystem.IsAndroidVersionAtLeast(MinimumApi);

    /// <inheritdoc/>
    public TimeSpan Latency
    {
        get
        {
            lock (_gate)
            {
                if (_stream is null)
                {
                    return TimeSpan.Zero;
                }

                var pending = NativeMethods.WrittenFrames(_stream) - NativeMethods.ReadFrames(_stream);
                return TimeSpan.FromSeconds((double)Math.Max(0, pending) / _rate);
            }
        }
    }

    /// <inheritdoc/>
    public bool Start(int sampleRate, int channels)
    {
        const int Stereo = 2;
        const int Surround = 6;
        if (!IsAvailable || sampleRate <= 0 || channels is not (1 or Stereo or Surround))
        {
            return false;
        }

        lock (_gate)
        {
            Release();
            try
            {
                return Open(sampleRate, channels);
            }
            catch (Exception exception) when (exception is DllNotFoundException or EntryPointNotFoundException)
            {
                return false;
            }
        }
    }

    /// <inheritdoc/>
    public bool Write(ReadOnlySpan<float> samples, CancellationToken cancellationToken)
    {
        const int ChunksPerSecond = 40;
        const long TimeoutNanoseconds = 100_000_000;
        lock (_gate)
        {
            if (_stream is null || samples.Length % _channels != 0)
            {
                return false;
            }

            var chunk = Math.Max(1, _rate / ChunksPerSecond);
            while (!samples.IsEmpty)
            {
                if (cancellationToken.IsCancellationRequested)
                {
                    return false;
                }

                var frames = Math.Min(chunk, samples.Length / _channels);
                var written = NativeMethods.Write(_stream, samples, frames, TimeoutNanoseconds);
                if (written <= 0 || written > frames)
                {
                    return false;
                }

                samples = samples[(written * _channels)..];
            }

            return true;
        }
    }

    /// <inheritdoc/>
    public void Flush()
    {
        lock (_gate)
        {
            if (_stream is not null)
            {
                // AAudio pause and flush complete asynchronously. Reopening discards pending frames before the next write.
                Release();
                _ = Open(_rate, _channels);
            }
        }
    }

    /// <inheritdoc/>
    public void Close()
    {
        lock (_gate)
        {
            Release();
        }
    }

    /// <inheritdoc/>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public void Dispose() => Close();

    /// <summary>Opens a shared output stream while holding the gate.</summary>
    /// <param name="rate">Frames per second.</param>
    /// <param name="channels">Samples per frame.</param>
    /// <returns>Whether playback started.</returns>
    private bool Open(int rate, int channels)
    {
        const int FloatPcm = 2;
        const int BuffersPerSecond = 5;
        if (NativeMethods.Create(out var builder) != 0)
        {
            return false;
        }

        try
        {
            NativeMethods.SetFormat(builder, FloatPcm);
            NativeMethods.SetRate(builder, rate);
            NativeMethods.SetChannels(builder, channels);
            NativeMethods.SetCapacity(builder, rate / BuffersPerSecond);
            if (NativeMethods.Open(builder, out var stream) != 0)
            {
                return false;
            }

            if (NativeMethods.Start(stream) != 0)
            {
                _ = NativeMethods.Close(stream);
                return false;
            }

            _stream = new(stream);
            _rate = rate;
            _channels = channels;
            return true;
        }
        finally
        {
            _ = NativeMethods.Delete(builder);
        }
    }

    /// <summary>Detaches and closes the stream while holding the gate.</summary>
    private void Release()
    {
        _stream?.Dispose();
        _stream = null;
    }
}
