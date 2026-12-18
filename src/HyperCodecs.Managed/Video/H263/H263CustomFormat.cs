// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using HyperCodecs.Bits;

namespace HyperCodecs.Video.H263;

/// <summary>Reads and writes the custom picture dimensions and aspect ratio in H.263 sections 5.1.5 and 5.1.6.</summary>
internal static class H263CustomFormat
{
    /// <summary>The width of the code selecting an aspect ratio.</summary>
    private const int AspectCodeBits = 4;

    /// <summary>The code indicating that an explicit ratio follows the dimensions.</summary>
    private const uint ExtendedAspectCode = 15;

    /// <summary>The width of each explicitly encoded aspect ratio term.</summary>
    private const int AspectTermBits = 8;

    /// <summary>The width of each dimension indication.</summary>
    private const int DimensionBits = 9;

    /// <summary>Gets the width and height terms of Table 5 aspect ratios in code order.</summary>
    private static ReadOnlySpan<byte> StandardRatios => [0x01, 0x01, 0x0C, 0x0B, 0x0A, 0x0B, 0x10, 0x0B, 0x28, 0x21];

    /// <summary>Selects the source format to write for a visible picture.</summary>
    /// <param name="width">The visible picture width.</param>
    /// <param name="height">The visible picture height.</param>
    /// <param name="sampleAspectRatio">The requested aspect ratio, or the default for the dimensions.</param>
    /// <param name="motionMode">The selected header and motion mode.</param>
    /// <returns>The format to signal and encode.</returns>
    /// <exception cref="ArgumentOutOfRangeException">The visible size or ratio cannot be represented in the chosen header.</exception>
    internal static H263SourceFormat ForEncoding(int width, int height, VideoSampleAspectRatio sampleAspectRatio, H263MotionMode motionMode)
    {
        if (!H263Format.IsValidSize(width, height))
        {
            throw new ArgumentOutOfRangeException(nameof(width), "H.263 dimensions must be multiples of four within the picture size limits.");
        }

        var formatCode = H263Format.FindCode(width, height);
        var aspect = RatioForEncoding(sampleAspectRatio, formatCode);
        if (formatCode != 0 && aspect == H263SourceFormat.StandardAspect)
        {
            return H263SourceFormat.FromCode(formatCode);
        }

        if (motionMode < H263MotionMode.ExtendedBounded)
        {
            throw new ArgumentOutOfRangeException(nameof(motionMode), "Custom H.263 dimensions and aspect ratios require an extended header.");
        }

        return new(H263SourceFormat.CustomCode, H263Format.FromCustomSize(width, height), aspect);
    }

    /// <summary>Reads CPFMT and the optional EPAR field.</summary>
    /// <param name="bits">The reader at CPFMT.</param>
    /// <returns>The custom source format.</returns>
    /// <exception cref="InvalidDataException">The dimensions or marker are invalid.</exception>
    internal static H263SourceFormat Read(scoped ref MostSignificantBitReader bits)
    {
        var aspectCode = bits.Read(AspectCodeBits);
        var width = ((int)bits.Read(DimensionBits) + 1) * H263Format.CustomUnit;
        var marker = bits.ReadBit();
        var height = (int)bits.Read(DimensionBits) * H263Format.CustomUnit;
        if (!marker || !H263Format.IsValidSize(width, height))
        {
            throw new InvalidDataException("Invalid H.263 custom picture dimensions or marker.");
        }

        return new(H263SourceFormat.CustomCode, H263Format.FromCustomSize(width, height), ReadAspect(ref bits, aspectCode));
    }

    /// <summary>Writes CPFMT and the explicit aspect ratio when it has no predefined code.</summary>
    /// <param name="writer">The writer at CPFMT.</param>
    /// <param name="format">The custom source format.</param>
    internal static void Write(scoped ref MostSignificantBitWriter writer, in H263SourceFormat format)
    {
        var aspect = format.SampleAspectRatio;
        var code = AspectCode(aspect);
        writer.Write(code, AspectCodeBits);
        writer.Write((uint)((format.Geometry.Width / H263Format.CustomUnit) - 1), DimensionBits);
        writer.Write(1, 1);
        writer.Write((uint)(format.Geometry.Height / H263Format.CustomUnit), DimensionBits);
        if (code != ExtendedAspectCode)
        {
            return;
        }

        writer.Write((uint)aspect.Width, AspectTermBits);
        writer.Write((uint)aspect.Height, AspectTermBits);
    }

    /// <summary>Gets the reduced aspect ratio to write, or the default for the dimensions.</summary>
    /// <param name="ratio">The supplied sample aspect ratio.</param>
    /// <param name="standardCode">The matching predefined size, or zero if none exists.</param>
    /// <returns>The ratio in relatively prime terms.</returns>
    /// <exception cref="ArgumentOutOfRangeException">The ratio cannot be encoded in two bytes.</exception>
    private static VideoSampleAspectRatio RatioForEncoding(VideoSampleAspectRatio ratio, int standardCode)
    {
        if (ratio == default)
        {
            return standardCode == 0 ? new(1, 1) : H263SourceFormat.StandardAspect;
        }

        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(ratio.Width, nameof(ratio));
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(ratio.Height, nameof(ratio));
        var divisor = CommonDivisor(ratio.Width, ratio.Height);
        var reduced = new VideoSampleAspectRatio(ratio.Width / divisor, ratio.Height / divisor);
        if (reduced.Width > byte.MaxValue || reduced.Height > byte.MaxValue)
        {
            throw new ArgumentOutOfRangeException(nameof(ratio), "The reduced H.263 pixel aspect ratio must fit in two bytes.");
        }

        return reduced;
    }

    /// <summary>Reads the pixel aspect ratio selected by the custom format.</summary>
    /// <param name="bits">The reader at the optional EPAR field.</param>
    /// <param name="code">The aspect ratio code from CPFMT.</param>
    /// <returns>The sample aspect ratio.</returns>
    /// <exception cref="InvalidDataException">The ratio code or explicit terms are invalid.</exception>
    private static VideoSampleAspectRatio ReadAspect(scoped ref MostSignificantBitReader bits, uint code)
    {
        if (code == ExtendedAspectCode)
        {
            var width = (int)bits.Read(AspectTermBits);
            var height = (int)bits.Read(AspectTermBits);
            return width != 0 && height != 0 && CommonDivisor(width, height) == 1
                ? new(width, height)
                : throw new InvalidDataException("Invalid H.263 extended pixel aspect ratio.");
        }

        var ratios = StandardRatios;
        var offset = (int)((code - 1) << 1);
        return (uint)offset < (uint)ratios.Length
            ? new(ratios[offset], ratios[offset + 1])
            : throw new InvalidDataException("Reserved H.263 pixel aspect ratio code.");
    }

    /// <summary>Finds the predefined code for a ratio or selects the explicit syntax.</summary>
    /// <param name="aspect">The reduced aspect ratio.</param>
    /// <returns>The aspect ratio code.</returns>
    private static uint AspectCode(VideoSampleAspectRatio aspect)
    {
        const int Terms = 2;
        var ratios = StandardRatios;
        for (var offset = 0; offset < ratios.Length; offset += Terms)
        {
            if (aspect.Width == ratios[offset] && aspect.Height == ratios[offset + 1])
            {
                return (uint)(offset / Terms) + 1;
            }
        }

        return ExtendedAspectCode;
    }

    /// <summary>Gets the greatest common divisor of two positive terms.</summary>
    /// <param name="width">The first term.</param>
    /// <param name="height">The second term.</param>
    /// <returns>The positive common divisor.</returns>
    private static int CommonDivisor(int width, int height)
    {
        while (height != 0)
        {
            var remainder = width % height;
            width = height;
            height = remainder;
        }

        return width;
    }
}
