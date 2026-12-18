// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using HyperCodecs.Containers.MpegTs;
using HyperCodecs.H264;

namespace HyperCodecs.Containers.MpegProgram;

/// <summary>
/// Finds where the access units of an H.264 byte stream start (ISO/IEC 14496-10, 7.4.1.2.3) and gives each the presentation time of the
/// Packetized elementary stream packet it starts in. A program stream cuts a stream into packets of a fixed size, so one packet can hold several access
/// units and an access unit can span packets; only the first access unit to start in a packet is timed.
/// </summary>
/// <param name="segments">The stream's payloads in order.</param>
/// <param name="starts">Receives the access units' starts.</param>
internal sealed class MpegProgramAccessUnitScan(ContainerPooledList<MpegProgramVideoSegment> segments, ContainerPooledList<MpegTsUnit> starts)
{
    /// <summary>The bytes asked of the file window for each step: more than the most a step looks beyond a start code.</summary>
    internal const int ChunkMinimum = 64;

    /// <summary>The bytes of a start code prefix.</summary>
    private const int PrefixLength = 3;

    /// <summary>The bytes from the start of a start code to the end of what is read of the unit: the prefix, the header byte and the byte after it.</summary>
    private const int UnitReach = PrefixLength + 2;

    /// <summary>The bytes of a chunk kept for the next one when it ends without a whole start code, one more than a start code with its zero byte.</summary>
    private const int ResumeOverlap = UnitReach - 1;

    /// <summary>The bit of the header byte that must be zero.</summary>
    private const int ForbiddenBit = 0x80;

    /// <summary>The first network abstraction layer unit type of the units that start an access unit after a slice (types 14 to 18).</summary>
    private const int FirstPrefixType = 14;

    /// <summary>The last network abstraction layer unit type of the units that start an access unit after a slice.</summary>
    private const int LastPrefixType = 18;

    /// <summary>The last network abstraction layer unit type of a slice, including the three data partitions.</summary>
    private const int LastSliceType = 5;

    /// <summary>The bit of the byte after a slice's header that says the slice starts at the first macroblock: <c>first_mb_in_slice</c> coded as 0 is a single one bit.</summary>
    private const int FirstMacroblockBit = 0x80;

    /// <summary>The index of the payload the last start fell in.</summary>
    private int _segmentIndex;

    /// <summary>The index of the payload whose time was last given to an access unit, or -1.</summary>
    private int _timedSegment = -1;

    /// <summary>Whether a slice of the access unit being read has been seen, so a unit that starts a picture starts the next access unit.</summary>
    private bool _hasSlice;

    /// <summary>Checks for a unit that comes before the slices of a picture: supplemental enhancement information, parameter sets and the prefix units.</summary>
    /// <param name="type">The network abstraction layer unit type.</param>
    /// <returns>Whether the unit starts the next access unit when it follows a slice.</returns>
    internal static bool IsPictureHeader(int type) =>
        type is >= H264NetworkAbstractionLayer.SupplementalEnhancementInformation and <= H264NetworkAbstractionLayer.PictureParameterSet
            or >= FirstPrefixType and <= LastPrefixType;

    /// <summary>Finds the access unit starts in a chunk of the stream.</summary>
    /// <param name="chunk">The bytes from <paramref name="position"/>, at least <see cref="ChunkMinimum"/> of them unless the stream ends first.</param>
    /// <param name="position">The stream offset of the chunk.</param>
    /// <param name="isLast">Whether the chunk reaches the stream's end.</param>
    /// <returns>The offset to read the next chunk from, one byte before the first start code not yet read so its zero byte is seen.</returns>
    internal long Scan(ReadOnlySpan<byte> chunk, long position, bool isLast)
    {
        ReadOnlySpan<byte> prefix = [0, 0, 1];
        var from = 0;
        while (true)
        {
            var found = chunk[from..].IndexOf(prefix);
            if (found < 0)
            {
                return position + Math.Max(chunk.Length - ResumeOverlap, 1);
            }

            var index = from + found;
            if (!isLast && index + UnitReach > chunk.Length)
            {
                return position + Math.Max(index - 1, 1);
            }

            if (index + PrefixLength < chunk.Length)
            {
                var hasZero = index > 0 && chunk[index - 1] == 0;
                var next = index + UnitReach <= chunk.Length ? chunk[index + PrefixLength + 1] : (byte)0;
                Read(chunk[index + PrefixLength], next, position + index - (hasZero ? 1 : 0));
            }

            from = index + PrefixLength;
        }
    }

    /// <summary>Checks one unit and adds an access unit start when it begins one.</summary>
    /// <param name="header">The unit's header byte.</param>
    /// <param name="next">The byte after the header, which holds the first bit of a slice's header.</param>
    /// <param name="offset">The stream offset of the unit's start code, with its zero byte when it has one.</param>
    private void Read(byte header, byte next, long offset)
    {
        if ((header & ForbiddenBit) != 0)
        {
            return;
        }

        var type = H264NetworkAbstractionLayer.TypeOf(header);
        var isSlice = type is >= H264NetworkAbstractionLayer.Slice and <= LastSliceType;
        var startsNewPicture = type == H264NetworkAbstractionLayer.AccessUnitDelimiter
            || (_hasSlice && (IsPictureHeader(type) || (isSlice && (next & FirstMacroblockBit) != 0)));
        if (startsNewPicture || starts.Count == 0)
        {
            Add(offset);
            _hasSlice = false;
        }

        _hasSlice |= isSlice;
    }

    /// <summary>Adds an access unit start.</summary>
    /// <param name="offset">The stream offset of the start.</param>
    private void Add(long offset)
    {
        while (segments.Items[_segmentIndex].VideoEnd <= offset)
        {
            _segmentIndex++;
        }

        // The packetized elementary stream packet's time belongs to the first access unit to start in it.
        long? timestamp = null;
        if (_segmentIndex != _timedSegment)
        {
            timestamp = segments.Items[_segmentIndex].PresentationTimestamp;
            _timedSegment = timestamp is null ? _timedSegment : _segmentIndex;
        }

        starts.Add(new(offset, timestamp, false));
    }
}
