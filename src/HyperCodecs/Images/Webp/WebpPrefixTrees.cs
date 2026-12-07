// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers;

namespace HyperCodecs.Images.Webp;

/// <summary>Stores canonical VP8L prefix trees as pairs of child indices.</summary>
internal ref struct WebpPrefixTrees
{
    /// <summary>The largest VP8L code length.</summary>
    internal const int MaximumLength = 15;

    /// <summary>The two child entries in each branch.</summary>
    private const int BranchSize = 2;

    /// <summary>The initial size of the rented branch array.</summary>
    private readonly int _initialCapacity;

    /// <summary>Entries for both children of every branch. Negative entries encode leaf symbols.</summary>
    private int[] _branches = [];

    /// <summary>The next free entry; zero marks a branch not yet linked.</summary>
    private int _next = 1;

    /// <summary>Initializes a new instance of the <see cref="WebpPrefixTrees"/> struct.</summary>
    /// <param name="initialCapacity">The initial capacity when storage is rented.</param>
    internal WebpPrefixTrees(int initialCapacity) => _initialCapacity = initialCapacity;

    /// <summary>Releases any grown tree storage.</summary>
    internal readonly void Dispose()
    {
        if (_branches.Length != 0)
        {
            ArrayPool<int>.Shared.Return(_branches);
        }
    }

    /// <summary>Decodes a symbol from a validated tree.</summary>
    /// <param name="bits">The source bitstream.</param>
    /// <param name="root">The tree root or an unconditionally emitted leaf.</param>
    /// <returns>The symbol.</returns>
    internal readonly int Read(scoped ref WebpBits bits, int root)
    {
        while (root > 0)
        {
            root = _branches[root + bits.Read(1)];
        }

        return ~root;
    }

    /// <summary>Builds a complete tree from code lengths in symbol order.</summary>
    /// <param name="lengths">The code lengths, zero for unused symbols.</param>
    /// <returns>The tree root or a single leaf symbol.</returns>
    internal int Add(scoped ReadOnlySpan<byte> lengths)
    {
        Span<int> counts = stackalloc int[MaximumLength + 1];
        counts.Clear();
        var singleton = -1;
        var leaves = 0;
        for (var symbol = 0; symbol < lengths.Length; symbol++)
        {
            var length = lengths[symbol];
            if (length == 0)
            {
                continue;
            }

            counts[length]++;
            singleton = symbol;
            leaves++;
        }

        if (leaves == 1 && counts[1] == 1)
        {
            return ~singleton;
        }

        Span<int> nextCode = stackalloc int[MaximumLength + 1];
        SetFirstCodes(counts, nextCode);
        return Build(lengths, nextCode);
    }

    /// <summary>Assigns the first canonical code of each length and checks the available code space.</summary>
    /// <param name="counts">The number of symbols at each length.</param>
    /// <param name="nextCode">The first code at each length.</param>
    /// <exception cref="InvalidDataException">The prefix tree does not completely fill its code space.</exception>
    private static void SetFirstCodes(ReadOnlySpan<int> counts, Span<int> nextCode)
    {
        var first = 0;
        for (var length = 1; length <= MaximumLength; length++)
        {
            first = (first + counts[length - 1]) << 1;
            nextCode[length] = first;
            if (first + counts[length] > 1 << length)
            {
                throw new InvalidDataException("Oversubscribed WebP prefix tree.");
            }
        }

        if (first + counts[MaximumLength] != 1 << MaximumLength)
        {
            throw new InvalidDataException("Incomplete WebP prefix tree.");
        }
    }

    /// <summary>Links each canonical code to its symbol in the tree.</summary>
    /// <param name="lengths">The lengths in symbol order.</param>
    /// <param name="nextCode">The next unassigned canonical code of each length.</param>
    /// <returns>The root index.</returns>
    private int Build(scoped ReadOnlySpan<byte> lengths, scoped Span<int> nextCode)
    {
        var root = NewBranch();
        for (var symbol = 0; symbol < lengths.Length; symbol++)
        {
            var length = lengths[symbol];
            if (length == 0)
            {
                continue;
            }

            var code = nextCode[length];
            nextCode[length] = code + 1;
            Insert(root, code, length, symbol);
        }

        return root;
    }

    /// <summary>Links one symbol and any new branches on its path.</summary>
    /// <param name="root">The tree root.</param>
    /// <param name="code">The canonical code.</param>
    /// <param name="length">The length of the code.</param>
    /// <param name="symbol">The decoded symbol.</param>
    private void Insert(int root, int code, int length, int symbol)
    {
        var branch = root;
        for (var shift = length - 1; shift > 0; shift--)
        {
            var entry = branch + ((code >> shift) & 1);
            branch = _branches[entry];
            if (branch != 0)
            {
                continue;
            }

            branch = NewBranch();
            _branches[entry] = branch;
        }

        _branches[branch + (code & 1)] = ~symbol;
    }

    /// <summary>Reserves a branch with two unlinked children.</summary>
    /// <returns>The branch index.</returns>
    private int NewBranch()
    {
        if (_branches.Length == 0)
        {
            _branches = ArrayPool<int>.Shared.Rent(_initialCapacity);
        }
        else if (_next > _branches.Length - BranchSize)
        {
            Grow();
        }

        var branch = _next;
        _branches.AsSpan(branch, BranchSize).Clear();
        _next += BranchSize;
        return branch;
    }

    /// <summary>Extends the tree arena without changing existing indices.</summary>
    private void Grow()
    {
        var original = _branches;
        var length = checked(original.Length * BranchSize);
        var replacement = ArrayPool<int>.Shared.Rent(length);
        original.AsSpan(0, _next).CopyTo(replacement);
        _branches = replacement;
        ArrayPool<int>.Shared.Return(original);
    }
}
