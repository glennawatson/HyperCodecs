// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers.Binary;

namespace HyperCodecs.Images.Jbig2;

/// <summary>Writes arithmetic text placement and lossless per-glyph refinement in one T.88 §6.4 stream.</summary>
internal static class RefinedTextWriter
{
    /// <summary>Writes the region geometry and compact refinement mode before the arithmetic stream.</summary>
    /// <param name="size">The visible page dimensions.</param>
    /// <param name="instances">The glyph placements in strip order.</param>
    /// <param name="layout">The dictionary identifiers and glyph bitmaps.</param>
    /// <param name="writer">The destination for the segment payload.</param>
    /// <param name="cancellationToken">Cancels encoding.</param>
    internal static void Write(
        ImageSize size,
        scoped ReadOnlySpan<SharedSymbolInstance> instances,
        scoped BilevelSymbolLayout layout,
        scoped ref Jbig2HuffmanWriter writer,
        CancellationToken cancellationToken)
    {
        const ushort TopLeftCompactRefinement = 0x8012;
        const int CountOffset = SegmentPayloads.GenericFlagsOffset + sizeof(ushort);
        Span<byte> header = stackalloc byte[CountOffset + sizeof(uint)];
        header.Clear();
        Jbig2Encoder.WriteDimensions(header, size);
        BinaryPrimitives.WriteUInt16BigEndian(header[SegmentPayloads.GenericFlagsOffset..], TopLeftCompactRefinement);
        BinaryPrimitives.WriteUInt32BigEndian(header[CountOffset..], (uint)instances.Length);
        writer.WriteAligned(header);
        writer.WriteRefinedBody(instances, layout, cancellationToken);
    }

    /// <summary>Writes single-row strips and their glyphs using the independent Annex A probability states.</summary>
    /// <param name="encoder">The aligned arithmetic stream.</param>
    /// <param name="instances">The glyph placements in strip order.</param>
    /// <param name="layout">The dictionary identifiers and glyph bitmaps.</param>
    /// <param name="cancellationToken">Cancels placement and bitmap coding.</param>
    internal static void WriteSymbols(
        scoped ref ArithmeticEncoder encoder,
        scoped ReadOnlySpan<SharedSymbolInstance> instances,
        scoped BilevelSymbolLayout layout,
        CancellationToken cancellationToken)
    {
        Span<byte> integers = stackalloc byte[ArithmeticIntegers.StateCount];
        Span<byte> refinement = stackalloc byte[RefinementBitmaps.CompactContextCount];
        Span<byte> identifierStorage = stackalloc byte[ArithmeticSymbolIdentifiers.InlineCount];
        integers.Clear();
        refinement.Clear();
        using var identifiers = new ArithmeticSymbolIdentifiers(layout.DictionaryCount, identifierStorage);
        ArithmeticIntegers.Write(ref encoder, integers, IntegerContext.Strip, 1);
        var previousY = -1;
        var firstX = 0;
        var endX = 0;
        foreach (var instance in instances)
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (instance.Y != previousY)
            {
                if (previousY >= 0)
                {
                    ArithmeticIntegers.Write(ref encoder, integers, IntegerContext.Next, null);
                }

                ArithmeticIntegers.Write(ref encoder, integers, IntegerContext.Strip, instance.Y - previousY);
                ArithmeticIntegers.Write(ref encoder, integers, IntegerContext.First, instance.X - firstX);
                previousY = instance.Y;
                firstX = instance.X;
            }
            else
            {
                ArithmeticIntegers.Write(ref encoder, integers, IntegerContext.Next, instance.X - endX);
            }

            ArithmeticSymbolIdentifiers.Write(ref encoder, identifiers, layout.Identifiers[instance.Identifier]);
            WriteRefinement(ref encoder, layout, instance.Identifier, integers, refinement, cancellationToken);
            endX = instance.X + layout.Symbols[instance.Identifier].Size.Width - 1;
        }

        ArithmeticIntegers.Write(ref encoder, integers, IntegerContext.Next, null);
    }

    /// <summary>Writes the optional refinement without resetting the shared arithmetic contexts.</summary>
    /// <param name="encoder">The stream after the current symbol identifier.</param>
    /// <param name="layout">The dictionary identifiers and glyph bitmaps.</param>
    /// <param name="identifier">The original glyph identifier.</param>
    /// <param name="integers">The integer probability states.</param>
    /// <param name="refinement">The bitmap probability states.</param>
    /// <param name="cancellationToken">Cancels bitmap coding.</param>
    private static void WriteRefinement(
        scoped ref ArithmeticEncoder encoder,
        scoped BilevelSymbolLayout layout,
        int identifier,
        scoped Span<byte> integers,
        scoped Span<byte> refinement,
        CancellationToken cancellationToken)
    {
        var bitmap = layout.GetRefinement(identifier);
        ArithmeticIntegers.Write(ref encoder, integers, IntegerContext.Refined, bitmap.IsEmpty ? 0 : 1);
        if (bitmap.IsEmpty)
        {
            return;
        }

        // The representative has the same dimensions and origin as the exact glyph (T.88 Table 12).
        for (var kind = IntegerContext.RefinedWidth; kind <= IntegerContext.RefinedY; kind++)
        {
            ArithmeticIntegers.Write(ref encoder, integers, kind, 0);
        }

        RefinementBitmaps.EncodeCompact(ref encoder, layout.Symbols[identifier].Size, bitmap, layout.GetRepresentative(identifier), refinement, cancellationToken);
    }
}
