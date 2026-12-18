// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Video.H263;

/// <summary>The quantizers used by Annex J, indexed in macroblock raster order.</summary>
/// <param name="entries">The coded luma quantizers, with zero for skips or an empty span when filtering is disabled.</param>
/// <param name="columns">The number of macroblocks across the picture.</param>
internal readonly ref struct H263DeblockingMap(Span<byte> entries, int columns)
{
    /// <summary>The coded macroblock quantizers in raster order.</summary>
    private readonly Span<byte> _entries = entries;

    /// <summary>Gets one luma quantizer or zero for every macroblock when filtering is enabled.</summary>
    internal ReadOnlySpan<byte> Quantizers => _entries;

    /// <summary>Gets the number of macroblocks across the coded picture.</summary>
    internal int Columns { get; } = columns;

    /// <summary>Records the macroblock's effective quantizer or marks it as skipped.</summary>
    /// <param name="position">The macroblock position.</param>
    /// <param name="quantizer">The luma quantizer after any macroblock update.</param>
    /// <param name="isCoded">Whether the macroblock was coded rather than skipped.</param>
    internal void Set(H263MacroblockPosition position, int quantizer, bool isCoded)
    {
        if (!_entries.IsEmpty)
        {
            _entries[(position.Row * Columns) + position.Column] = isCoded ? (byte)quantizer : (byte)0;
        }
    }
}
