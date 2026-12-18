// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using HyperCodecs.Bits;
using HyperCodecs.Images;

namespace HyperCodecs.Video.Av1;

/// <summary>Reads AV1 §5.9 frame syntax for one monochrome superblock.</summary>
internal static class Av1UncompressedHeader
{
    /// <summary>The primary-reference code that selects default decoder state.</summary>
    internal const int PrimaryNone = Av1InterFrame.Count;

    /// <summary>The width of the coded frame type.</summary>
    private const int FrameTypeBits = 2;

    /// <summary>Reads a combined or separate frame header.</summary>
    /// <param name="payload">The frame OBU body.</param>
    /// <param name="sequence">The validated sequence coding options.</param>
    /// <param name="size">The track dimensions.</param>
    /// <param name="references">Live reference metadata, indexed by slot.</param>
    /// <param name="combined">True when a tile immediately follows the header in this OBU.</param>
    /// <param name="cancellationToken">Cancels parsing and validation of padding.</param>
    /// <returns>The decoded header or a show-existing instruction.</returns>
    /// <exception cref="InvalidDataException">The header is malformed or inconsistent with its OBU.</exception>
    internal static Av1VideoFrameHeader Read(
        ReadOnlySpan<byte> payload,
        in Av1VideoSequence sequence,
        ImageSize size,
        ReadOnlySpan<Av1ReferencePicture> references,
        bool combined,
        CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var bits = new MostSignificantBitReader(payload);
        if (!sequence.Reduced && bits.ReadBit())
        {
            if (combined || sequence.Still)
            {
                throw new InvalidDataException("AV1 show-existing requires a separate video frame header.");
            }

            var slot = (int)bits.Read(Av1InterFrame.SlotBits);
            Av1Syntax.Finish(ref bits, cancellationToken);
            return new(default, default, default, slot, 0, 0, 0, false);
        }

        var picture = ReadPicture(ref bits, sequence);
        var control = ReadControls(ref bits, sequence, picture);
        var inter = Av1FrameReferences.Read(ref bits, sequence, picture, control, size, references, out var invalid);
        var defaultCumulativeDistributionFunction = sequence.Reduced || !control.UpdateCumulativeDistributionFunction || bits.ReadBit();
        var tile = Av1FrameFilters.Read(ref bits, sequence, picture, control);
        if (combined)
        {
            tile = tile with { TileOffset = Av1Syntax.AlignToTile(ref bits) };
        }
        else
        {
            Av1Syntax.Finish(ref bits, cancellationToken);
        }

        return new(picture, tile, inter, -1, control.Refresh, invalid, control.OrderHint, defaultCumulativeDistributionFunction);
    }

    /// <summary>Reads the frame type, display state and error-resilience flags.</summary>
    /// <param name="bits">The raw frame syntax after the show-existing flag.</param>
    /// <param name="sequence">The sequence coding options.</param>
    /// <returns>The picture classification.</returns>
    /// <exception cref="InvalidDataException">A still sequence contains a frame that is not a displayed key picture.</exception>
    private static Av1FramePicture ReadPicture(ref MostSignificantBitReader bits, in Av1VideoSequence sequence)
    {
        if (sequence.Reduced)
        {
            return new(Av1FrameKind.Key, true, false, true);
        }

        var kind = (Av1FrameKind)bits.Read(FrameTypeBits);
        var show = bits.ReadBit();
        if (sequence.Still && (kind != Av1FrameKind.Key || !show))
        {
            throw new InvalidDataException("An AV1 still sequence must contain a displayed key picture.");
        }

        var showable = show ? kind != Av1FrameKind.Key : bits.ReadBit();
        var errorResilient = kind == Av1FrameKind.Switch || (kind == Av1FrameKind.Key && show) || bits.ReadBit();
        return new(kind, show, showable, errorResilient);
    }

    /// <summary>Reads tile-state and refresh options before determining frame geometry.</summary>
    /// <param name="bits">The uncompressed frame header.</param>
    /// <param name="sequence">The sequence coding options.</param>
    /// <param name="picture">The picture classification.</param>
    /// <returns>The remaining common frame flags.</returns>
    private static Av1FrameControl ReadControls(ref MostSignificantBitReader bits, in Av1VideoSequence sequence, Av1FramePicture picture)
    {
        var updateCumulativeDistributionFunction = !bits.ReadBit();
        var screen = ReadChoice(ref bits, sequence.ScreenTools);
        var integer = screen && ReadChoice(ref bits, sequence.IntegerMotion);
        var sizeOverride = picture.Kind == Av1FrameKind.Switch || (!sequence.Reduced && bits.ReadBit());
        var hint = (int)bits.Read(sequence.OrderBits);
        var primary = picture.Intra || picture.ErrorResilient ? PrimaryNone : (int)bits.Read(Av1InterFrame.SlotBits);
        var refresh = picture.Kind == Av1FrameKind.Switch || (picture.Kind == Av1FrameKind.Key && picture.Show)
            ? Av1ReferenceState.RefreshAll
            : (int)bits.Read(Av1Syntax.ByteBits);
        return new(hint, refresh, primary, sizeOverride, screen, integer, updateCumulativeDistributionFunction);
    }

    /// <summary>Reads a frame tool flag only when the sequence did not fix it.</summary>
    /// <param name="bits">The raw frame header.</param>
    /// <param name="choice">The sequence-level selector.</param>
    /// <returns>True when the tool is enabled for this frame.</returns>
    private static bool ReadChoice(ref MostSignificantBitReader bits, int choice) => choice == Av1Syntax.SelectPerFrame ? bits.ReadBit() : choice != 0;
}
