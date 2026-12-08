// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Runtime.CompilerServices;
using HyperCodecs.Bits;
using HyperCodecs.Images;
using HyperCodecs.Images.Avif;

namespace HyperCodecs.Video.Av1;

/// <summary>Reads reference selection and dimensions for an AV1 single-tile decoder.</summary>
internal static class Av1FrameReferences
{
    /// <summary>The alternate render dimensions' field width.</summary>
    private const int RenderBits = 16;

    /// <summary>The fixed interpolation filter field width.</summary>
    private const int InterpolationBits = 2;

    /// <summary>Reads reference indices, geometry, and the fields affecting motion syntax.</summary>
    /// <param name="bits">The raw uncompressed frame header.</param>
    /// <param name="sequence">The sequence coding options.</param>
    /// <param name="picture">The picture classification.</param>
    /// <param name="control">Frame reference and picture flags.</param>
    /// <param name="size">The track dimensions.</param>
    /// <param name="references">Live references in slot order.</param>
    /// <param name="invalid">Receives the mask of slots invalidated by different reference hints.</param>
    /// <returns>The inter prediction header, or the default value for an intra picture.</returns>
    internal static Av1InterFrame Read(
        ref MostSignificantBitReader bits,
        in Av1VideoSequence sequence,
        Av1FramePicture picture,
        Av1FrameControl control,
        ImageSize size,
        ReadOnlySpan<Av1ReferencePicture> references,
        out int invalid)
    {
        invalid = ReadInvalidSlotMask(ref bits, sequence, picture, control, references);
        if (picture.Intra)
        {
            ReadGeometry(ref bits, sequence, control.SizeOverride, size);
            Av1Syntax.Reject(ref bits, control.ScreenTools && bits.ReadBit(), "Managed AV1 video decoding does not implement intra block copy.");
            return default;
        }

        var selected = ReadSlots(ref bits, sequence, references, invalid);
        CheckPrimary(control, selected, references);
        var inherited = control.SizeOverride && !picture.ErrorResilient && ReadsSizeFromReference(ref bits);
        if (!inherited)
        {
            ReadGeometry(ref bits, sequence, control.SizeOverride, size);
        }
        else
        {
            RejectSuperResolution(ref bits, sequence);
        }

        return ReadMotion(ref bits, sequence, picture, control, selected, references);
    }

    /// <summary>Consumes explicit reference hints from an error-resilient picture.</summary>
    /// <param name="bits">The uncompressed frame header.</param>
    /// <param name="sequence">The sequence order-hint width.</param>
    /// <param name="picture">The picture classification.</param>
    /// <param name="control">The refresh mask.</param>
    /// <param name="references">Live references in slot order.</param>
    /// <returns>The mask of slots with conflicting hints.</returns>
    private static int ReadInvalidSlotMask(
        ref MostSignificantBitReader bits,
        in Av1VideoSequence sequence,
        Av1FramePicture picture,
        Av1FrameControl control,
        ReadOnlySpan<Av1ReferencePicture> references)
    {
        if (sequence.OrderBits == 0 || !picture.ErrorResilient || (picture.Intra && control.Refresh == Av1ReferenceState.RefreshAll))
        {
            return 0;
        }

        var invalid = 0;
        for (var slot = 0; slot < references.Length; slot++)
        {
            if ((int)bits.Read(sequence.OrderBits) != references[slot].OrderHint)
            {
                invalid |= 1 << slot;
            }
        }

        return invalid;
    }

    /// <summary>Reads the slot indices for the seven named references.</summary>
    /// <param name="bits">The uncompressed frame header.</param>
    /// <param name="sequence">The sequence coding options.</param>
    /// <param name="references">Live references in slot order.</param>
    /// <param name="invalid">The mask of invalidated slots for this picture.</param>
    /// <returns>The packed slot indices.</returns>
    /// <exception cref="InvalidDataException">The frame names a missing reference.</exception>
    private static uint ReadSlots(ref MostSignificantBitReader bits, in Av1VideoSequence sequence, ReadOnlySpan<Av1ReferencePicture> references, int invalid)
    {
        Av1Syntax.Reject(ref bits, sequence.OrderBits != 0 && bits.ReadBit(), "Managed AV1 video decoding requires explicit reference indices.");
        uint selected = 0;
        for (var index = 0; index < Av1InterFrame.Count; index++)
        {
            var slot = bits.Read(Av1InterFrame.SlotBits);
            if (references[(int)slot].Buffer == 0 || (invalid & (1 << (int)slot)) != 0)
            {
                throw new InvalidDataException("AV1 inter picture requires an unavailable reference.");
            }

            selected |= slot << (index * Av1InterFrame.SlotBits);
        }

        return selected;
    }

    /// <summary>Checks that a primary reference does not require unstored adaptive state.</summary>
    /// <param name="control">The primary reference selection.</param>
    /// <param name="selected">The seven packed slot indices.</param>
    /// <param name="references">Live references in slot order.</param>
    /// <exception cref="NotSupportedException">The primary reference supplies adapted probabilities.</exception>
    private static void CheckPrimary(Av1FrameControl control, uint selected, ReadOnlySpan<Av1ReferencePicture> references)
    {
        var inter = new Av1InterFrame { References = selected };
        if (control.Primary != Av1UncompressedHeader.PrimaryNone && !references[inter.GetSlot(control.Primary)].DefaultCumulativeDistributionFunction)
        {
            throw new NotSupportedException("Managed AV1 video decoding cannot import adapted primary-reference CDFs.");
        }
    }

    /// <summary>Checks whether all coded dimensions were inferred from a named reference.</summary>
    /// <param name="bits">The frame size with references syntax.</param>
    /// <returns>True when the frame inherits the dimensions of an available picture.</returns>
    private static bool ReadsSizeFromReference(ref MostSignificantBitReader bits)
    {
        for (var index = 0; index < Av1InterFrame.Count; index++)
        {
            if (bits.ReadBit())
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>Reads coded and display dimensions and checks the single-superblock layout.</summary>
    /// <param name="bits">The raw dimension bits.</param>
    /// <param name="sequence">The sequence maximum dimensions.</param>
    /// <param name="sizeOverride">True when the picture sends different coded dimensions.</param>
    /// <param name="size">The expected track dimensions.</param>
    private static void ReadGeometry(ref MostSignificantBitReader bits, in Av1VideoSequence sequence, bool sizeOverride, ImageSize size)
    {
        var coded = sizeOverride
            ? new ImageSize((int)bits.Read(sequence.WidthBits) + 1, (int)bits.Read(sequence.HeightBits) + 1)
            : sequence.Size;
        var fixedSize = coded == size && Av1StillBlock.GetSquareBlockSize(Av1StillBlock.Pad(coded)) != 0;
        Av1Syntax.Reject(ref bits, !fixedSize, "Managed AV1 video decoding requires fixed dimensions in a single square prediction block.");
        RejectSuperResolution(ref bits, sequence);
        if (!bits.ReadBit())
        {
            return;
        }

        var render = new ImageSize((int)bits.Read(RenderBits) + 1, (int)bits.Read(RenderBits) + 1);
        Av1Syntax.Reject(ref bits, render != coded, "Managed AV1 video decoding does not rescale render dimensions.");
    }

    /// <summary>Checks the optional frame resizing flag.</summary>
    /// <param name="bits">The raw super-resolution field.</param>
    /// <param name="sequence">The sequence tool flags.</param>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static void RejectSuperResolution(ref MostSignificantBitReader bits, in Av1VideoSequence sequence) =>
        Av1Syntax.Reject(ref bits, (sequence.Tools & Av1VideoTools.SuperResolution) != 0 && bits.ReadBit(), "Managed AV1 video decoding does not implement super-resolution.");

    /// <summary>Reads motion precision and validates which motion fields are needed.</summary>
    /// <param name="bits">The raw motion fields.</param>
    /// <param name="sequence">The sequence tool flags.</param>
    /// <param name="picture">The frame type and independence flags.</param>
    /// <param name="control">The integer-motion flag.</param>
    /// <param name="selected">The seven packed reference slots.</param>
    /// <param name="references">The validated reference slots.</param>
    /// <returns>The motion and reference settings.</returns>
    private static Av1InterFrame ReadMotion(
        ref MostSignificantBitReader bits,
        in Av1VideoSequence sequence,
        Av1FramePicture picture,
        Av1FrameControl control,
        uint selected,
        ReadOnlySpan<Av1ReferencePicture> references)
    {
        var highPrecision = !control.IntegerMotion && bits.ReadBit();
        var switchableFilter = bits.ReadBit();
        if (!switchableFilter)
        {
            bits.Skip(InterpolationBits); // Whole-pixel vectors do not use the interpolation kernel.
        }

        bits.Skip(1); // A single block has no causal overlappable neighbours.
        var projection = !picture.ErrorResilient && (sequence.Tools & Av1VideoTools.ReferenceMotion) != 0 && bits.ReadBit();
        var inter = new Av1InterFrame(selected, control.IntegerMotion, highPrecision, switchableFilter, projection);
        Av1Syntax.Reject(ref bits, projection && HasInterReference(inter, references), "Managed AV1 video decoding does not project motion fields from inter references.");
        return inter;
    }

    /// <summary>Tests whether temporal motion projection may find a non-intra reference picture.</summary>
    /// <param name="inter">The packed named references.</param>
    /// <param name="references">The validated reference slots.</param>
    /// <returns>Whether a named picture was inter coded.</returns>
    private static bool HasInterReference(Av1InterFrame inter, ReadOnlySpan<Av1ReferencePicture> references)
    {
        // AV1 §7.9.2 skips motion projection from key and intra-only references.
        for (var index = 0; index < Av1InterFrame.Count; index++)
        {
            if (references[inter.GetSlot(index)].Kind is Av1FrameKind.Inter or Av1FrameKind.Switch)
            {
                return true;
            }
        }

        return false;
    }
}
