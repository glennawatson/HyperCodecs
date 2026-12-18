// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers.Binary;
using HyperCodecs.Mp4;

namespace HyperCodecs.Mjpeg;

/// <summary>Locates the one or two JPEG 2000 codestreams of a motion sample.</summary>
/// <param name="first">The progressive picture or first stored field.</param>
/// <param name="second">The second field, if present.</param>
/// <param name="header">The optional JP2 header carried by a boxed picture.</param>
internal readonly ref struct MotionJpeg2000Sample(ReadOnlySpan<byte> first, ReadOnlySpan<byte> second, ReadOnlySpan<byte> header)
{
    /// <summary>The SOC word that begins a raw JPEG 2000 codestream.</summary>
    internal const ushort CodestreamStart = 0xFF4F;

    /// <summary>Gets the JPEG 2000 bytes of the progressive picture or first stored field.</summary>
    internal ReadOnlySpan<byte> First { get; } = first;

    /// <summary>Gets the second field's JPEG 2000 bytes, or an empty span.</summary>
    internal ReadOnlySpan<byte> Second { get; } = second;

    /// <summary>Gets the picture's optional JP2 header children.</summary>
    internal ReadOnlySpan<byte> Header { get; } = header;

    /// <summary>Finds the sample's codestream boxes or an unboxed picture used by some QuickTime writers.</summary>
    /// <param name="source">The bytes of one video sample.</param>
    /// <param name="fieldCount">The number of codestreams allowed by the track description.</param>
    /// <param name="token">Cancels scanning sample boxes.</param>
    /// <returns>The codestreams and any local header, all borrowing the encoded sample.</returns>
    /// <exception cref="InvalidDataException">A box is incomplete or the sample contains the wrong number of fields.</exception>
    internal static MotionJpeg2000Sample Read(ReadOnlySpan<byte> source, int fieldCount, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        if (fieldCount == 1 && IsCodestream(source))
        {
            return new(source, [], []);
        }

        var codestreamBox = Mp4Boxes.Type("jp2c"u8);
        var headerBox = Mp4Boxes.Type("jp2h"u8);
        var firstField = ReadOnlySpan<byte>.Empty;
        var secondField = ReadOnlySpan<byte>.Empty;
        var localHeader = ReadOnlySpan<byte>.Empty;
        var position = 0;
        while (Mp4Boxes.Next(source, ref position, source.Length, out var box))
        {
            token.ThrowIfCancellationRequested();
            var payload = source[box.Start..box.End];
            if (box.Type == codestreamBox)
            {
                AddField(ref firstField, ref secondField, payload);
            }
            else if (box.Type == headerBox)
            {
                localHeader = payload;
            }
        }

        if (position != source.Length || firstField.IsEmpty || (fieldCount == 1) != secondField.IsEmpty)
        {
            throw new InvalidDataException("The Motion JPEG 2000 sample does not match its declared picture or field layout.");
        }

        return new(firstField, secondField, localHeader);
    }

    /// <summary>Checks for the raw JPEG 2000 start-of-codestream marker.</summary>
    /// <param name="source">The encoded bytes.</param>
    /// <returns>Whether the first word is the SOC marker.</returns>
    internal static bool IsCodestream(ReadOnlySpan<byte> source) => source.Length >= sizeof(ushort) && BinaryPrimitives.ReadUInt16BigEndian(source) == CodestreamStart;

    /// <summary>Stores a nonempty codestream at the next available field position.</summary>
    /// <param name="first">Receives the first field.</param>
    /// <param name="second">Receives the second field.</param>
    /// <param name="payload">The bounded codestream box contents.</param>
    /// <exception cref="InvalidDataException">The sample contains an empty or extra codestream.</exception>
    private static void AddField(ref ReadOnlySpan<byte> first, ref ReadOnlySpan<byte> second, ReadOnlySpan<byte> payload)
    {
        if (payload.IsEmpty || !second.IsEmpty)
        {
            throw new InvalidDataException("A Motion JPEG 2000 sample contains an empty or extra codestream.");
        }

        if (first.IsEmpty)
        {
            first = payload;
        }
        else
        {
            second = payload;
        }
    }
}
