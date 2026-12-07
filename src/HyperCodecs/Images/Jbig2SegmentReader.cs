// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers.Binary;
using System.Diagnostics;
using HyperCodecs.Images.Jbig2;

namespace HyperCodecs.Images;

/// <summary>Reads bounded JBIG2 segment locations in file or container order without copying their data.</summary>
[DebuggerDisplay("Header offset = {_headerOffset}, embedded = {_embedded}, random access = {_randomAccess}")]
public ref struct Jbig2SegmentReader
{
    /// <summary>The file flag that places segment headers next to their payloads.</summary>
    private const byte Sequential = 0x01;

    /// <summary>The file flag that omits the declared page count.</summary>
    private const byte UnknownPages = 0x02;

    /// <summary>The file flag announcing generic regions with twelve adaptive pixels (T.88 Annex D.4.2).</summary>
    private const byte ExtendedTemplates = 0x04;

    /// <summary>The byte marker that identifies a standalone JBIG2 file.</summary>
    private const ulong Signature = 0x974A_4232_0D0A_1A0A;

    /// <summary>The original containing span.</summary>
    private readonly ReadOnlySpan<byte> _source;

    /// <summary>Whether the input omits the standalone file header and end marker.</summary>
    private readonly bool _embedded;

    /// <summary>Whether the file stores all headers before their payloads.</summary>
    private readonly bool _randomAccess;

    /// <summary>The end of the header list in a random-access file.</summary>
    private readonly int _headerEnd;

    /// <summary>The page count recorded in a standalone file header, if present.</summary>
    private readonly uint? _declaredPageCount;

    /// <summary>The next header offset.</summary>
    private int _headerOffset;

    /// <summary>The next payload offset in a random-access file.</summary>
    private int _dataOffset;

    /// <summary>The most recent standalone segment number, including its sentinel state.</summary>
    private long _lastNumber;

    /// <summary>Whether an end-of-file marker has been read.</summary>
    private bool _ended;

    /// <summary>Initializes a new instance of the <see cref="Jbig2SegmentReader"/> struct for a standalone file.</summary>
    /// <param name="source">The complete sequential or random-access file.</param>
    /// <param name="cancellationToken">Cancels parsing.</param>
    public Jbig2SegmentReader(ReadOnlySpan<byte> source, CancellationToken cancellationToken)
        : this(source, false, cancellationToken)
    {
    }

    /// <summary>Initializes a new instance of the <see cref="Jbig2SegmentReader"/> struct.</summary>
    /// <param name="source">The complete file, or one or more adjacent segments supplied by the embedding container.</param>
    /// <param name="embedded">True when the input starts directly at a segment header and need not contain an end-of-file marker.</param>
    /// <param name="cancellationToken">Cancels parsing.</param>
    /// <exception cref="InvalidDataException">The standalone header is invalid or incomplete.</exception>
    /// <exception cref="NotSupportedException">The standalone header uses unsupported format flags.</exception>
    public Jbig2SegmentReader(ReadOnlySpan<byte> source, bool embedded, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        _source = source;
        _embedded = embedded;
        _lastNumber = -1;
        if (embedded)
        {
            return;
        }

        if (!Matches(source))
        {
            throw new InvalidDataException("The JBIG2 file signature is missing.");
        }

        _headerOffset = sizeof(ulong);
        var flags = SegmentHeaders.Take(source, ref _headerOffset, 1)[0];
        if ((flags & ~(Sequential | UnknownPages | ExtendedTemplates)) != 0)
        {
            throw new NotSupportedException("The JBIG2 file uses unsupported header flags.");
        }

        if ((flags & UnknownPages) == 0)
        {
            _declaredPageCount = BinaryPrimitives.ReadUInt32BigEndian(SegmentHeaders.Take(source, ref _headerOffset, sizeof(uint)));
        }

        _randomAccess = (flags & Sequential) == 0;
        if (!_randomAccess)
        {
            return;
        }

        _headerEnd = LocateData(source, _headerOffset, cancellationToken);
        _dataOffset = _headerEnd;
    }

    /// <summary>Gets the page count stored in the file header, or null when it is omitted.</summary>
    public readonly uint? DeclaredPageCount => _declaredPageCount;

    /// <summary>Reads the next complete segment, including an end-of-file marker when present.</summary>
    /// <param name="segment">The located segment, or the default when no segments remain.</param>
    /// <param name="cancellationToken">Cancels parsing.</param>
    /// <returns>True when a segment was read.</returns>
    /// <exception cref="InvalidDataException">The next segment extends beyond the input or a random-access file has no end marker.</exception>
    public bool TryRead(out Jbig2Segment segment, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        segment = default;

        // T.88 §7.4.11 and Annex D. Sequential streams can end at a segment boundary without an EOF segment.
        if (_ended || (!_randomAccess && _headerOffset == _source.Length))
        {
            return false;
        }

        var nextHeader = _headerOffset;
        var headers = _randomAccess ? _source[.._headerEnd] : _source;
        var header = SegmentHeaders.Read(headers, ref nextHeader, cancellationToken);
        ValidateOrder(header.Number);
        var dataOffset = _randomAccess ? _dataOffset : nextHeader;
        var length = SegmentPayloads.GetLength(header, _source[dataOffset..], cancellationToken);
        var end = dataOffset + length;
        ValidateEnd(header.Type, end);
        _headerOffset = _randomAccess ? nextHeader : end;
        _dataOffset = end;
        _lastNumber = header.Number;
        _ended = header.Type == SegmentPayloads.EndOfFile;
        segment = new(
            header.Number,
            header.Type,
            header.Page,
            dataOffset,
            length,
            header.DataLength == SegmentPayloads.UnknownLength,
            header.ReferenceOffset,
            header.ReferenceCount);
        return true;
    }

    /// <summary>Checks for the T.88 standalone file signature.</summary>
    /// <param name="source">Bytes beginning at the possible signature.</param>
    /// <returns>True if the complete signature is present.</returns>
    internal static bool Matches(ReadOnlySpan<byte> source) =>
        source.Length >= sizeof(ulong) && BinaryPrimitives.ReadUInt64BigEndian(source) == Signature;

    /// <summary>Locates the end of the header table without allocating a segment index.</summary>
    /// <param name="source">The complete standalone file.</param>
    /// <param name="offset">The first segment header offset.</param>
    /// <param name="cancellationToken">Cancels the scan.</param>
    /// <returns>The first payload offset.</returns>
    private static int LocateData(ReadOnlySpan<byte> source, int offset, CancellationToken cancellationToken)
    {
        while (true)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var header = SegmentHeaders.Read(source, ref offset, cancellationToken);
            if (header.Type == SegmentPayloads.EndOfFile)
            {
                return offset;
            }
        }
    }

    /// <summary>Rejects duplicate or decreasing segment numbers in a standalone file.</summary>
    /// <param name="number">The current segment number.</param>
    /// <exception cref="InvalidDataException">A standalone segment number is out of order.</exception>
    private readonly void ValidateOrder(uint number)
    {
        if (!_embedded && number <= _lastNumber)
        {
            throw new InvalidDataException("The standalone JBIG2 segment numbers are not increasing.");
        }
    }

    /// <summary>Rejects an end marker before the last byte of the input.</summary>
    /// <param name="type">The current segment's type.</param>
    /// <param name="end">The end of the current payload.</param>
    /// <exception cref="InvalidDataException">Bytes follow the end-of-file segment.</exception>
    private readonly void ValidateEnd(byte type, int end)
    {
        if (type == SegmentPayloads.EndOfFile && end != _source.Length)
        {
            throw new InvalidDataException("Unexpected data follows the JBIG2 end-of-file segment.");
        }
    }
}
