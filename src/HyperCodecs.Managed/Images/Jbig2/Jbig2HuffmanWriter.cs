// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Runtime.CompilerServices;
using HyperCodecs.Bits;

namespace HyperCodecs.Images.Jbig2;

/// <summary>Writes T.88 Huffman codes to reusable pooled segment storage.</summary>
/// <param name="scratch">A word-aligned staging span of <see cref="ScratchLength"/> bytes.</param>
internal ref struct Jbig2HuffmanWriter(Span<byte> scratch)
{
    /// <summary>The staging size before draining complete words.</summary>
    internal const int ScratchLength = 256;

    /// <summary>The bit writer over the fixed-size staging buffer.</summary>
    private MostSignificantBitWriter _bits = new(scratch);

    /// <summary>The full bytes already copied out of the staging buffer.</summary>
    private FaxPayloadStorage _payload = new(ScratchLength);

    /// <summary>Gets the aligned bytes of the finished segment.</summary>
    internal readonly ReadOnlySpan<byte> WrittenSpan => _payload.WrittenSpan;

    /// <summary>Discards a previous aligned segment while retaining its storage.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal void Reset() => _payload.Reset();

    /// <summary>Writes the low bits of the given value, most significant first.</summary>
    /// <param name="value">The right-aligned bits.</param>
    /// <param name="length">The number of bits, up to one word.</param>
    internal void Write(uint value, int length)
    {
        _bits.Write(value, length);
        if (_bits.WrittenCount == ScratchLength)
        {
            Drain();
        }
    }

    /// <summary>Closes the current code sequence with zero padding to a byte boundary.</summary>
    internal void Align()
    {
        _ = _bits.Complete();
        Drain();
    }

    /// <summary>Appends bitmap bytes after ending the current Huffman byte.</summary>
    /// <param name="bytes">The byte-aligned raw or compressed bitmap.</param>
    internal void WriteAligned(scoped ReadOnlySpan<byte> bytes)
    {
        Align();
        bytes.CopyTo(_payload.GetSpan(bytes.Length));
        _payload.Advance(bytes.Length);
    }

    /// <summary>Appends a complete arithmetic text region body to the aligned segment buffer.</summary>
    /// <param name="instances">The glyph placements in strip order.</param>
    /// <param name="layout">The dictionary identifiers and original and representative bitmaps.</param>
    /// <param name="cancellationToken">Cancels the placement and refinement coding.</param>
    internal void WriteRefinedBody(scoped ReadOnlySpan<SharedSymbolInstance> instances, scoped BilevelSymbolLayout layout, CancellationToken cancellationToken)
    {
        Span<byte> staging = stackalloc byte[ScratchLength];
        scoped var encoder = new ArithmeticEncoder(ref _payload, staging);
        RefinedTextWriter.WriteSymbols(ref encoder, instances, layout, cancellationToken);
        encoder.Finish();
    }

    /// <summary>Returns the pooled segment payload.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal void Release() => _payload.Release();

    /// <summary>Moves completed bytes to pooled storage, keeping any pending bits.</summary>
    private void Drain()
    {
        var written = _bits.WrittenSpan;
        if (written.IsEmpty)
        {
            return;
        }

        written.CopyTo(_payload.GetSpan(written.Length));
        _payload.Advance(written.Length);
        _bits.ResetOutput();
    }
}
