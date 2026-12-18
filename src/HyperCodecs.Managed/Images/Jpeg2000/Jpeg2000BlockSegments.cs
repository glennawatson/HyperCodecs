// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Images.Jpeg2000;

/// <summary>Reassembles one codeword segment at a time without copying a segment already contiguous in the source.</summary>
internal ref struct Jpeg2000BlockSegments
{
    /// <summary>The original packet bytes.</summary>
    private readonly ReadOnlySpan<byte> _source;

    /// <summary>The packet contributions linked in coding pass order.</summary>
    private readonly ReadOnlySpan<Jpeg2000BlockSegmentsPiece> _pieces;

    /// <summary>The scratch needed only when a segment spans packets.</summary>
    private readonly Span<byte> _scratch;

    /// <summary>Whether the source already contains only one complete segment.</summary>
    private readonly bool _direct;

    /// <summary>The next contribution, indexed from one.</summary>
    private int _next;

    /// <summary>Initializes a new instance of the <see cref="Jpeg2000BlockSegments"/> struct for a contiguous codeword.</summary>
    /// <param name="codeword">The complete codeword segment.</param>
    internal Jpeg2000BlockSegments(ReadOnlySpan<byte> codeword)
    {
        _source = codeword;
        _direct = true;
    }

    /// <summary>Initializes a new instance of the <see cref="Jpeg2000BlockSegments"/> struct for coded packet ranges.</summary>
    /// <param name="source">The original packet bytes.</param>
    /// <param name="pieces">The stored packet contributions of the current tile or precinct.</param>
    /// <param name="scratch">A temporary segment buffer if positive-length ranges are split between packets.</param>
    /// <param name="first">The first contribution of this code-block, indexed from one.</param>
    internal Jpeg2000BlockSegments(ReadOnlySpan<byte> source, ReadOnlySpan<Jpeg2000BlockSegmentsPiece> pieces, Span<byte> scratch, int first)
    {
        _source = source;
        _pieces = pieces;
        _scratch = scratch;
        _next = first;
    }

    /// <summary>Gets the first pass of the next stored segment, or minus one if no byte ranges remain.</summary>
    internal readonly int NextPass
    {
        get
        {
            if (_direct)
            {
                return 0;
            }

            return _next == 0 ? -1 : _pieces[_next - 1].Segment;
        }
    }

    /// <summary>Reads the bytes of a segment from the original source or the temporary gather buffer.</summary>
    /// <param name="firstPass">The zero-based first coding pass in the segment.</param>
    /// <returns>The segment bytes, which must be consumed before the next call.</returns>
    internal ReadOnlySpan<byte> Read(int firstPass)
    {
        if (_direct)
        {
            return _source;
        }

        if (_next == 0 || _pieces[_next - 1].Segment != firstPass)
        {
            return [];
        }

        var first = _pieces[_next - 1];
        _next = first.Next;
        var firstBytes = _source.Slice(first.Offset, first.Length);
        if (_next == 0 || _pieces[_next - 1].Segment != firstPass)
        {
            return firstBytes;
        }

        firstBytes.CopyTo(_scratch);
        var length = first.Length;
        do
        {
            var piece = _pieces[_next - 1];
            _source.Slice(piece.Offset, piece.Length).CopyTo(_scratch[length..]);
            length += piece.Length;
            _next = piece.Next;
        }
        while (_next != 0 && _pieces[_next - 1].Segment == firstPass);

        return _scratch[..length];
    }
}
