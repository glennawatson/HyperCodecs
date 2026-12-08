// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers;
using System.Runtime.CompilerServices;
using System.Runtime.Intrinsics;
using HyperCodecs.Images.Jbig;

namespace HyperCodecs.Images;

/// <summary>Reads standalone monochrome JBIG1 images specified by Recommendation T.82.</summary>
public static class JbigImages
{
    /// <summary>Reads JBIG1 image dimensions without decoding pixels.</summary>
    /// <param name="source">The JBIG1 image entity beginning at its 20-byte header.</param>
    /// <param name="cancellationToken">Cancels parsing.</param>
    /// <returns>The effective image dimensions, including any NEWLEN marker.</returns>
    /// <exception cref="NotSupportedException">The image uses an unsupported JBIG1 coding profile.</exception>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static ImageSize GetSize(ReadOnlySpan<byte> source, CancellationToken cancellationToken) => JbigHeader.Read(source, out _, cancellationToken).Size;

    /// <summary>Decodes a monochrome JBIG1 image into packed, top-down, opaque RGBA8.</summary>
    /// <param name="source">The JBIG1 image entity beginning at its 20-byte header.</param>
    /// <param name="destination">The output span with room for four bytes per pixel.</param>
    /// <param name="cancellationToken">Cancels decoding.</param>
    /// <returns>The decoded image dimensions.</returns>
    /// <exception cref="NotSupportedException">The image uses an unsupported JBIG1 coding profile.</exception>
    /// <exception cref="ArgumentOutOfRangeException">The output span is too short.</exception>
    public static ImageSize Decode(ReadOnlySpan<byte> source, Span<byte> destination, CancellationToken cancellationToken)
    {
        var header = JbigHeader.Read(source, out var dataOffset, cancellationToken);
        var size = header.Size;
        var outputLength = size.RedGreenBlueAlphaByteCount;
        ArgumentOutOfRangeException.ThrowIfLessThan(destination.Length, outputLength, nameof(destination));

        var samples = ArrayPool<byte>.Shared.Rent(size.Width * size.Height);
        try
        {
            DecodeBase(header, source[dataOffset..], samples, cancellationToken);
            JbigPixels.Write(samples.AsSpan(0, size.Width * size.Height), destination[..outputLength], Vector128.IsHardwareAccelerated, cancellationToken);
            return size;
        }
        finally
        {
            ArrayPool<byte>.Shared.Return(samples);
        }
    }

    /// <summary>Decodes the consecutive stripe data entities of a base-only image.</summary>
    /// <param name="header">The image geometry and coding options.</param>
    /// <param name="source">The encoded stripes.</param>
    /// <param name="samples">The storage for the unpacked binary samples.</param>
    /// <param name="cancellationToken">Cancels decoding.</param>
    private static void DecodeBase(JbigHeader header, ReadOnlySpan<byte> source, Span<byte> samples, CancellationToken cancellationToken)
    {
        Span<byte> probabilities = stackalloc byte[JbigBaseLayer.ContextCount];
        probabilities.Clear();
        var state = default(JbigLayerState);
        var hasVariableLength = (header.Options & JbigHeader.VariableLength) != 0;
        for (var row = 0; row < header.Size.Height; row += header.StripeRows)
        {
            var reset = JbigMarkers.ReadStripe(ref source, hasVariableLength, out var controls, out var data, cancellationToken);
            var coder = new JbigArithmeticDecoder(data, probabilities);
            JbigBaseLayer.DecodeStripe(header, samples, row, controls, ref coder, ref state, cancellationToken);
            if (!reset)
            {
                continue;
            }

            state = new(row + header.StripeRows, 0, 0, false);
            probabilities.Clear();
        }

        JbigMarkers.ValidateTail(source, hasVariableLength);
    }
}
