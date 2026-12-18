// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Images.JpegXl;

/// <summary>Reads the supported Modular frame and its group from Annex F.</summary>
internal static class JpegXlFrame
{
    /// <summary>The minimum group side length in pixels.</summary>
    private const int MinimumGroupSize = 128;

    /// <summary>Gets the extra bit widths for the group length selector.</summary>
    private static ReadOnlySpan<byte> GroupWidths => [0x0A, 0x0E, 0x16, 0x1E];

    /// <summary>Gets the group length base values for each selector.</summary>
    private static ReadOnlySpan<int> GroupOffsets => [0x00, 0x0400, 0x4400, 0x404400];

    /// <summary>Reads a regular, one-group Modular frame under ISO/IEC 18181-1:2024 clause F.2.</summary>
    /// <param name="bits">The reader positioned at the frame header.</param>
    /// <param name="metadata">The image geometry and channel information.</param>
    /// <returns>The encoded single group.</returns>
    internal static ReadOnlySpan<byte> Read(ref JpegXlBits bits, JpegXlMetadata metadata)
    {
        JpegXlHeader.RequireSupported(!bits.Flag() && bits.Read(JpegXlBits.Selector) == 0 && bits.Flag(), "VarDCT or non-regular frames");
        JpegXlHeader.RequireSupported(bits.Read(JpegXlBits.Selector) == 0 && !bits.Flag(), "frame flags or YCbCr colour");
        JpegXlHeader.RequireSupported(bits.Read(JpegXlBits.Selector) == 0, "colour upsampling");
        JpegXlHeader.RequireSupported(!metadata.Alpha || bits.Read(JpegXlBits.Selector) == 0, "alpha upsampling");

        var groupSize = MinimumGroupSize << (int)bits.Read(JpegXlBits.Selector);
        JpegXlHeader.RequireSupported(metadata.Size.Width <= groupSize && metadata.Size.Height <= groupSize, "multiple Modular groups");
        ReadFrameLayout(ref bits, metadata.Alpha);
        return ReadGroup(ref bits);
    }

    /// <summary>Reads the supported nonprogressive frame layout and filter options.</summary>
    /// <param name="bits">The frame header reader.</param>
    /// <param name="alpha">Whether the image has alpha.</param>
    private static void ReadFrameLayout(ref JpegXlBits bits, bool alpha)
    {
        JpegXlHeader.RequireSupported(bits.Read(JpegXlBits.Selector) == 0 && !bits.Flag(), "progressive or cropped frames");
        JpegXlHeader.RequireSupported(bits.Read(JpegXlBits.Selector) == 0, "non-replacement blending");
        JpegXlHeader.RequireSupported(!alpha || bits.Read(JpegXlBits.Selector) == 0, "non-replacement alpha blending");
        JpegXlHeader.RequireSupported(bits.Flag(), "multiple frames");
        JpegXlHeader.RequireSupported(bits.Read(JpegXlBits.Selector) == 0, "named frames");
        JpegXlHeader.RequireSupported(!bits.Flag() && !bits.Flag() && bits.Read(JpegXlBits.Selector) == 0, "restoration filters");
        JpegXlHeader.RequireSupported(bits.Read(JpegXlBits.Selector) == 0 && bits.Read(JpegXlBits.Selector) == 0, "frame extensions");
    }

    /// <summary>Locates the frame group with the table of contents in ISO/IEC 18181-1:2024 clause F.3.</summary>
    /// <param name="bits">The reader positioned at the table of contents.</param>
    /// <returns>The encoded frame group.</returns>
    /// <exception cref="InvalidDataException">The group does not cover the frame payload.</exception>
    private static ReadOnlySpan<byte> ReadGroup(ref JpegXlBits bits)
    {
        JpegXlHeader.RequireSupported(!bits.Flag(), "permuted group offsets");
        bits.Align();
        var selector = (int)bits.Read(JpegXlBits.Selector);
        var length = GroupOffsets[selector] + (int)bits.Read(GroupWidths[selector]);
        var group = bits.ReadSection(length);
        if (bits.Remaining != 0)
        {
            throw new InvalidDataException("Unexpected data after the last JPEG XL frame.");
        }

        return group;
    }
}
