// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers;
using HyperCodecs.Images;

namespace HyperCodecs.Tests;

/// <summary>Builds T.4 rows with deliberate invalid runs between valid synchronization codes.</summary>
internal static class CcittDamagedPageInput
{
    /// <summary>A distinct one-bit mode tag for 1D coding in T.4 mixed mode.</summary>
    private const ushort OneDimensional = 0b11;

    /// <summary>A distinct one-bit mode tag for 2D coding in T.4 mixed mode.</summary>
    private const ushort TwoDimensional = 0b10;

    /// <summary>The number of markers in a T.4 return-to-control sequence.</summary>
    private const int EndMarkers = 6;

    /// <summary>The selected coding of a test scan line.</summary>
    internal enum Scan
    {
        /// <summary>The one-dimensional all-white line.</summary>
        White = 0,

        /// <summary>The one-dimensional all-black line.</summary>
        Black = 1,

        /// <summary>A run that crosses the end of the line.</summary>
        Damaged = 2,

        /// <summary>One vertical-zero mode code, using an all-white preceding line.</summary>
        ReferToWhite = 3,

        /// <summary>Two vertical-zero codes, using an all-black preceding line.</summary>
        ReferToBlack = 4,

        /// <summary>A white line whose preceding synchronization code is missing.</summary>
        MissingMarker = 5,

        /// <summary>A valid first sample followed by a run that cannot fit.</summary>
        DamagedAfterSample = 6,
    }

    /// <summary>Writes the given T.4 line sequence and the configured end markers.</summary>
    /// <param name="rows">The intended coding of each line.</param>
    /// <param name="options">The PDF framing and scan width.</param>
    /// <param name="cancellationToken">Cancels writing.</param>
    /// <returns>The byte-aligned T.4 block.</returns>
    internal static byte[] Encode(ReadOnlySpan<Scan> rows, in CcittPdfFaxOptions options, CancellationToken cancellationToken)
    {
        var destination = new ArrayBufferWriter<byte>();
        var output = new FaxBitOutput<ArrayBufferWriter<byte>>(destination, false, cancellationToken);
        foreach (var row in rows)
        {
            cancellationToken.ThrowIfCancellationRequested();
            WriteRow(ref output, row, options, cancellationToken);
        }

        if (options.EndOfBlock)
        {
            for (var index = 0; index < EndMarkers; index++)
            {
                WriteSignal(ref output, options.EncodedByteAlign);
                if (options.EncodingScheme > 0)
                {
                    output.Write(OneDimensional);
                }
            }
        }

        output.Finish();
        return destination.WrittenSpan.ToArray();
    }

    /// <summary>Writes one known line or intentionally corrupts its coded length.</summary>
    /// <param name="output">The output bit writer.</param>
    /// <param name="row">The selected row coding.</param>
    /// <param name="options">The scan width, synchronization and mode rules.</param>
    /// <param name="token">Cancels code writes.</param>
    private static void WriteRow(scoped ref FaxBitOutput<ArrayBufferWriter<byte>> output, Scan row, in CcittPdfFaxOptions options, CancellationToken token)
    {
        if (row != Scan.MissingMarker)
        {
            WriteSignal(ref output, options.EncodedByteAlign);
        }

        var reference = row is Scan.ReferToWhite or Scan.ReferToBlack;
        if (options.EncodingScheme > 0)
        {
            output.Write(reference ? TwoDimensional : OneDimensional);
        }

        var width = options.Size.Width;
        switch (row)
        {
            case Scan.Black:
                {
                    FaxRunCodes.WriteRun(ref output, 0, false, token);
                    FaxRunCodes.WriteRun(ref output, width, true, token);
                    break;
                }

            case Scan.Damaged:
                {
                    FaxRunCodes.WriteRun(ref output, width + 1, false, token);
                    output.Write(ushort.MaxValue);
                    break;
                }

            case Scan.DamagedAfterSample:
                {
                    FaxRunCodes.WriteRun(ref output, 1, false, token);
                    FaxRunCodes.WriteRun(ref output, width, true, token);
                    output.Write(ushort.MaxValue);
                    break;
                }

            case Scan.ReferToBlack:
                {
                    output.Write(FaxModeCodes.GetVerticalCode(0));
                    output.Write(FaxModeCodes.GetVerticalCode(0));
                    break;
                }

            case Scan.ReferToWhite:
                {
                    output.Write(FaxModeCodes.GetVerticalCode(0));
                    break;
                }

            default:
                {
                    FaxRunCodes.WriteRun(ref output, width, false, token);
                    break;
                }
        }
    }

    /// <summary>Writes a T.4 EOL marker with optional byte-boundary fill.</summary>
    /// <param name="output">The output bit writer.</param>
    /// <param name="align">Whether the data after the marker starts on a byte boundary.</param>
    private static void WriteSignal(scoped ref FaxBitOutput<ArrayBufferWriter<byte>> output, bool align)
    {
        if (align)
        {
            output.AlignAfter(FaxBits.EndCodeWidth);
        }

        output.Write(FaxBitOutput<ArrayBufferWriter<byte>>.EndOfLine);
    }
}
