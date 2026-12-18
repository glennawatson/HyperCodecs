// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers;
using HyperCodecs.Containers;

namespace HyperCodecs.Audio;

/// <summary>Writes interleaved audio in RIFF/WAVE or RF64.</summary>
public static class WaveEncoder
{
    /// <summary>The most audio bytes copied between cancellation checks.</summary>
    private const int CopyBlock = 65_536;

    /// <summary>Writes prepacked little-endian PCM or 8-bit G.711 samples as a WAVE file.</summary>
    /// <param name="samples">The interleaved samples, containing only complete frames with no pad byte.</param>
    /// <param name="format">The representation and layout of the samples.</param>
    /// <param name="destination">Receives the WAVE file.</param>
    /// <param name="cancellationToken">Cancels writing the file.</param>
    public static void Encode(ReadOnlySpan<byte> samples, WaveEncodingFormat format, IBufferWriter<byte> destination, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(destination);
        var layout = WaveFileHeader.Prepare(format);
        ArgumentOutOfRangeException.ThrowIfNotEqual(samples.Length % layout.FrameBytes, 0, nameof(samples));
        Prefix(destination, layout, samples.Length, cancellationToken);
        for (var offset = 0; offset < samples.Length;)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var count = Math.Min(CopyBlock, samples.Length - offset);
            destination.Write(samples.Slice(offset, count));
            offset += count;
        }

        PadOddPayload(destination, samples.Length);
    }

    /// <summary>Copies a known number of prepacked sample frames to a WAVE file without seeking either stream.</summary>
    /// <param name="samples">An open stream at the start of the interleaved little-endian samples.</param>
    /// <param name="frameCount">The number of complete sample frames to read, excluding any pad byte.</param>
    /// <param name="format">The representation and layout of the samples.</param>
    /// <param name="destination">An open stream that receives the file; neither stream is closed.</param>
    /// <param name="cancellationToken">Cancels between copies.</param>
    /// <exception cref="EndOfStreamException">The input ends before the declared frames are read.</exception>
    public static void Encode(Stream samples, long frameCount, WaveEncodingFormat format, Stream destination, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(samples);
        ArgumentNullException.ThrowIfNull(destination);
        ArgumentOutOfRangeException.ThrowIfNotEqual(samples.CanRead, true, nameof(samples));
        ArgumentOutOfRangeException.ThrowIfNotEqual(destination.CanWrite, true, nameof(destination));
        ArgumentOutOfRangeException.ThrowIfEqual(samples, destination, nameof(destination));
        var layout = WaveFileHeader.Prepare(format);
        ArgumentOutOfRangeException.ThrowIfNegative(frameCount);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(frameCount, (long.MaxValue - WaveFileHeader.Capacity - 1) / layout.FrameBytes);
        var size = frameCount * layout.FrameBytes;
        cancellationToken.ThrowIfCancellationRequested();
        Span<byte> header = stackalloc byte[WaveFileHeader.Capacity];
        destination.Write(header[..WaveFileHeader.Write(header, layout, size)]);
        Copy(samples, destination, size, cancellationToken);
        if ((size & 1) == 0)
        {
            return;
        }

        destination.WriteByte(0);
    }

    /// <summary>Quantizes normalized interleaved floats and writes signed 16-bit PCM.</summary>
    /// <param name="samples">The audio samples. Values outside [-1, 1] are clipped and NaN is replaced with silence.</param>
    /// <param name="sampleRate">The sample frames per second.</param>
    /// <param name="channels">The samples per frame.</param>
    /// <param name="destination">Receives the WAVE file.</param>
    /// <param name="cancellationToken">Cancels quantizing or writing the file.</param>
    public static void EncodePcm16(ReadOnlySpan<float> samples, int sampleRate, int channels, IBufferWriter<byte> destination, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(destination);
        var layout = WaveFileHeader.Prepare(new(sampleRate, channels, WaveSampleFormat.Pcm16));
        ArgumentOutOfRangeException.ThrowIfNotEqual(samples.Length % channels, 0, nameof(samples));
        Prefix(destination, layout, (long)samples.Length * sizeof(short), cancellationToken);
        const int BlockSamples = CopyBlock / sizeof(short);
        for (var offset = 0; offset < samples.Length;)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var count = Math.Min(BlockSamples, samples.Length - offset);
            var length = count * sizeof(short);
            WavePcm16.Quantize(samples.Slice(offset, count), destination.GetSpan(length)[..length]);
            destination.Advance(length);
            offset += count;
        }
    }

    /// <summary>Compands interleaved linear PCM16 and writes the result as an A-law or mu-law WAVE file.</summary>
    /// <param name="samples">The signed linear samples, containing only complete frames.</param>
    /// <param name="sampleRate">The sample frames per second; the encoder does not resample.</param>
    /// <param name="channels">The samples per frame.</param>
    /// <param name="law">The G.711 companding law.</param>
    /// <param name="destination">Receives the WAVE file.</param>
    /// <param name="cancellationToken">Cancels companding or writing the file.</param>
    public static void EncodeG711(ReadOnlySpan<short> samples, int sampleRate, int channels, G711Law law, IBufferWriter<byte> destination, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(destination);
        G711Encoder.ValidateLaw(law);
        var sampleFormat = law == G711Law.ALaw ? WaveSampleFormat.ALaw : WaveSampleFormat.MuLaw;
        var layout = WaveFileHeader.Prepare(new(sampleRate, channels, sampleFormat));
        ArgumentOutOfRangeException.ThrowIfNotEqual(samples.Length % layout.FrameBytes, 0, nameof(samples));
        Prefix(destination, layout, samples.Length, cancellationToken);
        for (var offset = 0; offset < samples.Length;)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var count = Math.Min(G711Encoder.BlockSamples, samples.Length - offset);
            G711Encoder.EncodeBlock(samples.Slice(offset, count), destination.GetSpan(count)[..count], law);
            destination.Advance(count);
            offset += count;
        }

        PadOddPayload(destination, samples.Length);
    }

    /// <summary>Writes the prepared header directly into the caller's writer.</summary>
    /// <param name="destination">The file writer.</param>
    /// <param name="layout">The WAVE format.</param>
    /// <param name="bytes">The payload length.</param>
    /// <param name="token">Cancels before writing the header.</param>
    private static void Prefix(IBufferWriter<byte> destination, in WaveFileHeaderLayout layout, long bytes, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        destination.Advance(WaveFileHeader.Write(destination.GetSpan(WaveFileHeader.Capacity), layout, bytes));
    }

    /// <summary>Adds the RIFF alignment byte after an odd-length payload.</summary>
    /// <param name="destination">The file writer.</param>
    /// <param name="bytes">The payload bytes, excluding padding.</param>
    private static void PadOddPayload(IBufferWriter<byte> destination, int bytes)
    {
        if ((bytes & 1) == 0)
        {
            return;
        }

        destination.GetSpan(1)[0] = 0;
        destination.Advance(1);
    }

    /// <summary>Copies only the declared audio bytes using bounded reusable storage.</summary>
    /// <param name="source">The raw sample stream.</param>
    /// <param name="destination">The WAVE stream.</param>
    /// <param name="remaining">The exact bytes to copy.</param>
    /// <param name="token">Cancels between reads and writes.</param>
    /// <exception cref="EndOfStreamException">There are not enough sample bytes in the stream.</exception>
    private static void Copy(Stream source, Stream destination, long remaining, CancellationToken token)
    {
        if (remaining == 0)
        {
            return;
        }

        var buffer = ArrayPool<byte>.Shared.Rent((int)Math.Min(CopyBlock, remaining));
        try
        {
            while (remaining > 0)
            {
                token.ThrowIfCancellationRequested();
                var read = source.Read(buffer.AsSpan(0, (int)Math.Min(CopyBlock, remaining)));
                if (read == 0)
                {
                    throw new EndOfStreamException("The input ended before the declared WAVE frames were written.");
                }

                token.ThrowIfCancellationRequested();
                destination.Write(buffer.AsSpan(0, read));
                remaining -= read;
            }
        }
        finally
        {
            ArrayPool<byte>.Shared.Return(buffer);
        }
    }
}
