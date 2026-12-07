// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers;
using System.Buffers.Binary;
using HyperCodecs.Images.Webp;

namespace HyperCodecs.Video.Vp8;

/// <summary>Writes the VP8 frame tag and the complete prediction partition.</summary>
internal static class Vp8EncoderHeader
{
    /// <summary>A bound for any prediction partition representable in the frame tag.</summary>
    internal const int MaximumPartitionLength = (1 << 19) - 1;

    /// <summary>The first bit of the 19-bit partition length in the frame tag.</summary>
    private const int PartitionShift = 5;

    /// <summary>The position of the show-frame flag in the tag.</summary>
    private const int ShowFrame = 1 << 4;

    /// <summary>The shift between the tag's first and third bytes.</summary>
    private const int TagHighShift = 16;

    /// <summary>The offset of the three-byte keyframe start code.</summary>
    private const int StartCodeOffset = 3;

    /// <summary>The offset of the unscaled width.</summary>
    private const int WidthOffset = 6;

    /// <summary>The offset of the unscaled height.</summary>
    private const int HeightOffset = WidthOffset + sizeof(ushort);

    /// <summary>The bits for a zero-strength loop filter with no type, sharpness or deltas.</summary>
    private const int DisabledFilterBits = 1 + 6 + 3 + 1;

    /// <summary>The width of the coefficient partition count exponent.</summary>
    private const int PartitionCountBits = 2;

    /// <summary>The width of the base quantization index.</summary>
    private const int QuantizerBits = 7;

    /// <summary>The number of absent quantizer deltas.</summary>
    private const int QuantizerDeltaCount = 5;

    /// <summary>The maximum number of bytes in one buffer copy.</summary>
    private const int CopyChunkSize = 16 * 1024;

    /// <summary>Gets the uncompressed VP8 keyframe start code.</summary>
    private static ReadOnlySpan<byte> StartCode => [0x9D, 0x01, 0x2A];

    /// <summary>Returns storage for the arithmetic fields and at most one bit per prediction decision.</summary>
    /// <param name="macroblocks">The number of macroblocks covered by the picture.</param>
    /// <returns>The greatest possible required span length, limited by the frame tag.</returns>
    internal static int Capacity(int macroblocks)
    {
        const int HeaderCapacity = Vp8KeyHeader.CoefficientProbabilities + 16;
        const int BytesPerMacroblock = 3;
        return Math.Min(MaximumPartitionLength, HeaderCapacity + (macroblocks * BytesPerMacroblock));
    }

    /// <summary>Encodes the VP8 header and fixed DC prediction decisions, RFC 6386 §§9 and 11.</summary>
    /// <param name="scratch">The capacity for holding the partition before its length is known.</param>
    /// <param name="layout">The padded macroblock geometry.</param>
    /// <param name="cancellationToken">Cancels coding at a macroblock row boundary.</param>
    /// <returns>The byte length to place in the frame tag.</returns>
    internal static int WritePartition(Span<byte> scratch, Vp8EncoderLayout layout, CancellationToken cancellationToken)
    {
        var bits = new Vp8BoolWriter(scratch);
        WriteSettings(ref bits);
        for (var row = 0; row < layout.MacroblockRows; row++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            for (var block = 0; block < layout.MacroblockColumns; block++)
            {
                WriteModes(ref bits);
            }
        }

        return bits.Finish();
    }

    /// <summary>Appends a keyframe tag and its prediction partition, RFC 6386 §9.1.</summary>
    /// <param name="destination">The stream receiving the complete frame.</param>
    /// <param name="width">The visible width.</param>
    /// <param name="height">The visible height.</param>
    /// <param name="control">The complete first partition.</param>
    /// <param name="cancellationToken">Cancels before writing any successive chunk.</param>
    internal static void WritePrefix(IBufferWriter<byte> destination, int width, int height, ReadOnlySpan<byte> control, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var tag = (control.Length << PartitionShift) | ShowFrame;
        var prefix = destination.GetSpan(Vp8KeyHeader.PrefixBytes);
        BinaryPrimitives.WriteUInt16LittleEndian(prefix, (ushort)tag);
        prefix[StartCodeOffset - 1] = (byte)(tag >> TagHighShift);
        StartCode.CopyTo(prefix[StartCodeOffset..]);
        BinaryPrimitives.WriteUInt16LittleEndian(prefix[WidthOffset..], (ushort)width);
        BinaryPrimitives.WriteUInt16LittleEndian(prefix[HeightOffset..], (ushort)height);
        destination.Advance(Vp8KeyHeader.PrefixBytes);

        while (!control.IsEmpty)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var length = Math.Min(CopyChunkSize, control.Length);
            control[..length].CopyTo(destination.GetSpan(length));
            destination.Advance(length);
            control = control[length..];
        }
    }

    /// <summary>Signals one coefficient partition and default, unfiltered encoding parameters.</summary>
    /// <param name="bits">The prediction partition writer.</param>
    private static void WriteSettings(scoped ref Vp8BoolWriter bits)
    {
        bits.Flag(false); // BT.601 color space.
        bits.Flag(false); // Clamp reconstructed samples to the byte range.
        bits.Flag(false); // No segmentation.
        bits.Literal(0, DisabledFilterBits);
        bits.Literal(0, PartitionCountBits);
        bits.Literal(0, QuantizerBits);
        bits.Literal(0, QuantizerDeltaCount);
        bits.Flag(false); // Do not retain entropy state across frames.
        foreach (var probability in Vp8Tables.CoefficientUpdates)
        {
            bits.Write(false, probability);
        }

        bits.Flag(false); // No explicit macroblock coefficient skips.
    }

    /// <summary>Writes B_PRED with sixteen B_DC_PRED subblocks, then chroma DC_PRED.</summary>
    /// <param name="bits">The prediction partition writer.</param>
    private static void WriteModes(scoped ref Vp8BoolWriter bits)
    {
        bits.Write(false, Vp8Modes.LumaProbabilities[0]);
        for (var index = 0; index < Vp8Coefficients.BlockSize; index++)
        {
            // Each subblock's top and left modes are B_DC_PRED, including at the picture edges.
            bits.Write(false, Vp8Tables.ModeProbabilities[0]);
        }

        bits.Write(false, Vp8Modes.ChromaProbabilities[0]);
    }
}
