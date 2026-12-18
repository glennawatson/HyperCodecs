// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Runtime.CompilerServices;
using HyperCodecs.Images.Webp;

namespace HyperCodecs.Video.Vp8;

/// <summary>Reuses the reconstruction, reference and macroblock workspace for one VP8 stream.</summary>
internal sealed class Vp8VideoPicture
{
    /// <summary>The number of concurrently retained reference assignments.</summary>
    private const int References = 3;

    /// <summary>The number of backing buffers needed to keep references while reconstructing.</summary>
    private const int SlotCount = References + 1;

    /// <summary>The edge length of a macroblock in the current grid.</summary>
    private const int Edge = Vp8Decode.MacroblockEdge;

    /// <summary>The marker for an uninitialized reference slot.</summary>
    private const int InvalidSlot = -1;

    /// <summary>The selector that copies from the last frame.</summary>
    private const int CopyLast = 1;

    /// <summary>Reusable padded reconstruction buffers indexed by reference slots.</summary>
    private readonly byte[]?[] _slots = new byte[SlotCount][];

    /// <summary>The combined length of the padded luma and chroma planes.</summary>
    private readonly int _storageLength;

    /// <summary>The slot assigned to the last reference frame.</summary>
    private int _last = InvalidSlot;

    /// <summary>The slot assigned to the golden reference frame.</summary>
    private int _golden = InvalidSlot;

    /// <summary>The slot assigned to the alternate reference frame.</summary>
    private int _alternate = InvalidSlot;

    /// <summary>Initializes a new instance of the <see cref="Vp8VideoPicture"/> class.</summary>
    /// <param name="width">The visible luma width.</param>
    /// <param name="height">The visible luma height.</param>
    internal Vp8VideoPicture(int width, int height)
    {
        Stride = Pad(width);
        Rows = Pad(height);
        var luma = Stride * Rows;
        _storageLength = luma + (luma >> 1);
        var columns = Stride / Edge;
        var blocks = columns * (Rows / Edge);
        Segments = new(blocks);
        FilterLevels = new byte[blocks];
        TopCoefficients = new byte[columns * Vp8Macroblock.CoefficientContextCount];
        TopModes = new Vp8BlockMode[columns * Vp8Modes.BlocksPerEdge];
        TopVectors = new Vp8MotionVector[columns * Vp8Modes.BlocksPerEdge];
        TopBlocks = new Vp8MotionBlock[columns];
    }

    /// <summary>Gets the reconstruction stride including replicated edge prediction samples.</summary>
    internal int Stride { get; }

    /// <summary>Gets the coded height rounded to whole macroblocks.</summary>
    internal int Rows { get; }

    /// <summary>Gets the probability state saved between frames.</summary>
    internal byte[] Probabilities { get; } = new byte[Vp8VideoEntropy.Size];

    /// <summary>Gets the persistent segmentation data.</summary>
    internal Vp8Segmentation Segments { get; }

    /// <summary>Gets the persistent loop-filter adjustments.</summary>
    internal Vp8VideoFilterState Filter { get; } = new();

    /// <summary>Gets the per-block strength and inner-edge flags used by the filter pass.</summary>
    internal byte[] FilterLevels { get; }

    /// <summary>Gets the coefficient contexts along the previous row.</summary>
    internal byte[] TopCoefficients { get; }

    /// <summary>Gets the intra mode contexts along the previous row.</summary>
    internal Vp8BlockMode[] TopModes { get; }

    /// <summary>Gets the split-motion boundaries along the previous row.</summary>
    internal Vp8MotionVector[] TopVectors { get; }

    /// <summary>Gets the inter mode contexts along the previous row.</summary>
    internal Vp8MotionBlock[] TopBlocks { get; }

    /// <summary>Gets whether an interframe has a valid predecessor.</summary>
    internal bool HasReference => _last != InvalidSlot;

    /// <summary>Prepares an unreferenced slot and clears stale row contexts.</summary>
    /// <param name="key">Whether the frame is independently coded.</param>
    /// <returns>The slot reserved for the new reconstruction.</returns>
    /// <exception cref="InvalidDataException">An interframe arrived before a keyframe.</exception>
    internal int Begin(bool key)
    {
        if (key)
        {
            Reset();
            Segments.Reset();
            Filter.Reset();
            new Vp8VideoEntropy(Probabilities).Reset();
        }
        else if (!HasReference)
        {
            throw new InvalidDataException("A VP8 keyframe is required before predictive decoding.");
        }

        TopCoefficients.AsSpan().Clear();
        TopModes.AsSpan().Clear();
        TopVectors.AsSpan().Clear();
        TopBlocks.AsSpan().Clear();

        var slot = 0;
        while (slot == _last || slot == _golden || slot == _alternate)
        {
            slot++;
        }

        _slots[slot] ??= GC.AllocateUninitializedArray<byte>(_storageLength);
        return slot;
    }

    /// <summary>Gets the padded planes for a prepared slot.</summary>
    /// <param name="slot">The backing buffer index.</param>
    /// <returns>The plane views backed by the prepared slot.</returns>
    internal Vp8Planes Planes(int slot) => new(_slots[slot].AsSpan(), Stride, Rows);

    /// <summary>Gets the planes supplying an inter prediction.</summary>
    /// <param name="reference">The reference frame selector.</param>
    /// <returns>The plane views of the selected reference frame.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal Vp8Planes Reference(Vp8Reference reference) => Planes(reference switch
    {
        Vp8Reference.Golden => _golden,
        Vp8Reference.Alternate => _alternate,
        _ => _last,
    });

    /// <summary>Applies copy operations before refreshing slots from the filtered reconstruction.</summary>
    /// <param name="slot">The backing buffer index.</param>
    /// <param name="update">The reference assignments and sign conventions for the current frame.</param>
    internal void Commit(int slot, in Vp8ReferenceUpdate update)
    {
        if (update.CopyAlternate != 0)
        {
            _alternate = update.CopyAlternate == CopyLast ? _last : _golden;
        }

        if (update.CopyGolden != 0)
        {
            _golden = update.CopyGolden == CopyLast ? _last : _alternate;
        }

        _golden = update.RefreshGolden ? slot : _golden;
        _alternate = update.RefreshAlternate ? slot : _alternate;
        _last = update.RefreshLast ? slot : _last;
    }

    /// <summary>Forgets reference assignments while retaining the backing workspace.</summary>
    internal void Reset()
    {
        _last = InvalidSlot;
        _golden = InvalidSlot;
        _alternate = InvalidSlot;
    }

    /// <summary>Releases the large reconstruction buffers.</summary>
    internal void Release()
    {
        Reset();
        _slots.AsSpan().Clear();
    }

    /// <summary>Rounds a sample dimension up to a multiple of the macroblock edge.</summary>
    /// <param name="value">The unpadded sample dimension.</param>
    /// <returns>The padded sample dimension.</returns>
    private static int Pad(int value) => ((value + Edge - 1) / Edge) * Edge;
}
