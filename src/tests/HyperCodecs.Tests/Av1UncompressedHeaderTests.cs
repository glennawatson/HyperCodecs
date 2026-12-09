// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using HyperCodecs.Video.Av1;

namespace HyperCodecs.Tests;

/// <summary>Checks that the AV1 frame header reader accepts every legal header of the supported subset and rejects each damaged or unsupported one.</summary>
public sealed class Av1UncompressedHeaderTests
{
    /// <summary>The wire value of a key frame.</summary>
    private const int KeyKind = 0;

    /// <summary>The wire value of an inter frame.</summary>
    private const int InterKind = 1;

    /// <summary>The wire value of an intra-only frame.</summary>
    private const int IntraOnlyKind = 2;

    /// <summary>The named reference whose size the frame inherits.</summary>
    private const int InheritedReference = 2;

    /// <summary>The side of the coded picture.</summary>
    private const int Side = 16;

    /// <summary>The width of the size override fields.</summary>
    private const int SizeBits = 8;

    /// <summary>The slot used by show-existing headers.</summary>
    private const int ExistingSlot = 5;

    /// <summary>The order hint width of sequences that use order hints.</summary>
    private const int OrderBits = 3;

    /// <summary>The order hint of the stored reference pictures.</summary>
    private const int StoredHint = 2;

    /// <summary>The number of reference slots.</summary>
    private const int SlotCount = 8;

    /// <summary>The slot that holds a stored picture.</summary>
    private const int StoredSlot = 1;

    /// <summary>A coded side that differs from the track.</summary>
    private const int OtherSide = 32;

    /// <summary>Checks that a shown key frame refreshes every slot, in a combined and in a separate header.</summary>
    /// <param name="combined">Whether the header sits in a frame OBU.</param>
    /// <param name="cancellationToken">Cancels parsing.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(true)]
    [Arguments(false)]
    public async Task Read_ShownKeyframe_RefreshesEverySlot(bool combined, CancellationToken cancellationToken)
    {
        var sequence = Sequence();
        var header = Parse(new(sequence), sequence, combined, cancellationToken);
        await Assert.That(header.Existing).IsEqualTo(-1);
        await Assert.That(header.Refresh).IsEqualTo(Av1ReferenceState.RefreshAll);
        await Assert.That(header.Invalidate).IsEqualTo(0);
        await Assert.That(header.Picture.Intra).IsTrue();
        await Assert.That(header.Tile.TileOffset > 0).IsEqualTo(combined);
    }

    /// <summary>Checks that a show-existing header names its slot when it stands alone.</summary>
    /// <param name="cancellationToken">Cancels parsing.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Read_ShowExisting_NamesTheSlot(CancellationToken cancellationToken)
    {
        var sequence = Sequence();
        var header = Parse(new(sequence) { ShowExisting = true, ExistingSlot = ExistingSlot }, sequence, combined: false, cancellationToken);
        await Assert.That(header.Existing).IsEqualTo(ExistingSlot);
    }

    /// <summary>Checks that show-existing inside a frame OBU, or in a still sequence, is refused.</summary>
    /// <param name="still">Whether the sequence is a still picture.</param>
    /// <param name="combined">Whether the header sits in a frame OBU.</param>
    /// <param name="cancellationToken">Cancels parsing.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(false, true)]
    [Arguments(true, false)]
    public async Task Read_ShowExistingWhereNotAllowed_ThrowsInvalidData(bool still, bool combined, CancellationToken cancellationToken)
    {
        var sequence = Sequence(still: still);
        var header = new Av1TestFrameHeader(sequence) { ShowExisting = true };
        await Assert.That(() => Parse(header, sequence, combined, cancellationToken)).Throws<InvalidDataException>();
    }

    /// <summary>Checks the reduced header of a still picture.</summary>
    /// <param name="cancellationToken">Cancels parsing.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Read_ReducedSequence_ReadsAKeyPicture(CancellationToken cancellationToken)
    {
        var sequence = Sequence(reduced: true, still: true);
        var header = Parse(new(sequence), sequence, combined: true, cancellationToken);
        await Assert.That(header.Picture.Kind).IsEqualTo(Av1FrameKind.Key);
        await Assert.That(header.Picture.Show).IsTrue();
    }

    /// <summary>Checks that a still sequence refuses frames that are not displayed key pictures.</summary>
    /// <param name="kind">The frame type.</param>
    /// <param name="show">Whether the frame is displayed.</param>
    /// <param name="cancellationToken">Cancels parsing.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(InterKind, true)]
    [Arguments(KeyKind, false)]
    public async Task Read_StillSequenceWithOtherFrames_ThrowsInvalidData(int kind, bool show, CancellationToken cancellationToken)
    {
        var sequence = Sequence(still: true);
        var header = new Av1TestFrameHeader(sequence) { Kind = (Av1FrameKind)kind, Show = show };
        await Assert.That(() => Parse(header, sequence, combined: true, cancellationToken)).Throws<InvalidDataException>();
    }

    /// <summary>Checks hidden and intra-only key pictures and the flags they carry.</summary>
    /// <param name="kind">The frame type.</param>
    /// <param name="show">Whether the frame is displayed.</param>
    /// <param name="cancellationToken">Cancels parsing.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(KeyKind, false)]
    [Arguments(IntraOnlyKind, true)]
    [Arguments(IntraOnlyKind, false)]
    public async Task Read_HiddenOrIntraOnlyPictures_ReadTheirRefreshMask(int kind, bool show, CancellationToken cancellationToken)
    {
        const int Mask = 0x24;
        var sequence = Sequence();
        var header = Parse(new(sequence) { Kind = (Av1FrameKind)kind, Show = show, Showable = true, Refresh = Mask }, sequence, combined: true, cancellationToken);
        await Assert.That(header.Refresh).IsEqualTo(Mask);
        await Assert.That(header.Picture.Show).IsEqualTo(show);
    }

    /// <summary>Checks that per frame screen tools and integer motion are read, and that intra block copy is refused.</summary>
    /// <param name="cancellationToken">Cancels parsing.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Read_PerFrameScreenTools_AreReadAndIntraBlockCopyRefused(CancellationToken cancellationToken)
    {
        var sequence = Sequence(screen: Av1Syntax.SelectPerFrame, integer: Av1Syntax.SelectPerFrame);
        var allowed = new Av1TestFrameHeader(sequence) { ScreenTools = true, IntegerMotion = true };
        await Assert.That(Parse(allowed, sequence, combined: true, cancellationToken).Tile.ScreenTools).IsTrue();
        var copy = new Av1TestFrameHeader(sequence) { ScreenTools = true, IntraBlockCopy = true };
        await Assert.That(() => Parse(copy, sequence, combined: true, cancellationToken)).Throws<NotSupportedException>();
    }

    /// <summary>Checks the coded size rules: a size override that matches is accepted and ones that differ, or use super-resolution or other render sizes, are refused.</summary>
    /// <param name="cancellationToken">Cancels parsing.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Read_FrameGeometry_AcceptsOnlyTheTrackSize(CancellationToken cancellationToken)
    {
        var sequence = Sequence(tools: Av1VideoTools.SuperResolution);
        var same = new Av1TestFrameHeader(sequence) { SizeOverride = true, Width = Side, Height = Side, RenderDifferent = true, RenderSide = Side };
        await Assert.That(Parse(same, sequence, combined: true, cancellationToken).Existing).IsEqualTo(-1);
        var other = new Av1TestFrameHeader(sequence) { SizeOverride = true, Width = OtherSide, Height = Side };
        await Assert.That(() => Parse(other, sequence, combined: true, cancellationToken)).Throws<NotSupportedException>();
        var scaled = new Av1TestFrameHeader(sequence) { SuperResolution = true };
        await Assert.That(() => Parse(scaled, sequence, combined: true, cancellationToken)).Throws<NotSupportedException>();
        var render = new Av1TestFrameHeader(sequence) { RenderDifferent = true, RenderSide = OtherSide };
        await Assert.That(() => Parse(render, sequence, combined: true, cancellationToken)).Throws<NotSupportedException>();
    }

    /// <summary>Checks an inter frame with every reference in a slot that holds a key picture.</summary>
    /// <param name="cancellationToken">Cancels parsing.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Read_InterFrame_UsesTheNamedSlots(CancellationToken cancellationToken)
    {
        var sequence = Sequence();
        var header = new Av1TestFrameHeader(sequence) { Kind = Av1FrameKind.Inter, Primary = Av1UncompressedHeader.PrimaryNone };
        header.References.AsSpan().Fill(StoredSlot);
        var parsed = Parse(header, sequence, combined: true, cancellationToken, StoredReferences(defaultCdf: true));
        await Assert.That(parsed.Picture.Kind).IsEqualTo(Av1FrameKind.Inter);
        await Assert.That(parsed.Inter.GetSlot(0)).IsEqualTo(StoredSlot);
        await Assert.That(parsed.Inter.SwitchableFilter).IsTrue();
    }

    /// <summary>Checks inter frame motion options: high precision, a fixed filter and integer motion.</summary>
    /// <param name="integer">Whether the sequence fixes integer motion.</param>
    /// <param name="switchable">Whether the interpolation filter is switchable.</param>
    /// <param name="cancellationToken">Cancels parsing.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(false, true)]
    [Arguments(false, false)]
    [Arguments(true, true)]
    public async Task Read_InterMotionOptions_AreReported(bool integer, bool switchable, CancellationToken cancellationToken)
    {
        var sequence = Sequence(screen: 1, integer: integer ? 1 : 0);
        var header = new Av1TestFrameHeader(sequence) { Kind = Av1FrameKind.Inter, Primary = Av1UncompressedHeader.PrimaryNone, HighPrecision = !integer, Switchable = switchable };
        header.References.AsSpan().Fill(StoredSlot);
        var parsed = Parse(header, sequence, combined: true, cancellationToken, StoredReferences(defaultCdf: true));
        await Assert.That(parsed.Inter.HighPrecision).IsEqualTo(!integer);
        await Assert.That(parsed.Inter.SwitchableFilter).IsEqualTo(switchable);
    }

    /// <summary>Checks that an inter frame that needs a missing reference, adapted probabilities, short signalling or unsupported size syntax is refused.</summary>
    /// <param name="problem">The problem to build.</param>
    /// <param name="cancellationToken">Cancels parsing.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments("missing-reference")]
    [Arguments("adapted-primary")]
    [Arguments("short-signaling")]
    [Arguments("projection")]
    public async Task Read_InterFrameProblems_AreRefused(string problem, CancellationToken cancellationToken)
    {
        var sequence = Sequence(tools: Av1VideoTools.ReferenceMotion, orderBits: OrderBits);
        var header = new Av1TestFrameHeader(sequence)
        {
            Kind = Av1FrameKind.Inter,
            Primary = problem == "adapted-primary" ? 0 : Av1UncompressedHeader.PrimaryNone,
            ShortSignaling = problem == "short-signaling",
            ReferenceMotion = problem == "projection",
        };
        header.References.AsSpan().Fill(StoredSlot);
        var references = problem == "missing-reference" ? new Av1ReferencePicture[SlotCount] : StoredReferences(defaultCdf: problem != "adapted-primary", kind: Av1FrameKind.Inter);
        var expected = problem == "missing-reference" ? typeof(InvalidDataException) : typeof(NotSupportedException);
        var bytes = header.Build(combined: true);
        Exception? caught = null;
        try
        {
            _ = Av1UncompressedHeader.Read(bytes, sequence, new(Side, Side), references, true, cancellationToken);
        }
        catch (Exception exception)
        {
            caught = exception;
        }

        await Assert.That(caught?.GetType()).IsEqualTo(expected);
    }

    /// <summary>Checks that projection from key pictures only is accepted.</summary>
    /// <param name="cancellationToken">Cancels parsing.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Read_ProjectionFromKeyPictures_IsAccepted(CancellationToken cancellationToken)
    {
        var sequence = Sequence(tools: Av1VideoTools.ReferenceMotion, orderBits: OrderBits);
        var header = new Av1TestFrameHeader(sequence) { Kind = Av1FrameKind.Inter, Primary = Av1UncompressedHeader.PrimaryNone, ReferenceMotion = true };
        header.References.AsSpan().Fill(StoredSlot);
        var parsed = Parse(header, sequence, combined: true, cancellationToken, StoredReferences(defaultCdf: true));
        await Assert.That(parsed.Inter.MissingTemporalMotion).IsTrue();
    }

    /// <summary>Checks an error resilient inter frame: slots whose signalled hint differs are invalidated and then cannot be used.</summary>
    /// <param name="cancellationToken">Cancels parsing.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Read_ErrorResilientHints_InvalidateMismatchedSlots(CancellationToken cancellationToken)
    {
        var sequence = Sequence(orderBits: OrderBits);
        var header = new Av1TestFrameHeader(sequence) { Kind = Av1FrameKind.Inter, ErrorResilient = true };
        header.SlotHints.AsSpan().Fill(StoredHint);
        header.SlotHints[SlotCount - 1] = StoredHint + 1;
        header.References.AsSpan().Fill(StoredSlot);
        var parsed = Parse(header, sequence, combined: true, cancellationToken, StoredReferences(defaultCdf: true));
        await Assert.That(parsed.Invalidate).IsEqualTo(1 << (SlotCount - 1));
        header.References[0] = SlotCount - 1;
        await Assert.That(() => Parse(header, sequence, combined: true, cancellationToken, StoredReferences(defaultCdf: true))).Throws<InvalidDataException>();
    }

    /// <summary>Checks that a switch frame is read as an error resilient frame that replaces every slot.</summary>
    /// <param name="cancellationToken">Cancels parsing.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Read_SwitchFrame_RefreshesEverySlot(CancellationToken cancellationToken)
    {
        var sequence = Sequence(orderBits: OrderBits);
        var header = new Av1TestFrameHeader(sequence) { Kind = Av1FrameKind.Switch, SizeOverride = true, Width = Side, Height = Side };
        header.SlotHints.AsSpan().Fill(StoredHint);
        header.References.AsSpan().Fill(StoredSlot);
        var parsed = Parse(header, sequence, combined: true, cancellationToken, StoredReferences(defaultCdf: true));
        await Assert.That(parsed.Picture.Kind).IsEqualTo(Av1FrameKind.Switch);
        await Assert.That(parsed.Refresh).IsEqualTo(Av1ReferenceState.RefreshAll);
    }

    /// <summary>Checks that a size override that copies the size of a reference is accepted, with and without super-resolution.</summary>
    /// <param name="superResolution">Whether the frame asks for super-resolution.</param>
    /// <param name="cancellationToken">Cancels parsing.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(false)]
    [Arguments(true)]
    public async Task Read_SizeFromReference_IsInherited(bool superResolution, CancellationToken cancellationToken)
    {
        var sequence = Sequence(tools: Av1VideoTools.SuperResolution);
        var header = new Av1TestFrameHeader(sequence)
        {
            Kind = Av1FrameKind.Inter,
            Primary = Av1UncompressedHeader.PrimaryNone,
            SizeOverride = true,
            InheritAt = InheritedReference,
            SuperResolution = superResolution,
        };
        header.References.AsSpan().Fill(StoredSlot);
        var references = StoredReferences(defaultCdf: true);
        if (superResolution)
        {
            await Assert.That(() => Parse(header, sequence, combined: true, cancellationToken, references)).Throws<NotSupportedException>();
            return;
        }

        await Assert.That(Parse(header, sequence, combined: true, cancellationToken, references).Existing).IsEqualTo(-1);
    }

    /// <summary>Checks that quantizer deltas, matrices, segmentation and block deltas are refused.</summary>
    /// <param name="feature">The feature that is switched on.</param>
    /// <param name="cancellationToken">Cancels parsing.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments("delta")]
    [Arguments("matrix")]
    [Arguments("segmentation")]
    [Arguments("block-delta")]
    public async Task Read_QuantizerFeatures_AreRefused(string feature, CancellationToken cancellationToken)
    {
        var sequence = Sequence();
        var header = new Av1TestFrameHeader(sequence)
        {
            Quantizer = feature == "block-delta" ? 1 : 0,
            QuantizerDelta = feature == "delta",
            QuantizerMatrix = feature == "matrix",
            Segmentation = feature == "segmentation",
            BlockDelta = feature == "block-delta",
        };
        await Assert.That(() => Parse(header, sequence, combined: true, cancellationToken)).Throws<NotSupportedException>();
    }

    /// <summary>Checks a lossy intra frame with inactive filters, with every optional filter tool in the sequence.</summary>
    /// <param name="cancellationToken">Cancels parsing.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Read_LossyFrameWithInactiveFilters_ReportsTheQuantizer(CancellationToken cancellationToken)
    {
        const int Quantizer = 40;
        const int Pattern = 0x155;
        var sequence = Sequence(tools: Av1VideoTools.ConstrainedDirectionalEnhancementFilter | Av1VideoTools.Restoration);
        var header = new Av1TestFrameHeader(sequence) { Quantizer = Quantizer, FilterDeltaEnabled = true, FilterDeltaUpdate = true, FilterDeltaPattern = Pattern, TransformSelect = true };
        var parsed = Parse(header, sequence, combined: true, cancellationToken);
        await Assert.That(parsed.Tile.BaseQuantizer).IsEqualTo(Quantizer);
        await Assert.That(parsed.Tile.SelectTransformSize).IsTrue();
        var plain = new Av1TestFrameHeader(sequence) { Quantizer = Quantizer, FilterDeltaEnabled = true };
        await Assert.That(Parse(plain, sequence, combined: true, cancellationToken).Tile.SelectTransformSize).IsFalse();
    }

    /// <summary>Checks a lossy frame in a sequence that has CDEF but no loop restoration.</summary>
    /// <param name="cancellationToken">Cancels parsing.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Read_LossyFrameWithoutRestorationTool_IsAccepted(CancellationToken cancellationToken)
    {
        const int Quantizer = 40;
        var sequence = Sequence(tools: Av1VideoTools.ConstrainedDirectionalEnhancementFilter);
        var header = new Av1TestFrameHeader(sequence) { Quantizer = Quantizer };
        await Assert.That(Parse(header, sequence, combined: true, cancellationToken).Tile.BaseQuantizer).IsEqualTo(Quantizer);
    }

    /// <summary>Checks that a size override that copies no reference reads the size itself.</summary>
    /// <param name="cancellationToken">Cancels parsing.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Read_SizeOverrideWithoutInheritance_ReadsTheSize(CancellationToken cancellationToken)
    {
        var sequence = Sequence();
        var header = new Av1TestFrameHeader(sequence) { Kind = Av1FrameKind.Inter, Primary = Av1UncompressedHeader.PrimaryNone, SizeOverride = true, Width = Side, Height = Side };
        header.References.AsSpan().Fill(StoredSlot);
        await Assert.That(Parse(header, sequence, combined: true, cancellationToken, StoredReferences(defaultCdf: true)).Existing).IsEqualTo(-1);
    }

    /// <summary>Checks that active deblocking, CDEF and restoration are refused.</summary>
    /// <param name="filter">The filter that is active.</param>
    /// <param name="cancellationToken">Cancels parsing.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments("deblocking")]
    [Arguments("cdef-count")]
    [Arguments("cdef-strength")]
    [Arguments("restoration")]
    public async Task Read_ActiveFilters_AreRefused(string filter, CancellationToken cancellationToken)
    {
        const int Quantizer = 40;
        var sequence = Sequence(tools: Av1VideoTools.ConstrainedDirectionalEnhancementFilter | Av1VideoTools.Restoration);
        var header = new Av1TestFrameHeader(sequence)
        {
            Quantizer = Quantizer,
            FilterLevels = filter == "deblocking" ? 1 : 0,
            CdefCount = filter == "cdef-count" ? 1 : 0,
            CdefStrength = filter == "cdef-strength" ? 1 : 0,
            Restoration = filter == "restoration" ? 1 : 0,
        };
        await Assert.That(() => Parse(header, sequence, combined: true, cancellationToken)).Throws<NotSupportedException>();
    }

    /// <summary>Checks that compound reference selection and global motion are refused and that the warped motion flag is skipped.</summary>
    /// <param name="cancellationToken">Cancels parsing.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Read_InterTail_RefusesCompoundAndGlobalMotion(CancellationToken cancellationToken)
    {
        var sequence = Sequence(tools: Av1VideoTools.WarpedMotion);
        var plain = new Av1TestFrameHeader(sequence) { Kind = Av1FrameKind.Inter, Primary = Av1UncompressedHeader.PrimaryNone };
        plain.References.AsSpan().Fill(StoredSlot);
        var references = StoredReferences(defaultCdf: true);
        await Assert.That(Parse(plain, sequence, combined: true, cancellationToken, references).Existing).IsEqualTo(-1);
        var compound = new Av1TestFrameHeader(sequence) { Kind = Av1FrameKind.Inter, Primary = Av1UncompressedHeader.PrimaryNone, ReferenceSelect = true };
        compound.References.AsSpan().Fill(StoredSlot);
        await Assert.That(() => Parse(compound, sequence, combined: true, cancellationToken, references)).Throws<NotSupportedException>();
        var global = new Av1TestFrameHeader(sequence) { Kind = Av1FrameKind.Inter, Primary = Av1UncompressedHeader.PrimaryNone, GlobalMotionAt = 1 };
        global.References.AsSpan().Fill(StoredSlot);
        await Assert.That(() => Parse(global, sequence, combined: true, cancellationToken, references)).Throws<NotSupportedException>();
    }

    /// <summary>Checks that a header cut short and padding that is not zero are refused.</summary>
    /// <param name="cancellationToken">Cancels parsing.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Read_DamagedHeaders_ThrowInvalidData(CancellationToken cancellationToken)
    {
        var sequence = Sequence(orderBits: OrderBits);
        var cut = new Av1TestFrameHeader(sequence) { Truncate = true };
        await Assert.That(() => Parse(cut, sequence, combined: true, cancellationToken)).Throws<InvalidDataException>();
        var dirty = new Av1TestFrameHeader(sequence) { DirtyAlignment = true };
        await Assert.That(() => Parse(dirty, sequence, combined: true, cancellationToken)).Throws<InvalidDataException>();
    }

    /// <summary>Checks that a cancelled token stops parsing.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Read_CancelledToken_ThrowsOperationCanceled()
    {
        var sequence = Sequence();
        var header = new Av1TestFrameHeader(sequence);
        await Assert.That(() => Parse(header, sequence, combined: true, new(true))).Throws<OperationCanceledException>();
    }

    /// <summary>Builds a sequence for a 16 by 16 track.</summary>
    /// <param name="tools">The sequence tools.</param>
    /// <param name="orderBits">The order hint width.</param>
    /// <param name="screen">The screen tools setting.</param>
    /// <param name="integer">The integer motion setting.</param>
    /// <param name="reduced">Whether the header is reduced.</param>
    /// <param name="still">Whether the sequence is a still picture.</param>
    /// <returns>The sequence.</returns>
    private static Av1VideoSequence Sequence(Av1VideoTools tools = Av1VideoTools.None, int orderBits = 0, int screen = 0, int integer = 0, bool reduced = false, bool still = false) =>
        new(new(Side, Side), SizeBits, SizeBits, SizeBits * SizeBits, orderBits, screen, integer, tools, reduced, still, false);

    /// <summary>Builds the reference slots with a key picture in one slot.</summary>
    /// <param name="defaultCdf">Whether the stored picture keeps default probabilities.</param>
    /// <param name="kind">The type of the stored picture.</param>
    /// <returns>The slots.</returns>
    private static Av1ReferencePicture[] StoredReferences(bool defaultCdf, Av1FrameKind kind = Av1FrameKind.Key)
    {
        var references = new Av1ReferencePicture[SlotCount];
        references.AsSpan().Fill(new(StoredSlot, kind, StoredHint, true, defaultCdf));
        return references;
    }

    /// <summary>Writes a header and parses it.</summary>
    /// <param name="header">The header builder.</param>
    /// <param name="sequence">The sequence.</param>
    /// <param name="combined">Whether the header sits in a frame OBU.</param>
    /// <param name="cancellationToken">Cancels parsing.</param>
    /// <param name="references">The reference slots, or none for empty slots.</param>
    /// <returns>The parsed header.</returns>
    private static Av1VideoFrameHeader Parse(Av1TestFrameHeader header, in Av1VideoSequence sequence, bool combined, CancellationToken cancellationToken, Av1ReferencePicture[]? references = null) =>
        Av1UncompressedHeader.Read(header.Build(combined), sequence, new(Side, Side), references ?? new Av1ReferencePicture[SlotCount], combined, cancellationToken);
}
