// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Text;

namespace HyperCodecs.Tests;

/// <summary>Assembles literal FITS cards and bytes independently of the codec.</summary>
internal static class FitsTestFiles
{
    /// <summary>The byte count of a FITS logical record.</summary>
    internal const int Block = 2880;

    /// <summary>The byte count of a FITS header card.</summary>
    internal const int Card = 80;

    /// <summary>Builds a sample primary array with a known unsigned byte raster.</summary>
    /// <returns>The complete padded file.</returns>
    internal static byte[] ByteImage() =>
        HeaderDataUnit(
            [0x00, 0x40, 0x80, 0xFF],
            [
            "SIMPLE  =                    T",
            "BITPIX  =                    8",
            "NAXIS   =                    2",
            "NAXIS1  =                    2",
            "NAXIS2  =                    2",
            "EXTEND  =                    T",
        ]);

    /// <summary>Builds a sample signed array with scaling and a BLANK marker.</summary>
    /// <returns>The complete padded file.</returns>
    internal static byte[] CalibratedImage() =>
        HeaderDataUnit(
            [0xFF, 0xFF, 0x00, 0x02, 0x80, 0x00, 0x00, 0x03],
            [
            "SIMPLE  =                    T",
            "BITPIX  =                   16",
            "NAXIS   =                    2",
            "NAXIS1  =                    2",
            "NAXIS2  =                    2",
            "BSCALE  = 2D+0 / calibrated slope",
            "BZERO   = 1.5D+0",
            "BLANK   =               -32768",
        ]);

    /// <summary>Constructs a header data unit from explicit header lines followed by its padded data block.</summary>
    /// <param name="data">The independently supplied FITS sample bytes.</param>
    /// <param name="cards">The full header cards before END.</param>
    /// <returns>The complete header data unit.</returns>
    internal static byte[] HeaderDataUnit(ReadOnlySpan<byte> data, ReadOnlySpan<string> cards)
    {
        var headerBytes = Padded((cards.Length + 1) * Card);
        var file = new byte[headerBytes + Padded(data.Length)];
        var header = file.AsSpan(0, headerBytes);
        header.Fill((byte)' ');
        for (var index = 0; index < cards.Length; index++)
        {
            _ = Encoding.ASCII.GetBytes(cards[index], header.Slice(index * Card, Card));
        }

        "END"u8.CopyTo(header[(cards.Length * Card)..]);
        data.CopyTo(file.AsSpan(headerBytes));
        return file;
    }

    /// <summary>Determines the minimum storage for complete logical FITS records.</summary>
    /// <param name="bytes">The unpadded length of a test segment.</param>
    /// <returns>The length including FITS padding.</returns>
    private static int Padded(int bytes) => ((bytes + Block - 1) / Block) * Block;
}
