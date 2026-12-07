// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers.Binary;

namespace HyperCodecs.Images.Psd;

/// <summary>Reads the PackBits row table and expands rows independently.</summary>
internal static class PsdPackBits
{
    /// <summary>Reads the next row size from a PSD or PSB table.</summary>
    /// <param name="lengths">The table bytes starting with the next row length.</param>
    /// <param name="large">Whether the file uses four-byte row lengths.</param>
    /// <returns>The compressed row length.</returns>
    internal static uint ReadLength(ref ReadOnlySpan<byte> lengths, bool large) => large
        ? BinaryPrimitives.ReadUInt32BigEndian(PsdSections.Take(ref lengths, sizeof(uint)))
        : BinaryPrimitives.ReadUInt16BigEndian(PsdSections.Take(ref lengths, sizeof(ushort)));

    /// <summary>Expands one row, allowing padding commands that write no bytes.</summary>
    /// <param name="source">The encoded row.</param>
    /// <param name="destination">The exact space for the row.</param>
    /// <param name="cancellationToken">Cancels between runs.</param>
    /// <exception cref="InvalidDataException">The encoded runs do not fill exactly one row.</exception>
    internal static void Decode(ReadOnlySpan<byte> source, Span<byte> destination, CancellationToken cancellationToken)
    {
        while (!source.IsEmpty)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var command = unchecked((sbyte)source[0]);
            source = source[1..];
            if (command == sbyte.MinValue)
            {
                continue;
            }

            var count = Math.Abs((int)command) + 1;
            if (count > destination.Length)
            {
                throw new InvalidDataException("A Photoshop PackBits run exceeds its scanline.");
            }

            WriteRun(command, ref source, destination[..count]);
            destination = destination[count..];
        }

        if (!destination.IsEmpty)
        {
            throw new InvalidDataException("A Photoshop PackBits scanline is truncated.");
        }
    }

    /// <summary>Copies a literal run or repeats one sample byte.</summary>
    /// <param name="command">The signed PackBits control byte.</param>
    /// <param name="source">The available run payload.</param>
    /// <param name="destination">The output space for the run.</param>
    private static void WriteRun(sbyte command, ref ReadOnlySpan<byte> source, Span<byte> destination)
    {
        if (command < 0)
        {
            destination.Fill(PsdSections.Take(ref source, 1)[0]);
            return;
        }

        PsdSections.Take(ref source, (uint)destination.Length).CopyTo(destination);
    }
}
