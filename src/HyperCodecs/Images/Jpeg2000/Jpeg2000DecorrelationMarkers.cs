// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers.Binary;

namespace HyperCodecs.Images.Jpeg2000;

/// <summary>Reads CBD, MCO, MCC and MCT for the JPX Baseline array transform.</summary>
internal static class Jpeg2000DecorrelationMarkers
{
    /// <summary>The Part 2 and multiple component transform flags in Rsiz.</summary>
    internal const ushort Capability = 0x8100;

    /// <summary>The index of a referenced array without its array kind.</summary>
    internal const int ArrayIndexBits = Jpeg2000SamplePrecision.ByteBits;

    /// <summary>The MCT array kind for a decorrelation matrix.</summary>
    internal const int MatrixKind = 1 << ArrayIndexBits;

    /// <summary>The MCT array kind for additive offsets.</summary>
    internal const int OffsetKind = 2 << ArrayIndexBits;

    /// <summary>The CBD marker code.</summary>
    internal const ushort Depths = 0xFF78;

    /// <summary>The MCT marker code.</summary>
    internal const ushort Array = 0xFF74;

    /// <summary>The MCC marker code.</summary>
    internal const ushort Collection = 0xFF75;

    /// <summary>The MCO marker code.</summary>
    internal const ushort Ordering = 0xFF77;

    /// <summary>The high flag used for a shared precision or a two-byte component index.</summary>
    private const int DescriptorFlag = 0x8000;

    /// <summary>Bounds a marker scope without including packets or the ending delimiter.</summary>
    /// <param name="source">The complete codestream.</param>
    /// <param name="start">The first marker in the scope, or zero for no scope.</param>
    /// <param name="terminal">The marker terminating the scope.</param>
    /// <param name="token">Cancels header scanning.</param>
    /// <returns>The contiguous marker bytes.</returns>
    internal static ReadOnlySpan<byte> ReadScope(ReadOnlySpan<byte> source, int start, ushort terminal, CancellationToken token)
    {
        if (start == 0)
        {
            return default;
        }

        var cursor = start;
        while (true)
        {
            var next = cursor;
            if (Jpeg2000Header.ReadHeaderMarker(source, ref cursor, token) == terminal)
            {
                return source[start..next];
            }

            _ = Jpeg2000Header.ReadSegment(source, ref cursor);
        }
    }

    /// <summary>Reads the one main-header CBD and validates all its depths (A.3.6).</summary>
    /// <param name="main">The bounded main header.</param>
    /// <param name="token">Cancels scanning and validating precision values.</param>
    /// <returns>The reconstructed image component descriptors.</returns>
    /// <exception cref="InvalidDataException">The CBD is missing, malformed or duplicated.</exception>
    internal static Jpeg2000DecorrelationDepths ReadDepths(ReadOnlySpan<byte> main, CancellationToken token)
    {
        var payload = FindUnique(main, Depths, token);
        if (payload.Length <= sizeof(ushort))
        {
            throw new InvalidDataException("JPEG 2000 array decorrelation requires a complete CBD marker.");
        }

        var field = BinaryPrimitives.ReadUInt16BigEndian(payload);
        var count = field & (DescriptorFlag - 1);
        var descriptors = payload[sizeof(ushort)..];
        var expected = (field & DescriptorFlag) != 0 ? 1 : count;
        if (count is 0 or > Jpeg2000Header.MaximumCodestreamComponents || descriptors.Length != expected)
        {
            throw new InvalidDataException("Invalid JPEG 2000 reconstructed component count or precision table length.");
        }

        foreach (var descriptor in descriptors)
        {
            if (Jpeg2000SamplePrecision.Read(descriptor).Bits > Jpeg2000SamplePrecision.MaximumDeclaredBits)
            {
                throw new InvalidDataException("A JPEG 2000 CBD component has a reserved precision.");
            }
        }

        return new(count, descriptors);
    }

    /// <summary>Reads the effective MCO, giving a tile definition priority over the main header.</summary>
    /// <param name="main">The bounded main header.</param>
    /// <param name="tile">The bounded tile header.</param>
    /// <param name="token">Cancels header scanning.</param>
    /// <returns>The selected collection identifier, or -1 when decorrelation is disabled.</returns>
    /// <exception cref="InvalidDataException">The stage list length is invalid.</exception>
    /// <exception cref="NotSupportedException">The stage count exceeds JPX Baseline.</exception>
    internal static int ReadOrdering(ReadOnlySpan<byte> main, ReadOnlySpan<byte> tile, CancellationToken token)
    {
        var stages = FindUnique(tile, Ordering, token);
        if (stages.IsEmpty)
        {
            stages = FindUnique(main, Ordering, token);
        }

        if (stages.IsEmpty)
        {
            return -1;
        }

        if (stages.Length != stages[0] + 1)
        {
            throw new InvalidDataException("Invalid JPEG 2000 component transform stage list.");
        }

        return stages[0] switch
        {
            0 => -1,
            1 => stages[1],
            _ => throw new NotSupportedException("Multiple JPEG 2000 transform stages are outside JPX Baseline."),
        };
    }

    /// <summary>Parses the selected MCC collection from its assembled parameters (A.3.8).</summary>
    /// <param name="body">The parameters starting with the collection count.</param>
    /// <returns>The ordered component lists and referenced arrays.</returns>
    /// <exception cref="InvalidDataException">The collection is truncated or contains reserved flags.</exception>
    /// <exception cref="NotSupportedException">The collection count or transform is outside JPX Baseline.</exception>
    internal static Jpeg2000DecorrelationCollection ReadCollection(ReadOnlySpan<byte> body)
    {
        const byte ArrayDecorrelation = 1;
        const int ControlBytes = sizeof(byte) * 3;
        if (body.Length <= sizeof(ushort))
        {
            throw new InvalidDataException("Truncated JPEG 2000 transform collection.");
        }

        if (BinaryPrimitives.ReadUInt16BigEndian(body) != 1 || body[sizeof(ushort)] != ArrayDecorrelation)
        {
            throw new NotSupportedException("JPX Baseline requires one array decorrelation collection per transform stage.");
        }

        var position = sizeof(ushort) + sizeof(byte);
        var inputs = ReadIndices(body, ref position);
        var outputs = ReadIndices(body, ref position);
        var control = body[position..];
        if (control.Length != ControlBytes || control[0] > 1)
        {
            throw new InvalidDataException("Invalid JPEG 2000 array decorrelation control fields.");
        }

        return control[0] == 0
            ? new(inputs, outputs, control[^1], control[1])
            : throw new NotSupportedException("Reversible array decorrelation is outside JPX Baseline.");
    }

    /// <summary>Reads and bounds one component index list.</summary>
    /// <param name="body">The complete collection parameters.</param>
    /// <param name="position">The next unread byte.</param>
    /// <returns>The bounded index list.</returns>
    /// <exception cref="InvalidDataException">The list has invalid length or count.</exception>
    private static Jpeg2000DecorrelationIndices ReadIndices(ReadOnlySpan<byte> body, scoped ref int position)
    {
        if (body.Length - position < sizeof(ushort))
        {
            throw new InvalidDataException("Truncated JPEG 2000 component index count.");
        }

        var field = BinaryPrimitives.ReadUInt16BigEndian(body[position..]);
        position += sizeof(ushort);
        var count = field & (DescriptorFlag - 1);
        var width = (field & DescriptorFlag) == 0 ? sizeof(byte) : sizeof(ushort);
        var length = count * width;
        if (count is 0 or > Jpeg2000Header.MaximumCodestreamComponents || length > body.Length - position)
        {
            throw new InvalidDataException("Invalid JPEG 2000 component index list length.");
        }

        var bytes = body.Slice(position, length);
        position += length;
        return new(bytes, width);
    }

    /// <summary>Finds a singleton delimiter in one bounded marker scope.</summary>
    /// <param name="scope">The bounded marker bytes.</param>
    /// <param name="wanted">The requested marker code.</param>
    /// <param name="token">Cancels scanning the header.</param>
    /// <returns>The unique payload, or empty if not present.</returns>
    /// <exception cref="InvalidDataException">The marker is empty or repeated.</exception>
    private static ReadOnlySpan<byte> FindUnique(ReadOnlySpan<byte> scope, ushort wanted, CancellationToken token)
    {
        var cursor = 0;
        ReadOnlySpan<byte> found = default;
        while (cursor < scope.Length)
        {
            token.ThrowIfCancellationRequested();
            var marker = Jpeg2000Header.ReadHeaderMarker(scope, ref cursor, token);
            var payload = Jpeg2000Header.ReadSegment(scope, ref cursor);
            if (marker != wanted)
            {
                continue;
            }

            if (payload.IsEmpty || !found.IsEmpty)
            {
                throw new InvalidDataException("A JPEG 2000 transform header is empty or duplicated.");
            }

            found = payload;
        }

        return found;
    }
}
