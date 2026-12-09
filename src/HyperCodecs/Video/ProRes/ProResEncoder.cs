// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers;
using HyperCodecs.ProRes;

namespace HyperCodecs;

/// <summary>Writes progressive ProRes 4:2:2 frames without a media container.</summary>
public static class ProResEncoder
{
    /// <summary>The highest unsigned 10-bit input sample.</summary>
    private const ushort MaximumSample = 1_023;

    /// <summary>The highest assigned quantization index from SMPTE RDD 36 §7.3.</summary>
    private const int MaximumQuantizationIndex = 224;

    /// <summary>Appends one ProRes version-0 frame tagged as square-pixel BT.709 with no alpha.</summary>
    /// <param name="luma">The unsigned 10-bit luma samples, with no row padding.</param>
    /// <param name="chromaBlue">The unsigned 10-bit Cb samples, with the horizontal width rounded up to half the luma width.</param>
    /// <param name="chromaRed">The unsigned 10-bit Cr samples, with the horizontal width rounded up to half the luma width.</param>
    /// <param name="options">The common display height, luma width, and quantization index.</param>
    /// <param name="destination">The writer to receive one complete coded frame.</param>
    /// <param name="cancellationToken">Cancels encoding. A partial frame may have reached the destination during the final copy.</param>
    /// <exception cref="ArgumentNullException">The destination is null.</exception>
    /// <exception cref="ArgumentOutOfRangeException">Dimensions, quantization, or a sample value is outside the supported range, or a plane has the wrong sample count.</exception>
    public static void Encode(
        ReadOnlySpan<ushort> luma,
        ReadOnlySpan<ushort> chromaBlue,
        ReadOnlySpan<ushort> chromaRed,
        ProResEncodingOptions options,
        IBufferWriter<byte> destination,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(destination);
        cancellationToken.ThrowIfCancellationRequested();
        ValidateOptions(options);
        var chromaWidth = (options.Width + 1) >> 1;
        ValidatePlane(luma, (long)options.Width * options.Height, nameof(luma), cancellationToken);
        ValidatePlane(chromaBlue, (long)chromaWidth * options.Height, nameof(chromaBlue), cancellationToken);
        ValidatePlane(chromaRed, (long)chromaWidth * options.Height, nameof(chromaRed), cancellationToken);
        var image = new ProResPlanes(luma, chromaBlue, chromaRed, options.Width, options.Height);
        ProResPictureWriter.Write(image, options, destination, cancellationToken);
    }

    /// <summary>Validates options before any output or scratch allocation.</summary>
    /// <param name="options">The frame and quantization options.</param>
    /// <exception cref="ArgumentOutOfRangeException">A dimension or quantization index is outside the supported range.</exception>
    private static void ValidateOptions(ProResEncodingOptions options)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(options.Width, nameof(options));
        ArgumentOutOfRangeException.ThrowIfGreaterThan(options.Width, ushort.MaxValue, nameof(options));
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(options.Height, nameof(options));
        ArgumentOutOfRangeException.ThrowIfGreaterThan(options.Height, ushort.MaxValue, nameof(options));
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(options.QuantizationIndex, nameof(options));
        ArgumentOutOfRangeException.ThrowIfGreaterThan(options.QuantizationIndex, MaximumQuantizationIndex, nameof(options));
    }

    /// <summary>Validates the complete sample count and unsigned sample range.</summary>
    /// <param name="samples">The tightly packed source plane.</param>
    /// <param name="count">The number of samples required by the plane geometry.</param>
    /// <param name="parameter">The public argument represented by this plane.</param>
    /// <param name="cancellationToken">Cancels validation.</param>
    /// <exception cref="ArgumentOutOfRangeException">A sample is not 10-bit or the plane has the wrong size.</exception>
    private static void ValidatePlane(ReadOnlySpan<ushort> samples, long count, string parameter, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        ArgumentOutOfRangeException.ThrowIfNotEqual((long)samples.Length, count, parameter);
        ArgumentOutOfRangeException.ThrowIfEqual(samples.ContainsAnyInRange((ushort)(MaximumSample + 1), ushort.MaxValue), true, parameter);
    }
}
