// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using HyperCodecs.Bits;
using HyperCodecs.Images;

namespace HyperCodecs.Video.Av1;

/// <summary>Reads single-operating-point, eight-bit monochrome AV1 sequence headers.</summary>
internal static class Av1SequenceHeader
{
    /// <summary>The low-overhead sequence profile and order-hint field widths.</summary>
    private const int ThreeBits = 3;

    /// <summary>The sequence operating-point count and level field widths.</summary>
    private const int FiveBits = 5;

    /// <summary>The sequence dimension-width and initial-delay field widths.</summary>
    private const int FourBits = 4;

    /// <summary>The width of an operating point's layer mask.</summary>
    private const int LayerBits = 12;

    /// <summary>The last level without a tier bit.</summary>
    private const int MaximumLowTierLevel = 7;

    /// <summary>The width of one raw clock field.</summary>
    private const int ClockBits = 32;

    /// <summary>The sequence colour primary, transfer and matrix fields.</summary>
    private const int ColorDescriptionBits = 24;

    /// <summary>The mode that codes one 64-pixel square superblock in the supported tile.</summary>
    private const int SmallSuperblock = 64;

    /// <summary>The alternate 128-pixel square superblock dimension.</summary>
    private const int LargeSuperblock = 128;

    /// <summary>Reads AV1 §5.5 fields and validates the sequence OBU boundary.</summary>
    /// <param name="payload">The sequence OBU body.</param>
    /// <param name="cancellationToken">Cancels traversal of header padding.</param>
    /// <returns>The sequence options required by frame parsing and reconstruction.</returns>
    /// <exception cref="InvalidDataException">A required sequence field is invalid or missing.</exception>
    internal static Av1VideoSequence Read(ReadOnlySpan<byte> payload, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var bits = new MostSignificantBitReader(payload);
        var profile = bits.Read(ThreeBits);
        var still = bits.ReadBit();
        var reduced = bits.ReadBit();
        Av1Syntax.Reject(ref bits, profile != 0, "Managed AV1 video decoding supports Main profile.");
        if (reduced && !still)
        {
            throw new InvalidDataException("An AV1 reduced sequence must be a still picture.");
        }

        ReadOperatingPoint(ref bits, reduced);
        var widthBits = (int)bits.Read(FourBits) + 1;
        var heightBits = (int)bits.Read(FourBits) + 1;
        var size = new ImageSize((int)bits.Read(widthBits) + 1, (int)bits.Read(heightBits) + 1);
        Av1Syntax.Reject(ref bits, !reduced && bits.ReadBit(), "Managed AV1 video decoding does not support coded frame IDs.");
        var superblock = bits.ReadBit() ? LargeSuperblock : SmallSuperblock;
        var tools = ReadTool(ref bits, Av1VideoTools.FilterIntra);
        bits.Skip(1); // Intra-edge filtering does not change DC samples.
        var inter = reduced ? InterOptions.Reduced : ReadInterOptions(ref bits);
        tools |= inter.Tools | ReadPostFilters(ref bits);
        var fullRange = ReadColor(ref bits);
        Av1Syntax.Reject(ref bits, bits.ReadBit(), "Managed AV1 video decoding does not apply film grain.");
        Av1Syntax.Finish(ref bits, cancellationToken);
        return new(size, widthBits, heightBits, superblock, inter.OrderBits, inter.Screen, inter.IntegerMotion, tools, reduced, still, fullRange);
    }

    /// <summary>Reads the timing and layer selectors that precede picture dimensions.</summary>
    /// <param name="bits">The raw sequence syntax.</param>
    /// <param name="reduced">True for a reduced still-picture sequence.</param>
    private static void ReadOperatingPoint(ref MostSignificantBitReader bits, bool reduced)
    {
        if (reduced)
        {
            bits.Skip(FiveBits);
            return;
        }

        if (bits.ReadBit())
        {
            ReadTiming(ref bits);
        }

        var displayDelayPresent = bits.ReadBit();
        Av1Syntax.Reject(ref bits, bits.Read(FiveBits) != 0, "Managed AV1 video decoding supports one operating point.");
        Av1Syntax.Reject(ref bits, bits.Read(LayerBits) != 0, "Managed AV1 video decoding does not select spatial or temporal layers.");
        var level = bits.Read(FiveBits);
        if (level > MaximumLowTierLevel)
        {
            bits.Skip(1);
        }

        if (displayDelayPresent && bits.ReadBit())
        {
            bits.Skip(FourBits);
        }
    }

    /// <summary>Consumes the optional sequence clock; playback timestamps come from the container.</summary>
    /// <param name="bits">The raw timing fields.</param>
    /// <exception cref="InvalidDataException">Timing uses a zero time scale or an invalid UVLC.</exception>
    private static void ReadTiming(ref MostSignificantBitReader bits)
    {
        var ticks = bits.Read(ClockBits);
        var scale = bits.Read(ClockBits);
        if (ticks == 0 || scale == 0)
        {
            throw new InvalidDataException("Invalid AV1 timing clock.");
        }

        if (bits.ReadBit())
        {
            var zeros = bits.ReadUnaryLong();
            if (zeros >= ClockBits || bits.IsOverrun)
            {
                throw new InvalidDataException("Invalid AV1 equal-picture interval.");
            }

            bits.Skip((int)zeros);
        }

        Av1Syntax.Reject(ref bits, bits.ReadBit(), "Managed AV1 video decoding does not use decoder-model timing.");
    }

    /// <summary>Reads flags that govern syntax omitted by the still-picture header.</summary>
    /// <param name="bits">The raw sequence fields.</param>
    /// <returns>The prediction flags and hint widths.</returns>
    private static InterOptions ReadInterOptions(ref MostSignificantBitReader bits)
    {
        var tools = ReadTool(ref bits, Av1VideoTools.InterIntra);
        bits.Skip(1); // Masked compound is only consulted for compound blocks.
        tools |= ReadTool(ref bits, Av1VideoTools.WarpedMotion) | ReadTool(ref bits, Av1VideoTools.DualFilter);
        var hasOrder = bits.ReadBit();
        if (hasOrder)
        {
            bits.Skip(1); // Joint compound is only consulted for compound blocks.
            tools |= ReadTool(ref bits, Av1VideoTools.ReferenceMotion);
        }

        var screen = ReadChoice(ref bits);
        var integer = screen == 0 ? Av1Syntax.SelectPerFrame : ReadChoice(ref bits);
        var orderBits = hasOrder ? (int)bits.Read(ThreeBits) + 1 : 0;
        return new(tools, orderBits, screen, integer);
    }

    /// <summary>Reads the fixed-or-frame-selectable coding of one tool.</summary>
    /// <param name="bits">The raw tool choice.</param>
    /// <returns>The fixed setting or the sentinel for a per-frame decision.</returns>
    private static int ReadChoice(ref MostSignificantBitReader bits) => bits.ReadBit() ? Av1Syntax.SelectPerFrame : (int)bits.Read(1);

    /// <summary>Decodes the header-level post-processing flags.</summary>
    /// <param name="bits">The raw sequence fields.</param>
    /// <returns>The post-processing flags.</returns>
    private static Av1VideoTools ReadPostFilters(ref MostSignificantBitReader bits) =>
        ReadTool(ref bits, Av1VideoTools.SuperResolution) | ReadTool(ref bits, Av1VideoTools.ConstrainedDirectionalEnhancementFilter) | ReadTool(ref bits, Av1VideoTools.Restoration);

    /// <summary>Reads an optional tool into a flags value.</summary>
    /// <param name="bits">The raw flag bit.</param>
    /// <param name="tool">The flag that represents the tool.</param>
    /// <returns>The tool when enabled.</returns>
    private static Av1VideoTools ReadTool(ref MostSignificantBitReader bits, Av1VideoTools tool) => bits.ReadBit() ? tool : Av1VideoTools.None;

    /// <summary>Validates monochrome Main-profile colour syntax without transforming coded luma.</summary>
    /// <param name="bits">The sequence colour fields.</param>
    /// <returns>True for full-range samples.</returns>
    private static bool ReadColor(ref MostSignificantBitReader bits)
    {
        var highBitDepth = bits.ReadBit();
        var mono = bits.ReadBit();
        Av1Syntax.Reject(ref bits, highBitDepth || !mono, "Managed AV1 video decoding supports eight-bit monochrome pictures.");
        if (bits.ReadBit())
        {
            bits.Skip(ColorDescriptionBits);
        }

        return bits.ReadBit();
    }

    /// <summary>Prediction controls conditional on sequence mode.</summary>
    /// <param name="Tools">The optional frame tools.</param>
    /// <param name="OrderBits">The order-hint width.</param>
    /// <param name="Screen">The screen tool setting.</param>
    /// <param name="IntegerMotion">The integer motion setting.</param>
    private readonly record struct InterOptions(Av1VideoTools Tools, int OrderBits, int Screen, int IntegerMotion)
    {
        /// <summary>Gets the inferred controls of a reduced sequence.</summary>
        internal static InterOptions Reduced => new(Av1VideoTools.None, 0, Av1Syntax.SelectPerFrame, Av1Syntax.SelectPerFrame);
    }
}
