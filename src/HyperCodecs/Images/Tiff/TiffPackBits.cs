// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Images.Tiff;

/// <summary>Decodes the independent PackBits rows defined by TIFF 6.0 section 9.</summary>
internal static class TiffPackBits
{
    /// <summary>Expands PackBits runs without crossing a scanline boundary.</summary>
    /// <param name="source">The encoded segment bytes.</param>
    /// <param name="output">The complete packed rows.</param>
    /// <param name="rows">The number of packed rows.</param>
    /// <param name="cancellationToken">Cancels PackBits decoding.</param>
    /// <exception cref="InvalidDataException">The encoded stream contains data after the final row.</exception>
    internal static void Decode(ReadOnlySpan<byte> source, Span<byte> output, int rows, CancellationToken cancellationToken)
    {
        var rowBytes = output.Length / rows;
        for (var row = 0; row < rows; row++)
        {
            var remaining = output.Slice(row * rowBytes, rowBytes);
            while (!remaining.IsEmpty)
            {
                cancellationToken.ThrowIfCancellationRequested();
                ReadRun(ref source, ref remaining);
            }
        }

        foreach (var filler in source)
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (filler != unchecked((byte)sbyte.MinValue))
            {
                throw new InvalidDataException("TIFF PackBits contains data after its final row.");
            }
        }
    }

    /// <summary>Consumes one literal block, repeated byte, or no-op code.</summary>
    /// <param name="source">The unread encoded bytes.</param>
    /// <param name="output">The unwritten bytes in the active row.</param>
    /// <exception cref="InvalidDataException">The encoded run is truncated or exceeds the output row.</exception>
    private static void ReadRun(ref ReadOnlySpan<byte> source, ref Span<byte> output)
    {
        if (source.IsEmpty)
        {
            throw new InvalidDataException("Truncated TIFF PackBits run.");
        }

        var command = (sbyte)source[0];
        source = source[1..];
        if (command == sbyte.MinValue)
        {
            return;
        }

        var repeated = command < 0;
        var count = Math.Abs((int)command) + 1;
        var consumed = repeated ? 1 : count;
        if (count > output.Length || consumed > source.Length)
        {
            throw new InvalidDataException("A TIFF PackBits run exceeds the encoded data or the row boundary.");
        }

        if (repeated)
        {
            output[..count].Fill(source[0]);
        }
        else
        {
            source[..count].CopyTo(output);
        }

        source = source[consumed..];
        output = output[count..];
    }
}
