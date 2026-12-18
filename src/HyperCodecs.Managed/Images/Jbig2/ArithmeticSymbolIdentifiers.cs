// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers;
using System.Numerics;
using System.Runtime.InteropServices;

namespace HyperCodecs.Images.Jbig2;

/// <summary>Codes arithmetic symbol identifiers using one adaptive state per prefix.</summary>
internal readonly ref struct ArithmeticSymbolIdentifiers : IDisposable
{
    /// <summary>The prefix states held on the stack for small dictionaries.</summary>
    internal const int InlineCount = 128;

    /// <summary>The largest dense prefix table uses the same memory as a full generic template.</summary>
    private const int DenseBits = 16;

    /// <summary>The fixed number of bits in every identifier in this stream.</summary>
    private readonly int _bits;

    /// <summary>The dense prefix states for common dictionaries.</summary>
    private readonly Span<byte> _dense;

    /// <summary>The optional rental backing the dense prefix states.</summary>
    private readonly byte[]? _rental;

    /// <summary>The visited prefix states for a large declared symbol space.</summary>
    private readonly Dictionary<uint, byte>? _sparse;

    /// <summary>Initializes a new instance of the <see cref="ArithmeticSymbolIdentifiers"/> struct.</summary>
    /// <param name="symbolCount">The declared symbol space, including symbols not yet available in an aggregate.</param>
    /// <param name="inline">Caller storage for small identifier models.</param>
    internal ArithmeticSymbolIdentifiers(int symbolCount, Span<byte> inline)
    {
        _bits = symbolCount <= 1 ? 0 : BitOperations.Log2((uint)(symbolCount - 1)) + 1;
        if (_bits == 0)
        {
            return;
        }

        if (_bits > DenseBits)
        {
            _sparse = [];
            return;
        }

        var length = 1 << _bits;
        _dense = length <= inline.Length ? inline[..length] : (_rental = ArrayPool<byte>.Shared.Rent(length)).AsSpan(0, length);
        _dense.Clear();
    }

    /// <summary>Decodes the next fixed-length symbol identifier.</summary>
    /// <param name="decoder">The arithmetic stream.</param>
    /// <param name="identifiers">The prefix statistics for the current segment.</param>
    /// <returns>The symbol index.</returns>
    internal static int Read(scoped ref ArithmeticDecoder decoder, scoped ArithmeticSymbolIdentifiers identifiers)
    {
        uint prefix = 1;
        for (var index = 0; index < identifiers._bits; index++)
        {
            ref var state = ref identifiers.GetState(prefix);
            prefix = (prefix << 1) | (uint)decoder.ReadBit(ref state);
        }

        return (int)(prefix - (1U << identifiers._bits));
    }

    /// <summary>Writes a fixed-length symbol identifier with the Annex A.3 prefix states.</summary>
    /// <param name="encoder">The arithmetic stream.</param>
    /// <param name="identifiers">The prefix statistics for the current segment.</param>
    /// <param name="identifier">The zero-based transmitted symbol identifier.</param>
    internal static void Write(scoped ref ArithmeticEncoder encoder, scoped ArithmeticSymbolIdentifiers identifiers, int identifier)
    {
        uint prefix = 1;
        for (var index = identifiers._bits - 1; index >= 0; index--)
        {
            var bit = (identifier >> index) & 1;
            encoder.WriteBit(ref identifiers.GetState(prefix), bit);
            prefix = (prefix << 1) | (uint)bit;
        }
    }

    /// <summary>Releases the dense prefix table when the segment has been decoded.</summary>
    void IDisposable.Dispose()
    {
        if (_rental is { } rental)
        {
            ArrayPool<byte>.Shared.Return(rental);
        }
    }

    /// <summary>Finds or creates the probability state for a visited prefix.</summary>
    /// <param name="prefix">The bits decoded so far under a leading one.</param>
    /// <returns>The probability state location.</returns>
    private ref byte GetState(uint prefix) =>
        ref (_sparse is { } sparse
            ? ref CollectionsMarshal.GetValueRefOrAddDefault(sparse, prefix, out _)
            : ref _dense[(int)prefix]);
}
