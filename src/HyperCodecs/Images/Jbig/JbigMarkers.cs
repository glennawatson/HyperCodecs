// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers.Binary;

namespace HyperCodecs.Images.Jbig;

/// <summary>Separates T.82 floating markers from protected stripe data.</summary>
internal static class JbigMarkers
{
    /// <summary>The marker introducer and byte requiring stuffing.</summary>
    internal const byte Escape = 0xff;

    /// <summary>The code of a normal stripe termination.</summary>
    internal const byte End = 0x02;

    /// <summary>The code of a stripe termination that resets the model.</summary>
    private const byte Reset = 0x03;

    /// <summary>The code of a new image height marker.</summary>
    private const byte NewLength = 0x05;

    /// <summary>The code of an adaptive template change.</summary>
    private const byte Move = 0x06;

    /// <summary>The code of a private comment.</summary>
    private const byte Comment = 0x07;

    /// <summary>The length of an escape and marker code.</summary>
    private const int MarkerBytes = sizeof(ushort);

    /// <summary>The length of a marker with a four-byte integer.</summary>
    private const int IntegerMarkerBytes = MarkerBytes + sizeof(uint);

    /// <summary>The length of a template movement marker.</summary>
    private const int MoveBytes = IntegerMarkerBytes + sizeof(ushort);

    /// <summary>Finds the actual image height for a variable-length stream.</summary>
    /// <param name="source">The stripe data and floating markers.</param>
    /// <param name="declaredHeight">The height limit in the image header.</param>
    /// <param name="cancellationToken">Cancels parsing.</param>
    /// <returns>The effective image height.</returns>
    /// <exception cref="InvalidDataException">A NEWLEN appears twice, extends the declared height or specifies zero rows.</exception>
    internal static uint ReadHeight(ReadOnlySpan<byte> source, uint declaredHeight, CancellationToken cancellationToken)
    {
        var height = declaredHeight;
        var foundLength = false;
        while (SeekMarker(ref source, cancellationToken))
        {
            var markerSize = GetMarkerSize(source);
            if (source[1] == NewLength)
            {
                height = BinaryPrimitives.ReadUInt32BigEndian(source[MarkerBytes..]);
                if (foundLength || height == 0 || height > declaredHeight)
                {
                    throw new InvalidDataException("The JBIG new image height is invalid.");
                }

                foundLength = true;
            }

            source = source[markerSize..];
        }

        return height;
    }

    /// <summary>Consumes the marker prefix, arithmetic payload and terminator for one stripe.</summary>
    /// <param name="source">The remainder of the image stream.</param>
    /// <param name="variableLength">Whether NEWLEN is allowed.</param>
    /// <param name="markers">The floating markers assigned to this stripe.</param>
    /// <param name="data">The escaped arithmetic payload.</param>
    /// <param name="cancellationToken">Cancels parsing.</param>
    /// <returns>Whether the terminator resets the model for its next stripe.</returns>
    /// <exception cref="InvalidDataException">No terminating marker was found.</exception>
    internal static bool ReadStripe(ref ReadOnlySpan<byte> source, bool variableLength, out ReadOnlySpan<byte> markers, out ReadOnlySpan<byte> data, CancellationToken cancellationToken)
    {
        var prefix = source;
        while (source.Length >= MarkerBytes && source[0] == Escape && IsFloating(source[1], variableLength))
        {
            cancellationToken.ThrowIfCancellationRequested();
            source = source[GetMarkerSize(source)..];
        }

        markers = prefix[..(prefix.Length - source.Length)];
        var remaining = source;
        while (SeekMarker(ref remaining, cancellationToken))
        {
            if (remaining[1] != 0)
            {
                data = source[..(source.Length - remaining.Length)];
                source = remaining;
                return ReadTerminator(ref source, variableLength);
            }

            remaining = remaining[MarkerBytes..];
        }

        throw new InvalidDataException("The JBIG stripe has no terminator.");
    }

    /// <summary>Finds the next adaptive template movement in a stripe prefix.</summary>
    /// <param name="markers">The remaining floating markers for the stripe.</param>
    /// <param name="cancellationToken">Cancels parsing.</param>
    /// <returns>The movement, or an end sentinel when exhausted.</returns>
    /// <exception cref="InvalidDataException">The template movement row exceeds the supported range.</exception>
    internal static JbigTemplateMove ReadMove(ref ReadOnlySpan<byte> markers, CancellationToken cancellationToken)
    {
        while (!markers.IsEmpty)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var marker = markers;
            markers = markers[GetMarkerSize(markers)..];
            if (marker[1] != Move)
            {
                continue;
            }

            var row = BinaryPrimitives.ReadUInt32BigEndian(marker[MarkerBytes..]);
            if (row == uint.MaxValue)
            {
                throw new InvalidDataException("The JBIG template change lies outside its stripe.");
            }

            return new(row, -(sbyte)marker[IntegerMarkerBytes], marker[IntegerMarkerBytes + 1]);
        }

        return new(uint.MaxValue, 0, 0);
    }

    /// <summary>Checks for the optional terminal NEWLEN and its empty stripe terminator.</summary>
    /// <param name="source">The bytes after the last expected stripe.</param>
    /// <param name="variableLength">Whether NEWLEN is allowed.</param>
    /// <exception cref="InvalidDataException">The remaining bytes do not match the permitted tail.</exception>
    internal static void ValidateTail(ReadOnlySpan<byte> source, bool variableLength)
    {
        if (variableLength && source.Length >= MarkerBytes && source[0] == Escape && source[1] == NewLength)
        {
            _ = ReadTerminator(ref source, variableLength);
        }

        if (!source.IsEmpty)
        {
            throw new InvalidDataException("Unexpected data follows the JBIG image.");
        }
    }

    /// <summary>Finds the next marker, validating its two-byte header.</summary>
    /// <param name="source">The remaining stripe data and markers.</param>
    /// <param name="cancellationToken">Cancels the search.</param>
    /// <returns>Whether a marker was found.</returns>
    /// <exception cref="InvalidDataException">The marker is truncated.</exception>
    private static bool SeekMarker(ref ReadOnlySpan<byte> source, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var offset = source.IndexOf(Escape);
        if (offset < 0)
        {
            return false;
        }

        source = source[offset..];
        if (source.Length < MarkerBytes)
        {
            throw new InvalidDataException("The JBIG marker is truncated.");
        }

        return true;
    }

    /// <summary>Identifies markers that can appear before stripe data.</summary>
    /// <param name="code">The marker code.</param>
    /// <param name="variableLength">Whether NEWLEN is allowed.</param>
    /// <returns>Whether the code designates a floating marker.</returns>
    private static bool IsFloating(byte code, bool variableLength) => code is Move or Comment || (variableLength && code == NewLength);

    /// <summary>Consumes a stripe terminator, allowing the fax profile's inline NEWLEN.</summary>
    /// <param name="source">The stream starting at the first marker after stripe data.</param>
    /// <param name="variableLength">Whether NEWLEN is allowed.</param>
    /// <returns>Whether the stripe ends with a reset.</returns>
    /// <exception cref="InvalidDataException">The terminating marker is truncated or invalid.</exception>
    private static bool ReadTerminator(ref ReadOnlySpan<byte> source, bool variableLength)
    {
        if (variableLength && source[1] == NewLength)
        {
            source = source[GetMarkerSize(source)..];
        }

        if (source.Length < MarkerBytes || source[0] != Escape || source[1] is not (End or Reset))
        {
            throw new InvalidDataException("The JBIG stripe terminator is invalid.");
        }

        var reset = source[1] == Reset;
        source = source[MarkerBytes..];
        return reset;
    }

    /// <summary>Reads the encoded length of a recognized marker.</summary>
    /// <param name="source">The stream starting at a marker.</param>
    /// <returns>The marker's full length in bytes.</returns>
    /// <exception cref="InvalidDataException">The marker code is unrecognized or its payload is truncated.</exception>
    private static int GetMarkerSize(ReadOnlySpan<byte> source)
    {
        var length = source[1] switch
        {
            0 or End or Reset => MarkerBytes,
            NewLength => IntegerMarkerBytes,
            Move => MoveBytes,
            Comment when source.Length >= IntegerMarkerBytes => IntegerMarkerBytes + (long)BinaryPrimitives.ReadUInt32BigEndian(source[MarkerBytes..]),
            _ => throw new InvalidDataException("Unrecognized or incomplete JBIG marker.")
        };

        if (length > source.Length)
        {
            throw new InvalidDataException("The JBIG marker payload is truncated.");
        }

        return (int)length;
    }
}
