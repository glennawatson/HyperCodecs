// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Numerics;

namespace HyperCodecs.Images.JpegXl;

/// <summary>Writes the fixed lossless, single-frame JPEG XL header profile.</summary>
internal static class JpegXlEncodeHeaders
{
    /// <summary>The largest image side supported by one Modular group in clause F.2.</summary>
    internal const int MaximumSide = 1_024;

    /// <summary>Capacity for the codestream header, frame header and one TOC entry.</summary>
    internal const int HeaderCapacity = 32;

    /// <summary>Gets the widths of the four group-length payloads in clause F.3.3.</summary>
    private static ReadOnlySpan<byte> GroupWidths => [0x0A, 0x0E, 0x16, 0x1E];

    /// <summary>Gets the starting byte sizes of the four group-length payloads.</summary>
    private static ReadOnlySpan<uint> GroupBases => [0x00U, 0x0400U, 0x4400U, 0x404400U];

    /// <summary>Writes the codestream and frame metadata preceding the group.</summary>
    /// <param name="bits">The codestream header writer.</param>
    /// <param name="size">The image dimensions.</param>
    /// <param name="groupBytes">The exact padded size of the encoded group.</param>
    internal static void Write(ref JpegXlBitWriter bits, ImageSize size, int groupBytes)
    {
        const uint Signature = 0x0AFF;
        const int SignatureBits = 16;
        bits.Write(Signature, SignatureBits);
        WriteSize(ref bits, size);
        WriteMetadata(ref bits);
        bits.Align();
        WriteFrame(ref bits, size);
        WriteTableOfContents(ref bits, (uint)groupBytes);
    }

    /// <summary>Writes the explicit-dimension SizeHeader from ISO/IEC 18181-1:2024 clause D.2.</summary>
    /// <param name="bits">The codestream header writer.</param>
    /// <param name="size">The dimensions in pixels.</param>
    private static void WriteSize(ref JpegXlBitWriter bits, ImageSize size)
    {
        const int RatioBits = 3;
        bits.Write(0, 1);
        WriteDimension(ref bits, (uint)size.Height);
        bits.Write(0, RatioBits);
        WriteDimension(ref bits, (uint)size.Width);
    }

    /// <summary>Writes the compact or extended U32 dimension field.</summary>
    /// <param name="bits">The codestream header writer.</param>
    /// <param name="dimension">The positive width or height.</param>
    private static void WriteDimension(ref JpegXlBitWriter bits, uint dimension)
    {
        const int CompactBits = 9;
        const int ExtendedBits = 13;
        var extended = dimension > (1U << CompactBits);
        bits.Write(extended ? 1U : 0U, JpegXlBits.Selector);
        bits.Write(dimension - 1, extended ? ExtendedBits : CompactBits);
    }

    /// <summary>Signals eight-bit sRGB samples and straight alpha under clauses D.3 and E.2.</summary>
    /// <param name="bits">The codestream header writer.</param>
    private static void WriteMetadata(ref JpegXlBitWriter bits)
    {
        const int NonDefaultMetadataAndIntegerSamples = 3;
        bits.Write(0, NonDefaultMetadataAndIntegerSamples);
        bits.Write(0, JpegXlBits.Selector); // Eight-bit depth.
        bits.Write(1, 1); // Sixteen-bit Modular working buffers suffice.
        bits.Write(1, JpegXlBits.Selector); // One extra channel.
        bits.Write(1, 1); // Default eight-bit, unassociated alpha.
        bits.Write(0, 1); // Pixels are not XYB.
        bits.Write(1, 1); // Default sRGB signalling.
        bits.Write(0, JpegXlBits.Selector); // No image metadata extensions.
        bits.Write(1, 1); // Default transform data.
    }

    /// <summary>Writes one nonprogressive, full-size Modular frame under clause F.2.</summary>
    /// <param name="bits">The frame header writer.</param>
    /// <param name="size">The image dimensions.</param>
    private static void WriteFrame(ref JpegXlBitWriter bits, ImageSize size)
    {
        const int MinimumGroupLog = 7;
        var largestSide = (uint)Math.Max(size.Width, size.Height);
        var groupShift = Math.Max(0, BitOperations.Log2((largestSide - 1) | 1) + 1 - MinimumGroupLog);
        bits.Write(0, 1); // The FrameHeader bundle is not all-default.
        bits.Write(0, JpegXlBits.Selector); // Regular frame.
        bits.Write(1, 1); // Modular.
        bits.Write(0, JpegXlBits.Selector); // No frame flags.
        bits.Write(0, 1); // No YCbCr transform.
        bits.Write(0, JpegXlBits.Selector); // No colour upsampling.
        bits.Write(0, JpegXlBits.Selector); // No alpha upsampling.
        bits.Write((uint)groupShift, JpegXlBits.Selector);
        WriteFrameLayout(ref bits);
    }

    /// <summary>Signals replacement blending and disables the restoration filters of clause J.1.</summary>
    /// <param name="bits">The frame header writer.</param>
    private static void WriteFrameLayout(ref JpegXlBitWriter bits)
    {
        bits.Write(0, JpegXlBits.Selector); // One pass.
        bits.Write(0, 1); // No custom origin or frame size.
        bits.Write(0, JpegXlBits.Selector); // Replace colour.
        bits.Write(0, JpegXlBits.Selector); // Replace alpha.
        bits.Write(1, 1); // Last frame.
        bits.Write(0, JpegXlBits.Selector); // No frame name.
        bits.Write(0, 1); // The restoration filter bundle is not all-default.
        bits.Write(0, 1); // No Gaborish filter.
        bits.Write(0, JpegXlBits.Selector); // No edge-preserving filter.
        bits.Write(0, JpegXlBits.Selector); // No filter extensions.
        bits.Write(0, JpegXlBits.Selector); // No frame extensions.
    }

    /// <summary>Writes the single unpermuted TOC entry under clause F.3.3.</summary>
    /// <param name="bits">The codestream header writer.</param>
    /// <param name="groupBytes">The exact padded group size.</param>
    private static void WriteTableOfContents(ref JpegXlBitWriter bits, uint groupBytes)
    {
        bits.Write(0, 1); // Group order is unchanged.
        bits.Align();
        var selector = GroupBases.Length - 1;
        while (groupBytes < GroupBases[selector])
        {
            selector--;
        }

        bits.Write((uint)selector, JpegXlBits.Selector);
        bits.Write(groupBytes - GroupBases[selector], GroupWidths[selector]);
        bits.Align();
    }
}
