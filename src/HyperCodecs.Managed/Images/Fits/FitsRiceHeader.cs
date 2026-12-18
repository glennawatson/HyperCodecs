// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Images.Fits;

/// <summary>Reads the indexed RICE_1 parameters defined by FITS Tiled Image Compression section 6.1.</summary>
internal static class FitsRiceHeader
{
    /// <summary>Reads the Rice block length and checks the compressed sample width.</summary>
    /// <param name="header">The binary table header.</param>
    /// <param name="type">The stored sample type.</param>
    /// <param name="token">Cancels scanning.</param>
    /// <returns>The number of samples per Rice block.</returns>
    /// <exception cref="InvalidDataException">The Rice parameters are invalid for the stored sample representation.</exception>
    internal static int Read(ReadOnlySpan<byte> header, FitsSampleType type, CancellationToken token)
    {
        var names = ReadNames(header, token);
        var blockSize = names.BlockSize == 0 ? FitsRiceFormat.DefaultBlockSize : ReadValue(header, names.BlockSize, token);
        var width = names.Width == 0 ? FitsRiceFormat.DefaultSampleBytes : ReadValue(header, names.Width, token);
        if (blockSize is not (FitsRiceFormat.DefaultBlockSize or FitsRiceFormat.SmallBlockSize) || width != FitsSampleStorage.Width(type))
        {
            throw new InvalidDataException("FITS Rice parameters do not match a supported block and sample width.");
        }

        return blockSize;
    }

    /// <summary>Finds the cards naming the Rice parameters before reading their indexed values.</summary>
    /// <param name="header">The binary table header.</param>
    /// <param name="token">Cancels scanning.</param>
    /// <returns>The ends of the name cards, or zero when absent.</returns>
    private static CardEnds ReadNames(ReadOnlySpan<byte> header, CancellationToken token)
    {
        var block = 0;
        var width = 0;
        var offset = 0;
        while (true)
        {
            var card = FitsHeaderCards.Read(header, ref offset, token);
            var key = FitsHeaderCards.Name(card);
            if (key.SequenceEqual("END     "u8))
            {
                return new(block, width);
            }

            if (!key.StartsWith("ZNAME"u8))
            {
                continue;
            }

            var name = FitsHeaderCards.Quoted(card);
            if (name.SequenceEqual("BLOCKSIZE"u8))
            {
                block = offset;
            }
            else if (name.SequenceEqual("BYTEPIX"u8))
            {
                width = offset;
            }
        }
    }

    /// <summary>Finds the ZVALn paired with a parameter, regardless of card order.</summary>
    /// <param name="header">The binary table header.</param>
    /// <param name="nameEnd">The offset directly after the name card.</param>
    /// <param name="token">Cancels scanning.</param>
    /// <returns>The paired positive integer.</returns>
    /// <exception cref="InvalidDataException">The parameter is missing or outside the supported bounds.</exception>
    private static int ReadValue(ReadOnlySpan<byte> header, int nameEnd, CancellationToken token)
    {
        var offset = 0;
        var keyName = FitsHeaderCards.Name(header.Slice(nameEnd - FitsFraming.CardBytes, FitsFraming.CardBytes));
        var index = keyName["ZNAME"u8.Length..].TrimEnd(FitsFraming.Space);
        while (true)
        {
            var card = FitsHeaderCards.Read(header, ref offset, token);
            var key = FitsHeaderCards.Name(card);
            if (key.SequenceEqual("END     "u8))
            {
                throw new InvalidDataException("A FITS Rice parameter has no matching value card.");
            }

            if (!key.StartsWith("ZVAL"u8) || !key["ZVAL"u8.Length..].TrimEnd(FitsFraming.Space).SequenceEqual(index))
            {
                continue;
            }

            var value = FitsHeaderCards.Integer(card);
            return value is > 0 and <= int.MaxValue ? (int)value : throw new InvalidDataException("A FITS Rice parameter is out of range.");
        }
    }

    /// <summary>The ends of the indexed name cards for the supported Rice parameters.</summary>
    /// <param name="BlockSize">The end of the BLOCKSIZE name card.</param>
    /// <param name="Width">The end of the BYTEPIX name card.</param>
    private readonly record struct CardEnds(int BlockSize, int Width);
}
