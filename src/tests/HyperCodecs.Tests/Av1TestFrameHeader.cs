// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using HyperCodecs.Video.Av1;

namespace HyperCodecs.Tests;

/// <summary>Writes an AV1 frame header for the single-block monochrome subset, with every field a test may need to set or break.</summary>
/// <param name="sequence">The sequence the header belongs to, which decides which optional fields are present.</param>
internal sealed class Av1TestFrameHeader(Av1VideoSequence sequence)
{
    /// <summary>The number of reference slots.</summary>
    private const int Slots = 8;

    /// <summary>The number of named references of an inter frame.</summary>
    private const int Named = 7;

    /// <summary>The width of a slot index.</summary>
    private const int SlotBits = 3;

    /// <summary>The width of the frame type.</summary>
    private const int KindBits = 2;

    /// <summary>The width of the refresh mask.</summary>
    private const int RefreshBits = 8;

    /// <summary>The width of a render dimension.</summary>
    private const int RenderBits = 16;

    /// <summary>The width of a loop filter level pair.</summary>
    private const int LevelBits = 12;

    /// <summary>The width of the base quantizer.</summary>
    private const int QuantizerBits = 8;

    /// <summary>The width of a signed delta.</summary>
    private const int DeltaBits = 7;

    /// <summary>The width of the sharpness field.</summary>
    private const int SharpnessBits = 3;

    /// <summary>The number of loop filter delta flags.</summary>
    private const int FilterDeltaFlags = 10;

    /// <summary>The width of a restoration type.</summary>
    private const int RestorationBits = 2;

    /// <summary>The width of the strength count and damping fields.</summary>
    private const int CdefOptionBits = 2;

    /// <summary>The width of the combined filter strengths.</summary>
    private const int CdefStrengthBits = 6;

    /// <summary>The width of the interpolation filter field.</summary>
    private const int InterpolationBits = 2;

    /// <summary>Gets or sets a value indicating whether the header shows an existing slot.</summary>
    internal bool ShowExisting { get; set; }

    /// <summary>Gets or sets the slot to show.</summary>
    internal int ExistingSlot { get; set; }

    /// <summary>Gets or sets the frame type.</summary>
    internal Av1FrameKind Kind { get; set; }

    /// <summary>Gets or sets a value indicating whether the frame is displayed.</summary>
    internal bool Show { get; set; } = true;

    /// <summary>Gets or sets a value indicating whether a hidden frame may be shown later.</summary>
    internal bool Showable { get; set; }

    /// <summary>Gets or sets a value indicating whether the frame is error resilient where that is signalled.</summary>
    internal bool ErrorResilient { get; set; }

    /// <summary>Gets or sets a value indicating whether adaptation is switched off.</summary>
    internal bool DisableCdfUpdate { get; set; } = true;

    /// <summary>Gets or sets the screen content flag where the sequence leaves it to the frame.</summary>
    internal bool ScreenTools { get; set; }

    /// <summary>Gets or sets the integer motion flag where the sequence leaves it to the frame.</summary>
    internal bool IntegerMotion { get; set; }

    /// <summary>Gets or sets a value indicating whether the frame size is overridden.</summary>
    internal bool SizeOverride { get; set; }

    /// <summary>Gets or sets the order hint.</summary>
    internal int OrderHint { get; set; }

    /// <summary>Gets or sets the primary reference.</summary>
    internal int Primary { get; set; }

    /// <summary>Gets or sets the refresh mask.</summary>
    internal int Refresh { get; set; }

    /// <summary>Gets the order hints of the slots written by an error resilient frame.</summary>
    internal int[] SlotHints { get; } = new int[Slots];

    /// <summary>Gets or sets the overridden coded width.</summary>
    internal int Width { get; set; }

    /// <summary>Gets or sets the overridden coded height.</summary>
    internal int Height { get; set; }

    /// <summary>Gets or sets a value indicating whether the frame uses super-resolution.</summary>
    internal bool SuperResolution { get; set; }

    /// <summary>Gets or sets a value indicating whether render dimensions differ.</summary>
    internal bool RenderDifferent { get; set; }

    /// <summary>Gets or sets the render dimension written when render dimensions differ.</summary>
    internal int RenderSide { get; set; }

    /// <summary>Gets or sets a value indicating whether intra block copy is allowed.</summary>
    internal bool IntraBlockCopy { get; set; }

    /// <summary>Gets or sets a value indicating whether references use short signalling.</summary>
    internal bool ShortSignaling { get; set; }

    /// <summary>Gets the slot of each named reference.</summary>
    internal int[] References { get; } = new int[Named];

    /// <summary>Gets or sets the number of named references whose size flags are zero before the first set one, or negative for none.</summary>
    internal int InheritAt { get; set; } = -1;

    /// <summary>Gets or sets a value indicating whether high precision motion is on.</summary>
    internal bool HighPrecision { get; set; }

    /// <summary>Gets or sets a value indicating whether the interpolation filter is switchable.</summary>
    internal bool Switchable { get; set; } = true;

    /// <summary>Gets or sets a value indicating whether motion fields are projected.</summary>
    internal bool ReferenceMotion { get; set; }

    /// <summary>Gets or sets a value indicating whether the end of frame update is disabled.</summary>
    internal bool DisableFrameEndUpdate { get; set; }

    /// <summary>Gets or sets the base quantizer.</summary>
    internal int Quantizer { get; set; }

    /// <summary>Gets or sets a value indicating whether a quantizer delta is present.</summary>
    internal bool QuantizerDelta { get; set; }

    /// <summary>Gets or sets a value indicating whether quantizer matrices are used.</summary>
    internal bool QuantizerMatrix { get; set; }

    /// <summary>Gets or sets a value indicating whether segmentation is enabled.</summary>
    internal bool Segmentation { get; set; }

    /// <summary>Gets or sets a value indicating whether per block quantizer deltas are present.</summary>
    internal bool BlockDelta { get; set; }

    /// <summary>Gets or sets the pair of loop filter levels.</summary>
    internal int FilterLevels { get; set; }

    /// <summary>Gets or sets a value indicating whether loop filter deltas are enabled.</summary>
    internal bool FilterDeltaEnabled { get; set; }

    /// <summary>Gets or sets a value indicating whether loop filter deltas are updated.</summary>
    internal bool FilterDeltaUpdate { get; set; }

    /// <summary>Gets or sets the pattern of filter delta flags that carry a value.</summary>
    internal int FilterDeltaPattern { get; set; }

    /// <summary>Gets or sets the CDEF strength count and damping flags value.</summary>
    internal int CdefBits { get; set; }

    /// <summary>Gets or sets the CDEF strength value.</summary>
    internal int CdefStrength { get; set; }

    /// <summary>Gets or sets the CDEF strength count that is not zero.</summary>
    internal int CdefCount { get; set; }

    /// <summary>Gets or sets the loop restoration type.</summary>
    internal int Restoration { get; set; }

    /// <summary>Gets or sets a value indicating whether transform sizes are selected per block.</summary>
    internal bool TransformSelect { get; set; }

    /// <summary>Gets or sets a value indicating whether compound reference selection is on.</summary>
    internal bool ReferenceSelect { get; set; }

    /// <summary>Gets or sets the index of the reference whose global motion flag is set, or negative for none.</summary>
    internal int GlobalMotionAt { get; set; } = -1;

    /// <summary>Gets or sets a value indicating whether the padding after a combined header holds a one bit.</summary>
    internal bool DirtyAlignment { get; set; }

    /// <summary>Gets or sets a value indicating whether the header ends before its last fields.</summary>
    internal bool Truncate { get; set; }

    /// <summary>Writes the header.</summary>
    /// <param name="combined">Whether the header sits in a frame OBU with its tile.</param>
    /// <returns>The header bytes.</returns>
    internal byte[] Build(bool combined)
    {
        var bits = new H264BitWriter();
        if (WriteShowExisting(bits))
        {
            return bits.FinishWithStopBit();
        }

        var intra = Kind is Av1FrameKind.Key or Av1FrameKind.IntraOnly;
        var resilient = WritePicture(bits);
        WriteControls(bits, intra, resilient);
        WriteReferences(bits, intra, resilient);
        if (Truncate)
        {
            return bits.ToArray().AsSpan(0, 1).ToArray();
        }

        WriteFilters(bits, intra, resilient);
        return Finish(bits, combined);
    }

    /// <summary>Writes the show-existing flag and its slot.</summary>
    /// <param name="bits">The bit writer.</param>
    /// <returns>Whether the header is a complete show-existing header.</returns>
    private bool WriteShowExisting(H264BitWriter bits)
    {
        if (sequence.Reduced)
        {
            return false;
        }

        bits.WriteFlag(ShowExisting);
        if (ShowExisting)
        {
            bits.WriteBits((uint)ExistingSlot, SlotBits);
        }

        return ShowExisting;
    }

    /// <summary>Ends the header with trailing bits or alignment.</summary>
    /// <param name="bits">The bit writer.</param>
    /// <param name="combined">Whether the header sits in a frame OBU with its tile.</param>
    /// <returns>The header bytes.</returns>
    private byte[] Finish(H264BitWriter bits, bool combined)
    {
        if (!combined)
        {
            return bits.FinishWithStopBit();
        }

        if (DirtyAlignment && !bits.IsAligned)
        {
            bits.WriteFlag(true);
        }

        bits.AlignWithZeros();
        return bits.ToArray();
    }

    /// <summary>Writes the frame type, display and error resilience fields.</summary>
    /// <param name="bits">The bit writer.</param>
    /// <returns>Whether the frame is error resilient.</returns>
    private bool WritePicture(H264BitWriter bits)
    {
        if (sequence.Reduced)
        {
            return true;
        }

        bits.WriteBits((uint)Kind, KindBits);
        bits.WriteFlag(Show);
        if (!Show)
        {
            bits.WriteFlag(Showable);
        }

        if (Kind == Av1FrameKind.Switch || (Kind == Av1FrameKind.Key && Show))
        {
            return true;
        }

        bits.WriteFlag(ErrorResilient);
        return ErrorResilient;
    }

    /// <summary>Gets a value indicating whether screen content tools are on for the frame.</summary>
    /// <returns>Whether the screen content tools are on.</returns>
    private bool ScreenOn() => sequence.ScreenTools == Av1Syntax.SelectPerFrame ? ScreenTools : sequence.ScreenTools != 0;

    /// <summary>Gets a value indicating whether integer motion is on for the frame.</summary>
    /// <returns>Whether integer motion is on.</returns>
    private bool IntegerOn() => sequence.IntegerMotion == Av1Syntax.SelectPerFrame ? IntegerMotion : sequence.IntegerMotion != 0;

    /// <summary>Writes the adaptation, screen content, size override, order hint, primary reference and refresh fields.</summary>
    /// <param name="bits">The bit writer.</param>
    /// <param name="intra">Whether the frame uses intra syntax.</param>
    /// <param name="resilient">Whether the frame is error resilient.</param>
    private void WriteControls(H264BitWriter bits, bool intra, bool resilient)
    {
        WriteToolFlags(bits);
        bits.WriteBits((uint)OrderHint, sequence.OrderBits);
        if (!intra && !resilient)
        {
            bits.WriteBits((uint)Primary, SlotBits);
        }

        var refreshAll = Kind == Av1FrameKind.Switch || (Kind == Av1FrameKind.Key && Show);
        if (!refreshAll)
        {
            bits.WriteBits((uint)Refresh, RefreshBits);
        }

        WriteSlotHints(bits, intra && (refreshAll || Refresh == Av1ReferenceState.RefreshAll), resilient);
    }

    /// <summary>Writes the adaptation, screen content, integer motion and size override flags.</summary>
    /// <param name="bits">The bit writer.</param>
    private void WriteToolFlags(H264BitWriter bits)
    {
        bits.WriteFlag(DisableCdfUpdate);
        if (sequence.ScreenTools == Av1Syntax.SelectPerFrame)
        {
            bits.WriteFlag(ScreenTools);
        }

        if (ScreenOn() && sequence.IntegerMotion == Av1Syntax.SelectPerFrame)
        {
            bits.WriteFlag(IntegerMotion);
        }

        if (Kind != Av1FrameKind.Switch && !sequence.Reduced)
        {
            bits.WriteFlag(SizeOverride);
        }
    }

    /// <summary>Writes the order hint of every slot when the frame has to repeat them.</summary>
    /// <param name="bits">The bit writer.</param>
    /// <param name="intraRefreshAll">Whether the frame is an intra frame that refreshes every slot.</param>
    /// <param name="resilient">Whether the frame is error resilient.</param>
    private void WriteSlotHints(H264BitWriter bits, bool intraRefreshAll, bool resilient)
    {
        if (sequence.OrderBits == 0 || !resilient || intraRefreshAll)
        {
            return;
        }

        foreach (var hint in SlotHints)
        {
            bits.WriteBits((uint)hint, sequence.OrderBits);
        }
    }

    /// <summary>Writes the size and reference fields, and the end of frame update flag.</summary>
    /// <param name="bits">The bit writer.</param>
    /// <param name="intra">Whether the frame uses intra syntax.</param>
    /// <param name="resilient">Whether the frame is error resilient.</param>
    private void WriteReferences(H264BitWriter bits, bool intra, bool resilient)
    {
        if (intra)
        {
            WriteGeometry(bits);
            if (ScreenOn())
            {
                bits.WriteFlag(IntraBlockCopy);
            }
        }
        else
        {
            WriteInterReferences(bits, resilient);
        }

        if (!sequence.Reduced && !DisableCdfUpdate)
        {
            bits.WriteFlag(DisableFrameEndUpdate);
        }
    }

    /// <summary>Writes the coded size, super-resolution and render size fields.</summary>
    /// <param name="bits">The bit writer.</param>
    private void WriteGeometry(H264BitWriter bits)
    {
        if (SizeOverride || Kind == Av1FrameKind.Switch)
        {
            bits.WriteBits((uint)(Width - 1), sequence.WidthBits);
            bits.WriteBits((uint)(Height - 1), sequence.HeightBits);
        }

        WriteSuperResolution(bits);
        bits.WriteFlag(RenderDifferent);
        if (!RenderDifferent)
        {
            return;
        }

        bits.WriteBits((uint)(RenderSide - 1), RenderBits);
        bits.WriteBits((uint)(RenderSide - 1), RenderBits);
    }

    /// <summary>Writes the super-resolution flag when the sequence allows it.</summary>
    /// <param name="bits">The bit writer.</param>
    private void WriteSuperResolution(H264BitWriter bits)
    {
        if ((sequence.Tools & Av1VideoTools.SuperResolution) == 0)
        {
            return;
        }

        bits.WriteFlag(SuperResolution);
    }

    /// <summary>Writes the reference selection, size inheritance and motion fields of an inter frame.</summary>
    /// <param name="bits">The bit writer.</param>
    /// <param name="resilient">Whether the frame is error resilient.</param>
    private void WriteInterReferences(H264BitWriter bits, bool resilient)
    {
        if (sequence.OrderBits != 0)
        {
            bits.WriteFlag(ShortSignaling);
        }

        foreach (var slot in References)
        {
            bits.WriteBits((uint)slot, SlotBits);
        }

        if (((SizeOverride || Kind == Av1FrameKind.Switch) && !resilient) && WriteInheritance(bits))
        {
            WriteSuperResolution(bits);
        }
        else
        {
            WriteGeometry(bits);
        }

        WriteMotion(bits, resilient);
    }

    /// <summary>Writes the motion precision, interpolation and projection fields.</summary>
    /// <param name="bits">The bit writer.</param>
    /// <param name="resilient">Whether the frame is error resilient.</param>
    private void WriteMotion(H264BitWriter bits, bool resilient)
    {
        if (!IntegerOn())
        {
            bits.WriteFlag(HighPrecision);
        }

        bits.WriteFlag(Switchable);
        if (!Switchable)
        {
            bits.WriteBits(0, InterpolationBits);
        }

        bits.WriteFlag(false);
        if (!resilient && (sequence.Tools & Av1VideoTools.ReferenceMotion) != 0)
        {
            bits.WriteFlag(ReferenceMotion);
        }
    }

    /// <summary>Writes the size inheritance flags.</summary>
    /// <param name="bits">The bit writer.</param>
    /// <returns>Whether the size is inherited from a reference.</returns>
    private bool WriteInheritance(H264BitWriter bits)
    {
        for (var index = 0; index < Named; index++)
        {
            var found = index == InheritAt;
            bits.WriteFlag(found);
            if (found)
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>Writes the quantizer, filter and transform fields. Fields after one that the reader refuses are written anyway and never read.</summary>
    /// <param name="bits">The bit writer.</param>
    /// <param name="intra">Whether the frame uses intra syntax.</param>
    /// <param name="resilient">Whether the frame is error resilient.</param>
    private void WriteFilters(H264BitWriter bits, bool intra, bool resilient)
    {
        bits.WriteFlag(false);
        bits.WriteBits((uint)Quantizer, QuantizerBits);
        bits.WriteFlag(QuantizerDelta);
        if (QuantizerDelta)
        {
            bits.WriteBits(1, DeltaBits);
        }

        bits.WriteFlag(QuantizerMatrix);
        bits.WriteFlag(Segmentation);
        if (Quantizer != 0)
        {
            bits.WriteFlag(BlockDelta);
            WriteLossyTools(bits);
        }

        WriteTail(bits, intra, resilient);
    }

    /// <summary>Writes the loop filter, CDEF, restoration and transform mode fields of a lossy frame.</summary>
    /// <param name="bits">The bit writer.</param>
    private void WriteLossyTools(H264BitWriter bits)
    {
        bits.WriteBits((uint)FilterLevels, LevelBits);
        bits.WriteBits(0, SharpnessBits);
        bits.WriteFlag(FilterDeltaEnabled);
        if (FilterDeltaEnabled)
        {
            WriteFilterDeltas(bits);
        }

        if ((sequence.Tools & Av1VideoTools.ConstrainedDirectionalEnhancementFilter) != 0)
        {
            bits.WriteBits(0, CdefOptionBits);
            bits.WriteBits((uint)CdefCount, CdefOptionBits);
            bits.WriteBits((uint)CdefStrength, CdefStrengthBits);
        }

        if ((sequence.Tools & Av1VideoTools.Restoration) != 0)
        {
            bits.WriteBits((uint)Restoration, RestorationBits);
        }

        bits.WriteFlag(TransformSelect);
    }

    /// <summary>Writes the update flag and the loop filter delta values.</summary>
    /// <param name="bits">The bit writer.</param>
    private void WriteFilterDeltas(H264BitWriter bits)
    {
        bits.WriteFlag(FilterDeltaUpdate);
        for (var flag = 0; FilterDeltaUpdate && flag < FilterDeltaFlags; flag++)
        {
            var present = ((FilterDeltaPattern >> flag) & 1) != 0;
            bits.WriteFlag(present);
            if (present)
            {
                bits.WriteBits(0, DeltaBits);
            }
        }
    }

    /// <summary>Writes the compound selection, warped motion, transform set and global motion fields.</summary>
    /// <param name="bits">The bit writer.</param>
    /// <param name="intra">Whether the frame uses intra syntax.</param>
    /// <param name="resilient">Whether the frame is error resilient.</param>
    private void WriteTail(H264BitWriter bits, bool intra, bool resilient)
    {
        if (!intra)
        {
            bits.WriteFlag(ReferenceSelect);
            if ((sequence.Tools & Av1VideoTools.WarpedMotion) != 0 && !resilient)
            {
                bits.WriteFlag(false);
            }
        }

        bits.WriteFlag(false);
        if (intra)
        {
            return;
        }

        for (var reference = 0; reference < Named; reference++)
        {
            bits.WriteFlag(reference == GlobalMotionAt);
        }
    }
}
