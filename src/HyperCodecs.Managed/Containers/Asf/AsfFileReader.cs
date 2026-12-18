// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers;
using System.Buffers.Binary;

namespace HyperCodecs.Containers.Asf;

/// <summary>Reads an ASF file: its header object, data object and the indexes after it.</summary>
internal static class AsfFileReader
{
    /// <summary>The bytes of the data object before its first packet: the identifier, the size, a file identifier, the packet count and a reserved word.</summary>
    private const int DataPrefixLength = 50;

    /// <summary>The offset in the data object of the packet count.</summary>
    private const int PacketCountField = 40;

    /// <summary>The 100 nanosecond units in a second.</summary>
    private const double UnitsPerSecond = 10_000_000;

    /// <summary>The milliseconds in a second.</summary>
    private const double MillisecondsPerSecond = 1000;

    /// <summary>Reads an ASF file.</summary>
    /// <param name="window">The file.</param>
    /// <param name="start">The offset of the file's first byte.</param>
    /// <param name="cancellationToken">A token that stops the scan.</param>
    /// <returns>The media objects and tracks; the caller owns the pooled arrays.</returns>
    /// <exception cref="InvalidDataException">The file is not ASF, has no data object, or has no stream this library exposes.</exception>
    internal static AsfFileIndex Read(FileWindow window, long start, CancellationToken cancellationToken)
    {
        var table = ArrayPool<AsfStream>.Shared.Rent(AsfStream.Slots);
        try
        {
            var streams = table.AsSpan(0, AsfStream.Slots);
            streams.Clear();
            var header = AsfHeaderReader.Read(window, start, streams);
            var data = ReadDataObject(window, header.End);
            var scan = AsfDataScanner.Scan(window, data.Range, header.Properties, streams, cancellationToken);
            var seek = data.IsComplete ? AsfIndexReader.Read(window, data.Range.End, data.Range.Start, header.Properties, header.SeekStream) : null;
            return new(scan, header.Tracks, header.SeekTrack, DurationOf(header.Properties, scan.End), seek);
        }
        finally
        {
            ArrayPool<AsfStream>.Shared.Return(table, true);
        }
    }

    /// <summary>Reads the data object that follows the header object.</summary>
    /// <param name="window">The file.</param>
    /// <param name="offset">The file offset of the data object.</param>
    /// <returns>Where the packets lie.</returns>
    /// <exception cref="InvalidDataException">No data object lies at the offset.</exception>
    private static AsfDataObject ReadDataObject(FileWindow window, long offset)
    {
        if (AsfObjectHeader.Read(window, offset, window.Length) is not { } data || data.Identifier != AsfGuids.Data || data.Size < DataPrefixLength || data.Offset > window.Length - DataPrefixLength)
        {
            throw new InvalidDataException("The ASF header is not followed by a data object.");
        }

        var count = BinaryPrimitives.ReadUInt64LittleEndian(window.Get(data.Offset + PacketCountField, sizeof(ulong)));
        var complete = data.FitsWithin(window.Length);
        return new(new(data.Offset + DataPrefixLength, complete ? data.Next : window.Length, (long)Math.Min(count, long.MaxValue)), complete);
    }

    /// <summary>Works out how long the file plays.</summary>
    /// <param name="properties">The file properties.</param>
    /// <param name="lastEnd">The time in seconds at which the last media object ends.</param>
    /// <returns>The play duration less the preroll, or the end of the last media object when the file does not say.</returns>
    private static double DurationOf(in AsfFileProperties properties, double lastEnd)
    {
        var declared = (properties.PlayDuration / UnitsPerSecond) - (properties.PrerollMilliseconds / MillisecondsPerSecond);
        return declared > 0 ? declared : lastEnd;
    }
}
