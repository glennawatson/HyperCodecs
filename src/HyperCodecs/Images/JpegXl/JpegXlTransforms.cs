// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Images.JpegXl;

/// <summary>Reads and undoes the supported transforms in ISO/IEC 18181-1:2024 clause H.6.</summary>
internal static class JpegXlTransforms
{
    /// <summary>The level 5 limit for Modular transforms.</summary>
    internal const int MaximumTransforms = 8;

    /// <summary>The largest number of channel slots after inserting palette metadata.</summary>
    internal const int MaximumChannels = ImageSize.PixelBytes + MaximumTransforms;

    /// <summary>Gets the channel index base values from Table H.7.</summary>
    private static ReadOnlySpan<int> ChannelBases => [0x00, 0x08, 0x48, 0x448];

    /// <summary>Gets the channel index payload widths from Table H.7.</summary>
    private static ReadOnlySpan<byte> ChannelWidths => [0x03, 0x06, 0x0A, 0x0D];

    /// <summary>Gets the palette entry count base values from Table H.7.</summary>
    private static ReadOnlySpan<int> PaletteBases => [0x00, 0x100, 0x500, 0x1500];

    /// <summary>Gets the palette entry count payload widths from Table H.7.</summary>
    private static ReadOnlySpan<byte> PaletteWidths => [0x08, 0x0A, 0x0C, 0x10];

    /// <summary>Reads the transform list and derives the resulting channel layout under clauses H.2 and H.6.1.</summary>
    /// <param name="bits">The Modular group reader.</param>
    /// <param name="image">The original image dimensions.</param>
    /// <param name="channelCount">The original number of channels.</param>
    /// <param name="channels">The descriptor storage for original and metadata channels.</param>
    /// <param name="transforms">The transform storage.</param>
    /// <param name="cancellationToken">Cancels layout parsing.</param>
    /// <returns>The encoded channel layout and workspace requirements.</returns>
    internal static JpegXlTransformLayout Read(
        ref JpegXlBits bits,
        ImageSize image,
        int channelCount,
        scoped Span<JpegXlChannel> channels,
        scoped Span<JpegXlTransform> transforms,
        CancellationToken cancellationToken)
    {
        channels[..channelCount].Fill(new(image, 0, false));
        var count = ReadCount(ref bits);
        JpegXlHeader.RequireSupported(count <= transforms.Length, "more than eight Modular transforms");
        var extraSamples = 0;
        var metadata = 0;
        for (var index = 0; index < count; index++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var transform = ReadTransform(ref bits);
            JpegXlHeader.RequireSupported(transform.Start >= metadata, "transforms targeting a Modular meta-channel");
            ValidateRange(transform, channelCount);
            transforms[index] = transform;
            if (!transform.Palette)
            {
                continue;
            }

            extraSamples += InsertPalette(transform, channels, ref channelCount);
            metadata++;
        }

        return AssignOffsets(channels[..channelCount], count, extraSamples);
    }

    /// <summary>Applies the inverse transforms in reverse order, as required by clause H.2.</summary>
    /// <param name="transforms">The transforms in encoded order.</param>
    /// <param name="channels">The stored and restored channel descriptors.</param>
    /// <param name="samples">The samples and reversible transform scratch space.</param>
    /// <param name="layout">The encoded layout.</param>
    /// <param name="cancellationToken">Cancels reconstruction.</param>
    internal static void Reverse(
        ReadOnlySpan<JpegXlTransform> transforms,
        Span<JpegXlChannel> channels,
        Span<int> samples,
        JpegXlTransformLayout layout,
        CancellationToken cancellationToken)
    {
        var channelCount = layout.Channels;
        var nextOffset = layout.EncodedSamples;
        for (var index = transforms.Length - 1; index >= 0; index--)
        {
            var transform = transforms[index];
            if (transform.Palette)
            {
                JpegXlPalette.Reverse(transform, channels, samples, ref channelCount, ref nextOffset, cancellationToken);
            }
            else
            {
                JpegXlReversibleColour.Reverse(transform, channels, samples, cancellationToken);
            }
        }
    }

    /// <summary>Reads the transform count from Table H.1.</summary>
    /// <param name="bits">The Modular group reader.</param>
    /// <returns>The number of transforms.</returns>
    private static int ReadCount(ref JpegXlBits bits)
    {
        const int MediumOffset = 2;
        const int MediumBits = 4;
        const int LargeOffset = 18;
        const int LargeBits = 8;
        var selector = (int)bits.Read(JpegXlBits.Selector);
        return selector switch
        {
            0 => 0,
            1 => 1,
            JpegXlBits.Selector => MediumOffset + (int)bits.Read(MediumBits),
            _ => LargeOffset + (int)bits.Read(LargeBits),
        };
    }

    /// <summary>Reads an RCT or palette transform from Table H.7.</summary>
    /// <param name="bits">The Modular group reader.</param>
    /// <returns>The inverse transform parameters.</returns>
    private static JpegXlTransform ReadTransform(ref JpegXlBits bits)
    {
        var kind = bits.Read(JpegXlBits.Selector);
        JpegXlHeader.RequireSupported(kind <= 1, "Squeeze or reserved Modular transforms");
        var selector = (int)bits.Read(JpegXlBits.Selector);
        var start = ChannelBases[selector] + (int)bits.Read(ChannelWidths[selector]);
        return kind == 0
            ? new(start, JpegXlPixels.RedGreenBlueChannels, JpegXlReversibleColour.ReadVariant(ref bits), false)
            : ReadPalette(ref bits, start);
    }

    /// <summary>Reads the parameters of a palette without explicit delta entries.</summary>
    /// <param name="bits">The Modular group reader.</param>
    /// <param name="start">The first affected channel.</param>
    /// <returns>The palette transform.</returns>
    private static JpegXlTransform ReadPalette(ref JpegXlBits bits, int start)
    {
        const int ExtendedChannelsBits = 13;
        const int PredictorBits = 4;
        var count = bits.Read(JpegXlBits.Selector) switch
        {
            0 => 1,
            1 => JpegXlPixels.RedGreenBlueChannels,
            JpegXlBits.Selector => ImageSize.PixelBytes,
            _ => 1 + (int)bits.Read(ExtendedChannelsBits),
        };
        var selector = (int)bits.Read(JpegXlBits.Selector);
        var colours = PaletteBases[selector] + (int)bits.Read(PaletteWidths[selector]);
        JpegXlHeader.RequireSupported(bits.Read(JpegXlBits.Selector) == 0, "explicit delta palettes");
        _ = bits.Read(PredictorBits);
        return new(start, count, colours, true);
    }

    /// <summary>Validates the affected channels before modifying the layout.</summary>
    /// <param name="transform">The transform to apply.</param>
    /// <param name="channels">The number of channels in the current layout.</param>
    /// <exception cref="InvalidDataException">The transform references a nonexistent channel.</exception>
    private static void ValidateRange(JpegXlTransform transform, int channels)
    {
        if (transform.Start > channels - transform.Channels)
        {
            throw new InvalidDataException("A JPEG XL Modular transform references a nonexistent channel.");
        }
    }

    /// <summary>Prepends the palette table and replaces its original channel range with one index channel.</summary>
    /// <param name="transform">The palette transform.</param>
    /// <param name="channels">The descriptors being transformed.</param>
    /// <param name="channelCount">The active descriptor count.</param>
    /// <returns>The number of additional sample slots needed during inversion.</returns>
    private static int InsertPalette(JpegXlTransform transform, Span<JpegXlChannel> channels, ref int channelCount)
    {
        var indexChannel = channels[transform.Start];
        channels[(transform.Start + transform.Channels)..channelCount].CopyTo(channels[(transform.Start + 1)..]);
        channelCount -= transform.Channels - 1;
        channels[..channelCount].CopyTo(channels[1..]);
        channels[0] = new(new(transform.Variant, transform.Channels), 0, true);
        channelCount++;
        return indexChannel.Length * (transform.Channels - 1);
    }

    /// <summary>Allocates a non-overlapping logical sample range to each encoded channel.</summary>
    /// <param name="channels">The channels with their post-transform dimensions.</param>
    /// <param name="count">The number of transforms to reverse.</param>
    /// <param name="extraSamples">The workspace needed while undoing palette transforms.</param>
    /// <returns>The storage and geometry of the Modular group.</returns>
    private static JpegXlTransformLayout AssignOffsets(Span<JpegXlChannel> channels, int count, int extraSamples)
    {
        var samples = 0;
        var widest = 0;
        foreach (ref var channel in channels)
        {
            channel = channel with { Offset = samples };
            samples += channel.Length;
            widest = Math.Max(widest, channel.Size.Width);
        }

        return new(channels.Length, count, samples, samples + extraSamples, widest);
    }
}
