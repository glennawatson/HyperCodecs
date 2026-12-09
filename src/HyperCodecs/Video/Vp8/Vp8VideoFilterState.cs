// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using HyperCodecs.Images.Webp;

namespace HyperCodecs.Video.Vp8;

/// <summary>Retains the optional reference and prediction-mode loop-filter deltas.</summary>
internal sealed class Vp8VideoFilterState
{
    /// <summary>The number of deltas in each loop-filter adjustment table.</summary>
    private const int DeltaCount = 4;

    /// <summary>The number of bits in an unsigned loop-filter level.</summary>
    private const int LevelBits = 6;

    /// <summary>The number of bits used for the loop-filter sharpness.</summary>
    private const int SharpnessBits = 3;

    /// <summary>The largest legal loop-filter level.</summary>
    private const int MaximumLevel = (1 << LevelBits) - 1;

    /// <summary>Loop-filter deltas by reference type.</summary>
    private readonly int[] _reference = new int[DeltaCount];

    /// <summary>Loop-filter deltas by prediction mode.</summary>
    private readonly int[] _mode = new int[DeltaCount];

    /// <summary>Whether reference and mode adjustments apply to the current frame.</summary>
    private bool _applyDeltas;

    /// <summary>Gets whether this frame uses the simple luma-only filter.</summary>
    internal bool Simple { get; private set; }

    /// <summary>Gets the frame-wide filter level.</summary>
    internal int Level { get; private set; }

    /// <summary>Gets the frame-wide threshold sharpening.</summary>
    internal int Sharpness { get; private set; }

    /// <summary>Resets the filter adjustments at a keyframe.</summary>
    internal void Reset()
    {
        _reference.AsSpan().Clear();
        _mode.AsSpan().Clear();
    }

    /// <summary>Reads the loop filter settings and any changes to the retained deltas.</summary>
    /// <param name="bits">The current position in the boolean-coded partition.</param>
    internal void Read(scoped ref Vp8Boolean bits)
    {
        Simple = bits.Flag();
        Level = bits.Literal(LevelBits);
        Sharpness = bits.Literal(SharpnessBits);
        _applyDeltas = bits.Flag();
        if (!_applyDeltas || !bits.Flag())
        {
            return;
        }

        ReadDeltas(ref bits, _reference);
        ReadDeltas(ref bits, _mode);
    }

    /// <summary>Resolves the segment and mode adjustments for one macroblock.</summary>
    /// <param name="segmentLevel">The filter strength after applying segmentation.</param>
    /// <param name="reference">The reference frame selector.</param>
    /// <param name="mode">The codec's prediction mode or adjustment index.</param>
    /// <returns>The adjusted values used in reconstruction.</returns>
    internal int Resolve(int segmentLevel, Vp8Reference reference, int mode)
    {
        var level = Math.Clamp(segmentLevel, 0, MaximumLevel);
        return _applyDeltas ? Math.Clamp(level + _reference[(int)reference] + (mode >= 0 ? _mode[mode] : 0), 0, MaximumLevel) : level;
    }

    /// <summary>Replaces loop-filter deltas whose update flags are set.</summary>
    /// <param name="bits">The current position in the boolean-coded partition.</param>
    /// <param name="deltas">The retained loop-filter adjustments.</param>
    private static void ReadDeltas(scoped ref Vp8Boolean bits, scoped Span<int> deltas)
    {
        for (var index = 0; index < deltas.Length; index++)
        {
            if (!bits.Flag())
            {
                continue;
            }

            var magnitude = bits.Literal(LevelBits);
            deltas[index] = bits.Flag() ? -magnitude : magnitude;
        }
    }
}
