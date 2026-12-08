// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers.Binary;
using System.Numerics;

namespace HyperCodecs.Images.Jbig2;

/// <summary>Writes a Huffman text region as specified in T.88 §6.4 and §7.4.3.</summary>
internal static class SharedTextWriter
{
    /// <summary>The placement count after the region geometry and Huffman flags.</summary>
    private const int CountOffset = SegmentPayloads.GenericFlagsOffset + sizeof(ushort) + sizeof(ushort);

    /// <summary>The complete fixed text-region metadata.</summary>
    private const int HeaderLength = CountOffset + sizeof(uint);

    /// <summary>The number of run codes defined in T.88 Table 29.</summary>
    private const int RunCodeCount = 35;

    /// <summary>The width of each run code length.</summary>
    private const int RunLengthBits = 4;

    /// <summary>Writes one region with one top-left-coordinate strip for each occupied glyph row.</summary>
    /// <param name="size">The visible page dimensions.</param>
    /// <param name="instances">The glyph positions in strip order.</param>
    /// <param name="layout">The glyph metadata and transmitted dictionary IDs.</param>
    /// <param name="writer">The writer for the new payload.</param>
    /// <param name="cancellationToken">Cancels placement.</param>
    internal static void Write(
        ImageSize size,
        scoped ReadOnlySpan<SharedSymbolInstance> instances,
        scoped BilevelSymbolLayout layout,
        scoped ref Jbig2HuffmanWriter writer,
        CancellationToken cancellationToken)
    {
        if (layout.HasRefinements(instances, cancellationToken))
        {
            RefinedTextWriter.Write(size, instances, layout, ref writer, cancellationToken);
            return;
        }

        WriteHeader(size, instances.Length, ref writer);
        var identifierBits = BitOperations.Log2((uint)Math.Max(1, layout.DictionaryCount - 1)) + 1;
        WriteSymbolCodeLengths(layout.DictionaryCount, identifierBits, ref writer, cancellationToken);
        WriteStrips(instances, layout, identifierBits, ref writer, cancellationToken);
        writer.Align();
    }

    /// <summary>Writes the region bounds, text flags and instance count.</summary>
    /// <param name="size">The visible page dimensions.</param>
    /// <param name="count">The number of placements.</param>
    /// <param name="writer">The writer at the start of the segment.</param>
    private static void WriteHeader(ImageSize size, int count, scoped ref Jbig2HuffmanWriter writer)
    {
        const ushort TopLeftHuffman = 0x0011;
        Span<byte> header = stackalloc byte[HeaderLength];
        header.Clear();
        Jbig2Encoder.WriteDimensions(header, size);
        BinaryPrimitives.WriteUInt16BigEndian(header[SegmentPayloads.GenericFlagsOffset..], TopLeftHuffman);
        BinaryPrimitives.WriteUInt32BigEndian(header[CountOffset..], (uint)count);
        writer.WriteAligned(header);
    }

    /// <summary>Writes the run code table and fixed-length canonical symbol codes from T.88 §7.4.3.1.7.</summary>
    /// <param name="count">The size of the imported dictionary.</param>
    /// <param name="identifierBits">The number of bits for every identifier.</param>
    /// <param name="writer">The stream after the text header.</param>
    /// <param name="cancellationToken">Cancels writing a large code table.</param>
    private static void WriteSymbolCodeLengths(int count, int identifierBits, scoped ref Jbig2HuffmanWriter writer, CancellationToken cancellationToken)
    {
        const int WordBits = sizeof(uint) * PackedRegionRows.BytePixels;
        for (var index = 0; index < RunCodeCount; index++)
        {
            writer.Write(index == identifierBits ? 1U : 0U, RunLengthBits);
        }

        // The only run code is prefix 0, which announces the same code length for each symbol.
        for (; count >= WordBits; count -= WordBits)
        {
            cancellationToken.ThrowIfCancellationRequested();
            writer.Write(0, WordBits);
        }

        writer.Write(0, count);
        writer.Align();
    }

    /// <summary>Writes top-left glyph placements as deltas in increasing strip order.</summary>
    /// <param name="instances">The placements in transmission order.</param>
    /// <param name="layout">The mapping to transmitted IDs and original glyphs.</param>
    /// <param name="identifierBits">The bit width of each transmitted ID.</param>
    /// <param name="writer">The writer after the canonical codes.</param>
    /// <param name="cancellationToken">Cancels placement.</param>
    private static void WriteStrips(
        scoped ReadOnlySpan<SharedSymbolInstance> instances,
        scoped BilevelSymbolLayout layout,
        int identifierBits,
        scoped ref Jbig2HuffmanWriter writer,
        CancellationToken cancellationToken)
    {
        StandardHuffmanTables.TableB11.WriteStandard(ref writer, 1);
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
                    StandardHuffmanTables.TableB8.WriteStandard(ref writer, null);
                }

                StandardHuffmanTables.TableB11.WriteStandard(ref writer, instance.Y - previousY);
                StandardHuffmanTables.TableB6.WriteStandard(ref writer, instance.X - firstX);
                previousY = instance.Y;
                firstX = instance.X;
            }
            else
            {
                StandardHuffmanTables.TableB8.WriteStandard(ref writer, instance.X - endX);
            }

            writer.Write((uint)layout.Identifiers[instance.Identifier], identifierBits);
            endX = instance.X + layout.Symbols[instance.Identifier].Size.Width - 1;
        }

        StandardHuffmanTables.TableB8.WriteStandard(ref writer, null);
    }
}
