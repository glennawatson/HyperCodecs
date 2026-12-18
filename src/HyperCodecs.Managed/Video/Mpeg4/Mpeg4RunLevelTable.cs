// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Runtime.CompilerServices;
using HyperCodecs.Bits;

namespace HyperCodecs.Video.Mpeg4;

/// <summary>A variable-length code for discrete cosine transform coefficient events (ISO/IEC 14496-2 Tables B-16, B-17, B-23 and B-24), with the limits the escape codes need.</summary>
internal sealed class Mpeg4RunLevelTable
{
    /// <summary>The mask that removes the last-coefficient flag H.263 stores in the run table.</summary>
    private const int RunMask = 0x7F;

    /// <summary>The number of distinct run or level values the limit tables cover.</summary>
    private const int LimitSize = 0x40;

    /// <summary>The run of each event.</summary>
    private readonly byte[] _runs;

    /// <summary>The level of each event.</summary>
    private readonly byte[] _levels;

    /// <summary>The largest level of each run, without and with the last flag.</summary>
    private readonly byte[] _maximumLevels = new byte[LimitSize * 2];

    /// <summary>The largest run of each level, without and with the last flag.</summary>
    private readonly byte[] _maximumRuns = new byte[LimitSize * 2];

    /// <summary>The index of the first event that ends its block.</summary>
    private readonly int _firstLast;

    /// <summary>Initializes a new instance of the <see cref="Mpeg4RunLevelTable"/> class.</summary>
    /// <param name="lengths">The code lengths of the events followed by the escape code.</param>
    /// <param name="codewords">The code words of the events followed by the escape code.</param>
    /// <param name="runs">The run of each event.</param>
    /// <param name="levels">The level of each event.</param>
    /// <param name="firstLast">The index of the first event that ends its block.</param>
    internal Mpeg4RunLevelTable(ReadOnlySpan<byte> lengths, ReadOnlySpan<uint> codewords, ReadOnlySpan<byte> runs, ReadOnlySpan<byte> levels, int firstLast)
    {
        Codes = new(lengths, codewords);
        _runs = new byte[runs.Length];
        _levels = levels.ToArray();
        _firstLast = firstLast;
        for (var index = 0; index < runs.Length; index++)
        {
            var run = runs[index] & RunMask;
            var lastOffset = index >= firstLast ? LimitSize : 0;
            _runs[index] = (byte)run;
            _maximumLevels[lastOffset + run] = Math.Max(_maximumLevels[lastOffset + run], levels[index]);
            _maximumRuns[lastOffset + levels[index]] = Math.Max(_maximumRuns[lastOffset + levels[index]], (byte)run);
        }
    }

    /// <summary>Gets the prefix code whose symbols are the event indices and whose final symbol is the escape code.</summary>
    internal PrefixCodeTable Codes { get; }

    /// <summary>Gets the symbol of the escape code.</summary>
    internal int Escape => _runs.Length;

    /// <summary>Gets the run of an event.</summary>
    /// <param name="symbol">The event index.</param>
    /// <returns>The number of zero coefficients before the event.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal int Run(int symbol) => _runs[symbol];

    /// <summary>Gets the level of an event.</summary>
    /// <param name="symbol">The event index.</param>
    /// <returns>The magnitude of the coefficient.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal int Level(int symbol) => _levels[symbol];

    /// <summary>Tests whether an event ends its block.</summary>
    /// <param name="symbol">The event index.</param>
    /// <returns><see langword="true"/> for the last coefficient of the block.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal bool IsLast(int symbol) => symbol >= _firstLast;

    /// <summary>Gets the largest level the table codes for a run.</summary>
    /// <param name="last">Whether the event ends its block.</param>
    /// <param name="run">The run.</param>
    /// <returns>The level the first escape code adds to the coded level.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal int MaximumLevel(bool last, int run) => _maximumLevels[(last ? LimitSize : 0) + run];

    /// <summary>Gets the largest run the table codes for a level.</summary>
    /// <param name="last">Whether the event ends its block.</param>
    /// <param name="level">The level.</param>
    /// <returns>The run the second escape code adds to the coded run.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal int MaximumRun(bool last, int level) => _maximumRuns[(last ? LimitSize : 0) + level];
}
