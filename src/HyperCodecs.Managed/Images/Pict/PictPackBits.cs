// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Images.Pict;

/// <summary>Expands one PackBits row of bytes or big-endian words.</summary>
internal static class PictPackBits
{
    /// <summary>Expands exactly one row, accepting PackBits no-op controls.</summary>
    /// <param name="encoded">The bounded compressed scan line.</param>
    /// <param name="row">The destination sized to the full decoded scan line.</param>
    /// <param name="unit">The number of bytes per encoded sample.</param>
    /// <exception cref="InvalidDataException">The compressed data does not fit the scan line exactly.</exception>
    internal static void Unpack(ReadOnlySpan<byte> encoded, Span<byte> row, int unit)
    {
        var reader = new PictReader(encoded);
        var consumed = 0;
        while (consumed < encoded.Length)
        {
            var operationCode = (sbyte)reader.ReadByte();
            consumed++;
            if (operationCode == sbyte.MinValue)
            {
                continue;
            }

            var runBytes = (Math.Abs(operationCode) + 1) * unit;
            if (runBytes > row.Length)
            {
                throw new InvalidDataException("PICT PackBits overfills its scan line.");
            }

            var literalBytes = operationCode < 0 ? unit : runBytes;
            var data = reader.Read(literalBytes);
            consumed += literalBytes;
            ExpandRun(data, row[..runBytes]);
            row = row[runBytes..];
        }

        if (!row.IsEmpty)
        {
            throw new InvalidDataException("PICT PackBits does not fill its scan line.");
        }
    }

    /// <summary>Copies one literal run or repeats a single sample.</summary>
    /// <param name="data">The literal run or repeated sample.</param>
    /// <param name="run">The output slice for this run.</param>
    private static void ExpandRun(ReadOnlySpan<byte> data, Span<byte> run)
    {
        if (data.Length == 1)
        {
            run.Fill(data[0]);
            return;
        }

        for (var offset = 0; offset < run.Length; offset += data.Length)
        {
            data.CopyTo(run[offset..]);
        }
    }
}
