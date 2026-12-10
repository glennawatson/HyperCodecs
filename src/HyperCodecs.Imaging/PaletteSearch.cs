// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers;
using System.Diagnostics;
using System.Numerics;
using System.Runtime.Intrinsics;

namespace HyperCodecs.Imaging;

/// <summary>
/// Finds the nearest palette colour to a colour. Answers are remembered for each cell of a 64 by 64 by 64 grid, so a cell is searched
/// once per image. A search looks only at the candidates for its 16 by 16 by 16 block: the colours that can be nearest to some point in
/// the block, found once per block. Every buffer comes from the shared pool and goes back when disposed.
/// </summary>
[DebuggerDisplay("PaletteSearch")]
internal readonly ref struct PaletteSearch : IDisposable
{
    /// <summary>The bits dropped from a channel to find its grid cell.</summary>
    private const int GridShift = 2;

    /// <summary>The bits of one axis in a grid index.</summary>
    private const int GridBits = 6;

    /// <summary>The cells in the grid.</summary>
    private const int GridCells = 1 << (GridBits * 3);

    /// <summary>Half a grid cell, to search from its centre.</summary>
    private const int HalfCell = 2;

    /// <summary>The bits dropped from a channel to find its block.</summary>
    private const int BlockShift = 4;

    /// <summary>The bits of one axis in a block index.</summary>
    private const int BlockBits = 4;

    /// <summary>The blocks in the colour cube.</summary>
    private const int Blocks = 1 << (BlockBits * 3);

    /// <summary>The largest offset from a block's low corner to its high corner.</summary>
    private const int BlockReach = (1 << BlockShift) - 1;

    /// <summary>The most candidates kept for a block; a block with more searches the whole palette.</summary>
    private const int MostCandidates = 32;

    /// <summary>The groups of eight candidates in a block.</summary>
    private const int GroupsPerBlock = MostCandidates / 8;

    /// <summary>The groups in each 16-byte half of a block's candidates.</summary>
    private const int HalfGroups = GroupsPerBlock / 2;

    /// <summary>The count marking a block that searches the whole palette.</summary>
    private const byte WholePalette = byte.MaxValue;

    /// <summary>The bits in a channel.</summary>
    private const int ChannelBits = 8;

    /// <summary>A channel value far outside the cube for padding entries; three of its squares still fit an int.</summary>
    private const int Far = 1 << (ChannelBits + 2);

    /// <summary>Each grid cell's nearest palette entry plus one, zero for a cell not yet searched.</summary>
    private readonly ushort[] _grid;

    /// <summary>Each block's candidate count, zero for a block not yet worked out.</summary>
    private readonly byte[] _counts;

    /// <summary>Each block's candidates as palette indexes, <see cref="MostCandidates"/> slots per block, in index order.</summary>
    private readonly byte[] _candidates;

    /// <summary>The candidates' red values, in the same slots, so one 32-byte load reads a block's whole list.</summary>
    private readonly byte[] _candidateRed;

    /// <summary>The candidates' green values.</summary>
    private readonly byte[] _candidateGreen;

    /// <summary>The candidates' blue values.</summary>
    private readonly byte[] _candidateBlue;

    /// <summary>The palette's red values.</summary>
    private readonly int[] _red;

    /// <summary>The palette's green values.</summary>
    private readonly int[] _green;

    /// <summary>The palette's blue values.</summary>
    private readonly int[] _blue;

    /// <summary>The palette's colours as packed words.</summary>
    private readonly uint[] _words;

    /// <summary>The colours in the palette.</summary>
    private readonly int _count;

    /// <summary>The colours rounded up to whole vectors, the extra entries padding.</summary>
    private readonly int _padded;

    /// <summary>Initializes a new instance of the <see cref="PaletteSearch"/> struct.</summary>
    /// <param name="palette">The palette.</param>
    internal PaletteSearch(ImagePalette palette)
    {
        var colors = palette.Colors;
        _count = colors.Length;
        _grid = ArrayPool<ushort>.Shared.Rent(GridCells);
        _counts = ArrayPool<byte>.Shared.Rent(Blocks);
        _candidates = ArrayPool<byte>.Shared.Rent(Blocks * MostCandidates);
        _candidateRed = ArrayPool<byte>.Shared.Rent(Blocks * MostCandidates);
        _candidateGreen = ArrayPool<byte>.Shared.Rent(Blocks * MostCandidates);
        _candidateBlue = ArrayPool<byte>.Shared.Rent(Blocks * MostCandidates);
        _padded = (_count + Vector256<int>.Count - 1) / Vector256<int>.Count * Vector256<int>.Count;
        _red = ArrayPool<int>.Shared.Rent(_padded);
        _green = ArrayPool<int>.Shared.Rent(_padded);
        _blue = ArrayPool<int>.Shared.Rent(_padded);
        _words = ArrayPool<uint>.Shared.Rent(_count);
        Array.Clear(_grid, 0, GridCells);
        Array.Clear(_counts, 0, Blocks);
        colors.CopyTo(_words);
        for (var index = 0; index < _count; index++)
        {
            _red[index] = (byte)colors[index];
            _green[index] = (byte)(colors[index] >> ChannelBits);
            _blue[index] = (byte)(colors[index] >> (ChannelBits + ChannelBits));
        }

        // Padding entries lie far outside the colour cube, so they never set the limit or become candidates.
        _red.AsSpan(_count, _padded - _count).Fill(Far);
        _green.AsSpan(_count, _padded - _count).Fill(Far);
        _blue.AsSpan(_count, _padded - _count).Fill(Far);
    }

    /// <summary>Returns the pooled buffers.</summary>
    public void Dispose()
    {
        ArrayPool<ushort>.Shared.Return(_grid);
        ArrayPool<byte>.Shared.Return(_counts);
        ArrayPool<byte>.Shared.Return(_candidates);
        ArrayPool<byte>.Shared.Return(_candidateRed);
        ArrayPool<byte>.Shared.Return(_candidateGreen);
        ArrayPool<byte>.Shared.Return(_candidateBlue);
        ArrayPool<int>.Shared.Return(_red);
        ArrayPool<int>.Shared.Return(_green);
        ArrayPool<int>.Shared.Return(_blue);
        ArrayPool<uint>.Shared.Return(_words);
    }

    /// <summary>Gets the nearest palette colour to a colour.</summary>
    /// <param name="red">The red value, 0 to 255.</param>
    /// <param name="green">The green value.</param>
    /// <param name="blue">The blue value.</param>
    /// <returns>The palette colour as a straight opaque word.</returns>
    internal uint Nearest(int red, int green, int blue)
    {
        var cell = (((((red >> GridShift) << GridBits) | (green >> GridShift)) << GridBits)) | (blue >> GridShift);
        ref var known = ref _grid[cell];

        // A cell is searched from its centre, so every colour in it shares one answer, at most half a cell's diagonal from exact.
        if (known == 0)
        {
            known = (ushort)(Search(Centre(red), Centre(green), Centre(blue)) + 1);
        }

        return _words[known - 1];
    }

    /// <summary>Gets the centre of a value's grid cell.</summary>
    /// <param name="value">The value.</param>
    /// <returns>The centre.</returns>
    private static int Centre(int value) => ((value >> GridShift) << GridShift) + HalfCell;

    /// <summary>Gets the squared distances from eight values to the nearest points of a block's range on one axis.</summary>
    /// <param name="values">The values.</param>
    /// <param name="low">The range's low end, in every lane.</param>
    /// <returns>The squared distances.</returns>
    private static Vector256<int> Closest(Vector256<int> values, Vector256<int> low)
    {
        var gap = Vector256.Max(Vector256.Max(low - values, values - low - Vector256.Create(BlockReach)), Vector256<int>.Zero);
        return gap * gap;
    }

    /// <summary>Gets the squared distances from eight values to the farthest points of a block's range on one axis.</summary>
    /// <param name="values">The values.</param>
    /// <param name="low">The range's low end, in every lane.</param>
    /// <returns>The squared distances.</returns>
    private static Vector256<int> Farthest(Vector256<int> values, Vector256<int> low)
    {
        var gap = Vector256.Max(Vector256.Abs(values - low), Vector256.Abs(values - low - Vector256.Create(BlockReach)));
        return gap * gap;
    }

    /// <summary>Loads eight channel values.</summary>
    /// <param name="values">The channel array.</param>
    /// <param name="index">The first value.</param>
    /// <returns>The values.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    private static Vector256<int> Load(int[] values, int index) => Vector256.Create(values.AsSpan(index, Vector256<int>.Count));

    /// <summary>Gets the squared distances of eight candidates' channels from a value.</summary>
    /// <param name="values">The eight candidates' channel values.</param>
    /// <param name="target">The value, in every lane.</param>
    /// <returns>The squared distances.</returns>
    private static Vector256<int> Squares(Vector256<uint> values, Vector256<int> target)
    {
        var gap = values.AsInt32() - target;
        return gap * gap;
    }

    /// <summary>Widens one group of eight byte values to 32-bit lanes.</summary>
    /// <param name="values">The 32 byte values.</param>
    /// <param name="group">The group, 0 to 3.</param>
    /// <returns>The group's values.</returns>
    private static Vector256<uint> Group(Vector256<byte> values, int group)
    {
        var half = group < HalfGroups ? Vector256.WidenLower(values) : Vector256.WidenUpper(values);
        return (group & 1) == 0 ? Vector256.WidenLower(half) : Vector256.WidenUpper(half);
    }

    /// <summary>Searches the candidates of a point's block for the nearest colour by squared distance.</summary>
    /// <param name="red">The red value.</param>
    /// <param name="green">The green value.</param>
    /// <param name="blue">The blue value.</param>
    /// <returns>The nearest colour's index; the first wins a tie.</returns>
    private int Search(int red, int green, int blue)
    {
        var block = (((((red >> BlockShift) << BlockBits) | (green >> BlockShift)) << BlockBits)) | (blue >> BlockShift);
        if (_counts[block] == 0)
        {
            FindCandidates(block);
        }

        var count = _counts[block];
        var best = new PaletteBest(int.MaxValue, 0);
        if (count == WholePalette)
        {
            for (var index = 0; index < _count; index++)
            {
                best = Closer(best, index, red, green, blue);
            }

            return best.Index;
        }

        return _candidates[(block * MostCandidates) + Nearest(block * MostCandidates, count, Vector256.Create(red), Vector256.Create(green), Vector256.Create(blue))];
    }

    /// <summary>Gets the first of a block's candidate slots nearest to a colour, checking all 32 slots in four groups of eight.</summary>
    /// <param name="slot">The block's first slot.</param>
    /// <param name="count">The block's candidates; later slots are ignored.</param>
    /// <param name="red">The red value in every lane.</param>
    /// <param name="green">The green value in every lane.</param>
    /// <param name="blue">The blue value in every lane.</param>
    /// <returns>The nearest slot, counted from the block's first.</returns>
    private int Nearest(int slot, int count, Vector256<int> red, Vector256<int> green, Vector256<int> blue)
    {
        var reds = Vector256.Create(_candidateRed.AsSpan(slot, MostCandidates));
        var greens = Vector256.Create(_candidateGreen.AsSpan(slot, MostCandidates));
        var blues = Vector256.Create(_candidateBlue.AsSpan(slot, MostCandidates));
        var counts = Vector256.Create(count);
        Span<Vector256<int>> distances = stackalloc Vector256<int>[GroupsPerBlock];
        var smallest = Vector256.Create(int.MaxValue);
        for (var group = 0; group < GroupsPerBlock; group++)
        {
            var distance = Squares(Group(reds, group), red) + Squares(Group(greens, group), green) + Squares(Group(blues, group), blue);
            var used = Vector256.LessThan(Vector256<int>.Indices + Vector256.Create(group * Vector256<int>.Count), counts);
            distances[group] = Vector256.ConditionalSelect(used, distance, Vector256.Create(int.MaxValue));
            smallest = Vector256.Min(smallest, distances[group]);
        }

        var least = int.MaxValue;
        for (var lane = 0; lane < Vector256<int>.Count; lane++)
        {
            least = Math.Min(least, smallest.GetElement(lane));
        }

        // The first matching slot wins, and slots are in palette order, so ties go to the lower palette index.
        var wanted = Vector256.Create(least);
        for (var group = 0; group < GroupsPerBlock; group++)
        {
            var matches = Vector256.Equals(distances[group], wanted).ExtractMostSignificantBits();
            if (matches != 0)
            {
                return (group * Vector256<int>.Count) + BitOperations.TrailingZeroCount(matches);
            }
        }

        return 0;
    }

    /// <summary>
    /// Works out a block's candidates: no point in the block is farther from its nearest colour than the smallest farthest-distance
    /// over all colours, so only colours whose nearest point in the block is within that distance can be nearest anywhere in it.
    /// </summary>
    /// <param name="block">The block.</param>
    private void FindCandidates(int block)
    {
        var lowRed = Vector256.Create((block >> (BlockBits + BlockBits)) << BlockShift);
        var lowGreen = Vector256.Create(((block >> BlockBits) & ((1 << BlockBits) - 1)) << BlockShift);
        var lowBlue = Vector256.Create((block & ((1 << BlockBits) - 1)) << BlockShift);
        var limits = Vector256.Create(int.MaxValue);
        for (var index = 0; index < _padded; index += Vector256<int>.Count)
        {
            var farthest = Farthest(Load(_red, index), lowRed) + Farthest(Load(_green, index), lowGreen) + Farthest(Load(_blue, index), lowBlue);
            limits = Vector256.Min(limits, farthest);
        }

        var limit = int.MaxValue;
        for (var lane = 0; lane < Vector256<int>.Count; lane++)
        {
            limit = Math.Min(limit, limits.GetElement(lane));
        }

        var found = 0;
        for (var index = 0; index < _padded && found <= MostCandidates; index += Vector256<int>.Count)
        {
            var closest = Closest(Load(_red, index), lowRed) + Closest(Load(_green, index), lowGreen) + Closest(Load(_blue, index), lowBlue);
            found = Keep(block, found, index, Vector256.LessThanOrEqual(closest, Vector256.Create(limit)).ExtractMostSignificantBits());
        }

        _counts[block] = found > MostCandidates ? WholePalette : (byte)found;
    }

    /// <summary>Adds the colours a mask picks to a block's candidates, in index order.</summary>
    /// <param name="block">The block.</param>
    /// <param name="found">The candidates so far.</param>
    /// <param name="first">The palette index of the mask's first lane.</param>
    /// <param name="mask">One bit per lane, set for each candidate.</param>
    /// <returns>The candidates now; one more than the most kept when the block has too many.</returns>
    private int Keep(int block, int found, int first, uint mask)
    {
        while (mask != 0)
        {
            if (found == MostCandidates)
            {
                return MostCandidates + 1;
            }

            var index = first + BitOperations.TrailingZeroCount(mask);
            var at = (block * MostCandidates) + found;
            _candidates[at] = (byte)index;
            _candidateRed[at] = (byte)_red[index];
            _candidateGreen[at] = (byte)_green[index];
            _candidateBlue[at] = (byte)_blue[index];
            found++;
            mask &= mask - 1;
        }

        return found;
    }

    /// <summary>Keeps the nearer of the best so far and one colour.</summary>
    /// <param name="best">The best so far.</param>
    /// <param name="at">The colour's index.</param>
    /// <param name="red">The red value searched for.</param>
    /// <param name="green">The green value.</param>
    /// <param name="blue">The blue value.</param>
    /// <returns>The nearer; the lower index wins a tie.</returns>
    private PaletteBest Closer(PaletteBest best, int at, int red, int green, int blue)
    {
        var dr = _red[at] - red;
        var dg = _green[at] - green;
        var db = _blue[at] - blue;
        var distance = (dr * dr) + (dg * dg) + (db * db);
        return distance < best.Distance || (distance == best.Distance && at < best.Index) ? new(distance, at) : best;
    }
}
