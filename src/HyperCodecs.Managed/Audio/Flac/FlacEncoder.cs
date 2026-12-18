// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers;

namespace HyperCodecs.Flac;

/// <summary>Writes native lossless FLAC streams from interleaved, signed integer PCM.</summary>
public static class FlacEncoder
{
    /// <summary>The highest sample rate representable in STREAMINFO.</summary>
    private const int MaximumRate = 0xF_FFFF;

    /// <summary>The highest number of channels allowed by the native FLAC layout.</summary>
    private const int MaximumChannels = 8;

    /// <summary>The lowest input bit depth allowed by FLAC.</summary>
    private const int MinimumDepth = 4;

    /// <summary>The highest input bit depth allowed by FLAC.</summary>
    private const int MaximumDepth = 32;

    /// <summary>The minimum block size representable in STREAMINFO.</summary>
    private const int MinimumBlockSize = 16;

    /// <summary>The preferred block size for long inputs.</summary>
    private const int PreferredBlockSize = 4096;

    /// <summary>Encodes signed PCM into a native FLAC stream, committing one complete frame at a time.</summary>
    /// <param name="samples">Interleaved signed samples in FLAC channel order, right-aligned at the declared bit depth.</param>
    /// <param name="sampleRate">The sample rate in hertz, from 1 to 1,048,575.</param>
    /// <param name="channels">The channel count, from 1 to 8.</param>
    /// <param name="bitsPerSample">The signed bit depth, from 4 to 32.</param>
    /// <param name="destination">The writer receiving the native FLAC file.</param>
    /// <param name="cancellationToken">Cancels before the next frame is committed. The writer may contain a prefix.</param>
    /// <exception cref="ArgumentNullException">The destination is null.</exception>
    /// <exception cref="ArgumentOutOfRangeException">A format value, sample value or input length is out of range.</exception>
    public static void Encode(ReadOnlySpan<int> samples, int sampleRate, int channels, int bitsPerSample, IBufferWriter<byte> destination, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(destination);
        ArgumentOutOfRangeException.ThrowIfLessThan(sampleRate, 1);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(sampleRate, MaximumRate);
        ArgumentOutOfRangeException.ThrowIfLessThan(channels, 1);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(channels, MaximumChannels);
        ArgumentOutOfRangeException.ThrowIfLessThan(bitsPerSample, MinimumDepth);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(bitsPerSample, MaximumDepth);
        ArgumentOutOfRangeException.ThrowIfZero(samples.Length, nameof(samples));
        ArgumentOutOfRangeException.ThrowIfNotEqual(samples.Length % channels, 0, nameof(samples));
        var total = samples.Length / channels;
        var blockSize = Math.Clamp(total, MinimumBlockSize, PreferredBlockSize);
        var format = new FlacEncodingFormat(sampleRate, channels, bitsPerSample, blockSize);
        ValidateSamples(samples, format, cancellationToken);
        FlacWriteHeaders.WriteStreamInformation(destination, format, total);
        FlacFrameEncoding.WriteFrames(samples, format, destination, cancellationToken);
    }

    /// <summary>Checks all samples before publishing STREAMINFO, with cancellation between input blocks.</summary>
    /// <param name="samples">Interleaved signed PCM.</param>
    /// <param name="format">The declared input layout.</param>
    /// <param name="cancellationToken">Cancels the range scan.</param>
    private static void ValidateSamples(ReadOnlySpan<int> samples, FlacEncodingFormat format, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (format.BitsPerSample == MaximumDepth)
        {
            return;
        }

        var limit = 1 << (format.BitsPerSample - 1);
        var block = format.BlockSize * format.Channels;
        while (!samples.IsEmpty)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var length = Math.Min(samples.Length, block);
            var outsideDepth = samples[..length].ContainsAnyExceptInRange(-limit, limit - 1);
            ArgumentOutOfRangeException.ThrowIfEqual(outsideDepth, true, nameof(samples));
            samples = samples[length..];
        }
    }
}
