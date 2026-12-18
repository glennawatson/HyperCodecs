// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Images.IffIlbm;

/// <summary>Expands the independent ByteRun1 unit for each plane row.</summary>
internal static class IlbmByteRuns
{
    /// <summary>The signed control byte that does not consume an output sample.</summary>
    private const byte NoOperation = 0x80;

    /// <summary>Fills one plane row, leaving the byte cursor at the next plane.</summary>
    /// <param name="source">The encoded BODY data.</param>
    /// <param name="offset">The cursor in the BODY.</param>
    /// <param name="plane">One word-aligned plane row.</param>
    /// <param name="cancellationToken">Cancels expansion, including long sequences of no-operations.</param>
    /// <exception cref="InvalidDataException">A plane row has no terminating run.</exception>
    internal static void Expand(ReadOnlySpan<byte> source, ref int offset, Span<byte> plane, CancellationToken cancellationToken)
    {
        while (!plane.IsEmpty)
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (offset >= source.Length)
            {
                throw new InvalidDataException("Truncated ILBM ByteRun1 control byte.");
            }

            var control = source[offset];
            offset++;
            if (control != NoOperation)
            {
                plane = ExpandRun(source, ref offset, plane, unchecked((sbyte)control));
            }
        }
    }

    /// <summary>Rejects encoded runs beyond the final plane row.</summary>
    /// <param name="remaining">The unread BODY bytes.</param>
    /// <param name="cancellationToken">Cancels scanning the unread bytes.</param>
    /// <exception cref="InvalidDataException">At least one control byte begins another run.</exception>
    internal static void ValidateEnd(ReadOnlySpan<byte> remaining, CancellationToken cancellationToken)
    {
        foreach (var control in remaining)
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (control != NoOperation)
            {
                throw new InvalidDataException("The ILBM BODY contains data beyond the last plane.");
            }
        }
    }

    /// <summary>Expands a literal or repeat run within a single plane row.</summary>
    /// <param name="source">The encoded BODY.</param>
    /// <param name="offset">The next encoded byte after the control.</param>
    /// <param name="plane">The unfilled bytes of the plane row.</param>
    /// <param name="control">The signed run control.</param>
    /// <returns>The plane bytes remaining after the run.</returns>
    /// <exception cref="InvalidDataException">The run exceeds the plane or source length.</exception>
    private static Span<byte> ExpandRun(ReadOnlySpan<byte> source, scoped ref int offset, Span<byte> plane, sbyte control)
    {
        var count = Math.Abs((int)control) + 1;
        var required = control < 0 ? 1 : count;
        if (count > plane.Length || required > source.Length - offset)
        {
            throw new InvalidDataException("An ILBM ByteRun1 run crosses a plane or BODY boundary.");
        }

        var target = plane[..count];
        if (control < 0)
        {
            target.Fill(source[offset]);
        }
        else
        {
            source.Slice(offset, count).CopyTo(target);
        }

        offset += required;
        return plane[count..];
    }
}
