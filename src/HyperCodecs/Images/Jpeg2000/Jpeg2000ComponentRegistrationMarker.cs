// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers;
using System.Buffers.Binary;

namespace HyperCodecs.Images.Jpeg2000;

/// <summary>Reads and writes the T.800 A.9.1 component-registration marker.</summary>
internal static class Jpeg2000ComponentRegistrationMarker
{
    /// <summary>The main-header component registration marker code.</summary>
    internal const ushort Code = 0xFF63;

    /// <summary>The denominator for an offset measured in a component-grid interval.</summary>
    internal const int Denominator = ushort.MaxValue + 1;

    /// <summary>The payload bytes per component, in horizontal then vertical order.</summary>
    private const int RecordBytes = sizeof(uint);

    /// <summary>Checks the encoder's optional registration array before it writes any headers.</summary>
    /// <param name="count">The requested number of registrations, or zero when omitted.</param>
    /// <param name="components">The number of native components that will be written.</param>
    internal static void ValidateCount(int count, int components)
    {
        if (count == 0)
        {
            return;
        }

        const int MaximumRegistrations = (ushort.MaxValue - sizeof(ushort)) / RecordBytes;
        ArgumentOutOfRangeException.ThrowIfGreaterThan(count, MaximumRegistrations, nameof(Jpeg2000EncodingOptions.ComponentRegistrations));
        ArgumentOutOfRangeException.ThrowIfNotEqual(count, components, nameof(Jpeg2000EncodingOptions.ComponentRegistrations));
    }

    /// <summary>Records the one allowed main-header CRG segment after checking the SIZ component count.</summary>
    /// <param name="previous">The previous registration length-field offset, or zero.</param>
    /// <param name="offset">The current marker's length-field offset.</param>
    /// <param name="length">The number of bytes in the marker payload.</param>
    /// <param name="components">The number of components declared in SIZ.</param>
    /// <returns>The location of the valid marker length field.</returns>
    /// <exception cref="InvalidDataException">The codestream contains a duplicate or incorrectly sized CRG.</exception>
    internal static int Record(int previous, int offset, int length, int components) => previous == 0 && length == components * RecordBytes
        ? offset
        : throw new InvalidDataException("The JPEG 2000 main header has a duplicate or incorrectly sized CRG marker.");

    /// <summary>Copies each exact big-endian offset pair.</summary>
    /// <param name="payload">The already validated CRG payload.</param>
    /// <param name="destination">One slot per component.</param>
    /// <param name="token">Cancels copying the registrations.</param>
    internal static void Read(ReadOnlySpan<byte> payload, Span<Jpeg2000ComponentRegistration> destination, CancellationToken token)
    {
        foreach (ref var registration in destination)
        {
            token.ThrowIfCancellationRequested();
            registration = new(BinaryPrimitives.ReadUInt16BigEndian(payload), BinaryPrimitives.ReadUInt16BigEndian(payload[sizeof(ushort)..]));
            payload = payload[RecordBytes..];
        }
    }

    /// <summary>Writes a valid CRG before the first SOT, when the caller supplies offsets.</summary>
    /// <param name="writer">The codestream output.</param>
    /// <param name="registrations">One horizontal and vertical pair per component, or empty to omit CRG.</param>
    internal static void Write(IBufferWriter<byte> writer, ReadOnlySpan<Jpeg2000ComponentRegistration> registrations)
    {
        if (registrations.IsEmpty)
        {
            return;
        }

        var length = sizeof(ushort) + (registrations.Length * RecordBytes);
        var segment = writer.GetSpan(sizeof(ushort) + length);
        BinaryPrimitives.WriteUInt16BigEndian(segment, Code);
        BinaryPrimitives.WriteUInt16BigEndian(segment[sizeof(ushort)..], (ushort)length);
        var body = segment[sizeof(uint)..];
        foreach (var (horizontal, vertical) in registrations)
        {
            BinaryPrimitives.WriteUInt16BigEndian(body, horizontal);
            BinaryPrimitives.WriteUInt16BigEndian(body[sizeof(ushort)..], vertical);
            body = body[RecordBytes..];
        }

        writer.Advance(sizeof(ushort) + length);
    }
}
