// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Runtime.CompilerServices;

namespace HyperCodecs.Images.Jpeg2000;

/// <summary>Walks complete packets across a tile's part boundaries without copying encoded bytes (T.800 B.9).</summary>
internal ref struct Jpeg2000PacketStream
{
    /// <summary>The source that backs the tile's packet ranges.</summary>
    private readonly ReadOnlySpan<byte> _codestream;

    /// <summary>The indexed continuation ranges for all tiles.</summary>
    private readonly ReadOnlySpan<Jpeg2000TilePartsLink> _links;

    /// <summary>The packed header fragments indexed in the complete codestream.</summary>
    private readonly ReadOnlySpan<Jpeg2000PackedHeadersFragment> _fragments;

    /// <summary>Whether each part has its own packed headers in the main header.</summary>
    private readonly bool _usesMain;

    /// <summary>Whether this tile uses header fragments declared in its tile-parts.</summary>
    private readonly bool _usesTile;

    /// <summary>The effective initial POC marker for this tile.</summary>
    private readonly int _progression;

    /// <summary>The first continuation to inspect for additional tile-local POC markers.</summary>
    private readonly int _progressionParts;

    /// <summary>The remaining packet bytes of the current part.</summary>
    private ReadOnlySpan<byte> _available;

    /// <summary>The next part of this tile, or zero when none remains.</summary>
    private int _next;

    /// <summary>The current part's exclusive end in the backing source.</summary>
    private int _partEnd;

    /// <summary>The unconsumed packet headers in the current fragment.</summary>
    private ReadOnlySpan<byte> _header;

    /// <summary>The one-based index of the next packed header fragment.</summary>
    private int _nextHeader;

    /// <summary>The number of the part that introduced the current header fragment.</summary>
    private byte _headerPart;

    /// <summary>The number of the part containing the next packet body.</summary>
    private int _part;

    /// <summary>Whether packet bytes from the current tile-part have not yet been consumed.</summary>
    private bool _atPartStart;

    /// <summary>Whether the current packet body was indexed through physical EOF.</summary>
    private bool _abbreviatedPart;

    /// <summary>Initializes a new instance of the <see cref="Jpeg2000PacketStream"/> struct for a single part.</summary>
    /// <param name="packets">The part's encoded packets.</param>
    internal Jpeg2000PacketStream(ReadOnlySpan<byte> packets)
    {
        _codestream = packets;
        _available = packets;
        _partEnd = packets.Length;
    }

    /// <summary>Initializes a new instance of the <see cref="Jpeg2000PacketStream"/> struct for interleaved parts.</summary>
    /// <param name="codestream">The complete source codestream.</param>
    /// <param name="tile">The first part and optional PPT chain of this tile.</param>
    /// <param name="links">The validated continuation table.</param>
    /// <param name="fragments">The original byte ranges containing packed headers.</param>
    /// <param name="usesMain">Whether the codestream uses PPM.</param>
    /// <param name="mainProgression">The main-header POC offset, or zero when absent.</param>
    internal Jpeg2000PacketStream(
        ReadOnlySpan<byte> codestream,
        in Jpeg2000TilePartsEntry tile,
        ReadOnlySpan<Jpeg2000TilePartsLink> links,
        ReadOnlySpan<Jpeg2000PackedHeadersFragment> fragments,
        bool usesMain,
        int mainProgression)
    {
        var first = tile.First;
        _codestream = codestream;
        _links = links;
        _fragments = fragments;
        _usesMain = usesMain;
        _usesTile = tile.Packed.Start != 0;
        _progression = first.Progression != 0 ? first.Progression : mainProgression;
        _progressionParts = first.Progression != 0 ? first.Next : 0;
        _available = codestream.Slice(first.Offset, first.Length);
        _next = first.Next;
        _partEnd = first.Offset + first.Length;
        _abbreviatedPart = first.Abbreviated;
        CanRecover = tile.CanRecoverPackets;
        _atPartStart = true;
        _nextHeader = usesMain ? first.Packed : tile.Packed.Start;
        LoadFragment();
        SkipExhaustedParts();
    }

    /// <summary>Gets the packet bytes available before the next tile-part boundary.</summary>
    internal readonly ReadOnlySpan<byte> Available => _available;

    /// <summary>Gets the start of the current packet relative to the backing source.</summary>
    internal readonly int Offset => _partEnd - _available.Length;

    /// <summary>Gets the backing source for packet bodies that will be decoded later.</summary>
    internal readonly ReadOnlySpan<byte> Source => _codestream;

    /// <summary>Gets whether no further tile-part follows the current one.</summary>
    internal readonly bool AtLastPart => _next == 0;

    /// <summary>Gets whether the tile lacks data at the end of an embedded stream.</summary>
    internal readonly bool CanRecover { get; }

    /// <summary>Gets whether the header bytes are stored separately from the packet bodies.</summary>
    internal readonly bool UsesPackedHeaders => _usesMain || _usesTile;

    /// <summary>Gets whether the tile uses one or more explicit progression volumes.</summary>
    internal readonly bool HasProgressionChanges => _progression != 0;

    /// <summary>Gets the number of the tile-part carrying the current body.</summary>
    internal readonly int Part => _part;

    /// <summary>Gets whether the tile's headers and bodies have both been consumed.</summary>
    internal readonly bool IsComplete => _available.IsEmpty && _header.IsEmpty && _nextHeader == 0 && _next == 0;

    /// <summary>Gets whether traversal ended at a cut embedded packet.</summary>
    internal bool RecoveredEnd { readonly get; private set; }

    /// <summary>Enumerates progression volumes without retaining or copying their marker contents.</summary>
    /// <returns>The independent cursor over the applicable main or tile-part declarations.</returns>
    internal readonly Jpeg2000ProgressionVolumes Progressions() => new(_codestream, _links, _progression, _progressionParts);

    /// <summary>Counts the remaining packet bytes without counting intervening headers or other tiles.</summary>
    /// <returns>The remaining byte budget for this tile.</returns>
    internal readonly int RemainingBytes()
    {
        if (UsesPackedHeaders)
        {
            return PackedBytes();
        }

        var length = _available.Length;
        for (var next = _next; next != 0;)
        {
            var part = _links[next - 1];
            length += part.Length;
            next = part.Next;
        }

        return length;
    }

    /// <summary>Consumes whole packets and advances to the next nonempty part at a boundary.</summary>
    /// <param name="bytes">The number of bytes consumed in the current tile-part.</param>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal void Advance(int bytes)
    {
        _available = _available[bytes..];
        if (_available.IsEmpty && _next != 0)
        {
            SkipExhaustedParts();
        }
    }

    /// <summary>Opens one packet, leaving SOP in the body stream and EPH in its header stream.</summary>
    /// <param name="sequence">The index of the packet and its declared delimiters.</param>
    /// <returns>The header and body ranges and the codestream-relative body origin.</returns>
    /// <exception cref="EndOfStreamException">The embedded tile has no complete start for the next packet.</exception>
    internal readonly Jpeg2000PacketStreamPacket Open(scoped ref Jpeg2000PacketSequence sequence)
    {
        if (_abbreviatedPart && (sequence.Markers & Jpeg2000PacketMarkers.Start) != 0
            && _available.StartsWith<byte>([0xFF, 0x91]) && _available.Length < Jpeg2000PacketSequence.StartLength)
        {
            throw new EndOfStreamException("The embedded JPEG 2000 tile ends inside SOP.");
        }

        var defer = _usesTile && _atPartStart && _headerPart < _part;
        var prefix = sequence.ReadStart(_available, defer, out var deferred);
        var body = _available[prefix..];
        return new(UsesPackedHeaders ? _header : body, body, Offset + prefix, prefix, UsesPackedHeaders, deferred) { Abbreviated = _abbreviatedPart };
    }

    /// <summary>Discards only the unfinished packet at the recovered physical end.</summary>
    internal void FinishAbbreviated()
    {
        _available = [];
        _header = [];
        _nextHeader = 0;
        RecoveredEnd = true;
    }

    /// <summary>Consumes a complete packet and follows any completed tile-part, or stops at a cut packet.</summary>
    /// <param name="packet">The current bounded packet view.</param>
    /// <param name="consumed">The header and body byte counts, or the incomplete-packet result.</param>
    /// <exception cref="InvalidDataException">A nonempty packet would consume an SOP belonging to a later packet.</exception>
    internal void AdvancePacket(scoped Jpeg2000PacketStreamPacket packet, Jpeg2000LayerPacketLength consumed)
    {
        if (!consumed.IsComplete)
        {
            FinishAbbreviated();
            return;
        }

        if (!packet.Packed)
        {
            Advance(packet.Prefix + consumed.Header + consumed.Body);
            return;
        }

        if (packet.DeferredStart && consumed.Body != 0)
        {
            throw new InvalidDataException("Unexpected JPEG 2000 packet body before its tile-part SOP marker.");
        }

        var used = packet.Prefix + consumed.Body;
        _available = _available[used..];
        _atPartStart &= used == 0;
        _header = _header[consumed.Header..];
        LoadFragment();
        SkipExhaustedParts();
    }

    /// <summary>Counts the header bytes available to this tile, excluding headers belonging to other tiles.</summary>
    /// <returns>The remaining header byte budget.</returns>
    private readonly int PackedBytes()
    {
        var length = _header.Length + FragmentBytes(_nextHeader);
        if (_usesMain)
        {
            for (var next = _next; next != 0;)
            {
                ref readonly Jpeg2000TilePartsLink part = ref _links[next - 1];
                length += FragmentBytes(part.Packed);
                next = part.Next;
            }
        }

        return length;
    }

    /// <summary>Counts bytes in an indexed chain without touching the encoded bodies.</summary>
    /// <param name="next">The one-based head of the chain, or zero for no bytes.</param>
    /// <returns>The total byte count.</returns>
    private readonly int FragmentBytes(int next)
    {
        var length = 0;
        while (next != 0)
        {
            ref readonly Jpeg2000PackedHeadersFragment fragment = ref _fragments[next - 1];
            length += fragment.Length;
            next = fragment.Next;
        }

        return length;
    }

    /// <summary>Moves to the next complete packed header fragment already available to this tile.</summary>
    private void LoadFragment()
    {
        if (!_header.IsEmpty || _nextHeader == 0)
        {
            return;
        }

        ref readonly Jpeg2000PackedHeadersFragment fragment = ref _fragments[_nextHeader - 1];
        if (fragment.Part > _part)
        {
            return;
        }

        _header = _codestream.Slice(fragment.Offset, fragment.Length);
        _headerPart = fragment.Part;
        _nextHeader = fragment.Next;
    }

    /// <summary>Follows tile-part links, keeping PPM headers bounded by their own body part.</summary>
    private void SkipExhaustedParts()
    {
        while (_available.IsEmpty && _next != 0 && (!_usesMain || _header.IsEmpty))
        {
            var part = _links[_next - 1];
            _available = _codestream.Slice(part.Offset, part.Length);
            _partEnd = part.Offset + part.Length;
            _abbreviatedPart = part.Abbreviated;
            _next = part.Next;
            _part++;
            _atPartStart = true;
            if (_usesMain)
            {
                _nextHeader = part.Packed;
            }

            LoadFragment();
        }
    }
}
