// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers;

namespace HyperCodecs.Images.Jbig2;

/// <summary>Decodes T.88 Annex C Gray-coded bitplanes without expanding values into an integer image.</summary>
internal static class HalftonePlanes
{
    /// <summary>The first generic template for which Annex C uses a two-column adaptive offset.</summary>
    private const int ShortTemplate = 2;

    /// <summary>Decodes a single arithmetic stream and preserves its probability states between planes.</summary>
    /// <param name="source">The coded bitplane stream.</param>
    /// <param name="size">The gray-scale grid dimensions.</param>
    /// <param name="template">The Annex C context template number.</param>
    /// <param name="skip">The packed skip mask or an empty span.</param>
    /// <param name="planes">Consecutive packed planes in most-significant-bit order.</param>
    /// <param name="planeLength">The byte count of one plane.</param>
    /// <param name="token">Cancels decoding.</param>
    internal static void DecodeArithmetic(ReadOnlySpan<byte> source, ImageSize size, int template, ReadOnlySpan<byte> skip, Span<byte> planes, int planeLength, CancellationToken token)
    {
        const short LongAdaptiveOffset = 3;
        const short ShortAdaptiveOffset = 2;
        Span<short> coordinates = stackalloc short[GenericTemplate.MaximumPixels * sizeof(ushort)];
        var offsets = GenericTemplate.PrepareImplicit(template, template < ShortTemplate ? LongAdaptiveOffset : ShortAdaptiveOffset, -1, coordinates);
        var count = 1 << (offsets.Length / sizeof(ushort));
        var contexts = ArrayPool<byte>.Shared.Rent(count);
        try
        {
            var states = contexts.AsSpan(0, count);
            states.Clear();
            var decoder = new ArithmeticDecoder(source);
            var layout = new GenericRegionsArithmeticTemplate(offsets, skip);
            DecodeArithmeticPlanes(ref decoder, size, layout, planes, planeLength, states, token);
        }
        finally
        {
            ArrayPool<byte>.Shared.Return(contexts);
        }
    }

    /// <summary>Decodes byte-aligned doubly modified read planes, each ending at an EOFB (T.88 §6.2.6).</summary>
    /// <param name="source">The concatenated doubly modified read blocks.</param>
    /// <param name="size">The gray-scale grid dimensions.</param>
    /// <param name="planes">Consecutive packed planes in most-significant-bit order.</param>
    /// <param name="planeLength">The byte count of one plane.</param>
    /// <param name="token">Cancels decoding.</param>
    /// <exception cref="InvalidDataException">Data remains after the last doubly modified read plane.</exception>
    internal static void DecodeModifiedModifiedRead(ReadOnlySpan<byte> source, ImageSize size, Span<byte> planes, int planeLength, CancellationToken token)
    {
        for (var offset = 0; offset < planes.Length; offset += planeLength)
        {
            var plane = planes.Slice(offset, planeLength);
            var used = CcittFax.DecodeModifiedModifiedReadBitplane(source, plane, size, token);
            source = source[used..];
            RestoreBinaryPlane(planes, plane, offset, token);
        }

        if (!source.IsEmpty)
        {
            throw new InvalidDataException("Data follows the final JBIG2 halftone MMR plane.");
        }
    }

    /// <summary>Decodes all planes from one arithmetic stream without resetting the context state.</summary>
    /// <param name="decoder">The shared arithmetic decoder.</param>
    /// <param name="size">The gray-scale grid dimensions.</param>
    /// <param name="layout">The implicit template and optional skip mask.</param>
    /// <param name="planes">Consecutive packed planes in most-significant-bit order.</param>
    /// <param name="planeLength">The byte count of one plane.</param>
    /// <param name="states">The probability states for the shared template.</param>
    /// <param name="token">Cancels decoding.</param>
    private static void DecodeArithmeticPlanes(
        scoped ref ArithmeticDecoder decoder,
        ImageSize size,
        scoped GenericRegionsArithmeticTemplate layout,
        scoped Span<byte> planes,
        int planeLength,
        scoped Span<byte> states,
        CancellationToken token)
    {
        for (var offset = 0; offset < planes.Length; offset += planeLength)
        {
            var plane = planes.Slice(offset, planeLength);
            plane.Clear();
            GenericRegions.DecodeArithmetic(ref decoder, layout, -1, size, plane, states, token);
            RestoreBinaryPlane(planes, plane, offset, token);
        }
    }

    /// <summary>Exclusive ors each coded plane with its already restored more-significant plane (T.88 Annex C.5).</summary>
    /// <param name="planes">All of the packed planes in stream order.</param>
    /// <param name="current">The most recently decoded plane.</param>
    /// <param name="offset">The plane start in the complete buffer.</param>
    /// <param name="token">Cancels between blocks.</param>
    private static void RestoreBinaryPlane(ReadOnlySpan<byte> planes, Span<byte> current, int offset, CancellationToken token)
    {
        if (offset == 0)
        {
            return;
        }

        const int BlockSize = 4096;
        var higher = planes.Slice(offset - current.Length, current.Length);
        for (var start = 0; start < current.Length;)
        {
            token.ThrowIfCancellationRequested();
            var count = Math.Min(current.Length - start, BlockSize);
            PackedRegionRows.Combine(higher.Slice(start, count), current.Slice(start, count), 0, 0, count * PackedRegionRows.BytePixels, PackedRegionRows.ExclusiveOr);
            start += count;
        }
    }
}
