// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Images.Webp;

/// <summary>Builds and writes one VP8L prefix group and its raster symbols.</summary>
internal static class WebpEncodeRaster
{
    /// <summary>The number of counters in the five VP8L alphabets without a color cache.</summary>
    internal const int Symbols = WebpHuffmanLengths.MaximumAlphabet + (ByteValues + ByteValues + ByteValues) + DistanceSymbols;

    /// <summary>The number of ordinary literal values in a component tree.</summary>
    private const int ByteValues = 256;

    /// <summary>The number of symbols in the distance alphabet.</summary>
    private const int DistanceSymbols = 40;

    /// <summary>The first symbol describing a backward reference length.</summary>
    private const int FirstReference = ByteValues;

    /// <summary>The first red symbol after the combined green and length alphabet.</summary>
    private const int RedOffset = WebpHuffmanLengths.MaximumAlphabet;

    /// <summary>The first blue symbol after the red alphabet.</summary>
    private const int BlueOffset = RedOffset + ByteValues;

    /// <summary>The first alpha symbol after the blue alphabet.</summary>
    private const int AlphaOffset = BlueOffset + ByteValues;

    /// <summary>The first distance symbol after the alpha alphabet.</summary>
    private const int DistanceOffset = AlphaOffset + ByteValues;

    /// <summary>The number of pixels targeted between cancellation checks.</summary>
    private const int CancellationInterval = 4_096;

    /// <summary>Gets the alphabet sizes in VP8L wire order: green, red, blue, alpha, distance.</summary>
    private static ReadOnlySpan<int> AlphabetSizes => [0x118, 0x100, 0x100, 0x100, 0x28];

    /// <summary>Measures the symbols and extra bits without storing a token for every pixel.</summary>
    /// <param name="pixels">The literal or transformed raster.</param>
    /// <param name="width">The image width.</param>
    /// <param name="frequencies">The counts to fill for the five alphabets.</param>
    /// <param name="cancellationToken">Cancels the counting pass.</param>
    /// <returns>The count of extra bits not encoded by a prefix tree.</returns>
    internal static long Count(ReadOnlySpan<uint> pixels, int width, Span<int> frequencies, CancellationToken cancellationToken)
    {
        frequencies.Clear();
        var tokens = new WebpEncodeTokens(pixels, width);
        var stop = 0;
        var extraBits = 0L;
        var hasMatch = false;
        while (tokens.MoveNext(out var token))
        {
            CheckCancellation(tokens.Position, ref stop, cancellationToken);
            if (token.Length == 1)
            {
                CountColours(token.Pixel, frequencies);
                continue;
            }

            hasMatch = true;
            frequencies[FirstReference + token.Prefix]++;
            frequencies[DistanceOffset + token.Distance]++;
            extraBits += token.ExtraBits;
        }

        if (!hasMatch)
        {
            // An unused distance tree is encoded as a singleton zero. Its code consumes no bits.
            frequencies[DistanceOffset] = 1;
        }

        return extraBits;
    }

    /// <summary>Builds the prefix tables and measures the resulting raster bits.</summary>
    /// <param name="frequencies">The five completed symbol histograms.</param>
    /// <param name="lengths">Receives lengths for writing the prefix descriptions.</param>
    /// <param name="codes">Receives the reversed canonical raster codes.</param>
    /// <returns>The number of prefix-coded raster bits, excluding extra length bits.</returns>
    internal static long Build(ReadOnlySpan<int> frequencies, Span<byte> lengths, Span<WebpEncodeCode> codes)
    {
        var offset = 0;
        foreach (var size in AlphabetSizes)
        {
            WebpEncodePrefix.Build(frequencies.Slice(offset, size), lengths.Slice(offset, size), codes.Slice(offset, size), WebpEncodePrefix.MaximumLength);
            offset += size;
        }

        var bits = 0L;
        for (var index = 0; index < frequencies.Length; index++)
        {
            bits += (long)frequencies[index] * codes[index].Length;
        }

        return bits;
    }

    /// <summary>Writes the five tree descriptions before any pixel symbols.</summary>
    /// <param name="bits">The writer or measuring counter.</param>
    /// <param name="lengths">The complete VP8L code lengths.</param>
    internal static void Describe(scoped ref WebpEncodeBits bits, scoped ReadOnlySpan<byte> lengths)
    {
        var offset = 0;
        foreach (var size in AlphabetSizes)
        {
            WebpEncodeTree.Write(ref bits, lengths.Slice(offset, size));
            offset += size;
        }
    }

    /// <summary>Describes a constant image whose pixels require no subsequent bits.</summary>
    /// <param name="bits">The writer or measuring counter.</param>
    /// <param name="pixel">The constant RGBA word.</param>
    internal static void DescribeConstant(scoped ref WebpEncodeBits bits, uint pixel)
    {
        WebpEncodeTree.Singleton(ref bits, (byte)(pixel >> WebpEncodePixels.GreenShift));
        WebpEncodeTree.Singleton(ref bits, (byte)pixel);
        WebpEncodeTree.Singleton(ref bits, (byte)(pixel >> WebpEncodePixels.BlueShift));
        WebpEncodeTree.Singleton(ref bits, (byte)(pixel >> WebpEncodePixels.AlphaShift));
        WebpEncodeTree.Singleton(ref bits, 0);
    }

    /// <summary>Replays the same bounded matching decisions and writes the raster data.</summary>
    /// <param name="bits">The writer positioned after the prefix descriptions.</param>
    /// <param name="pixels">The literal or transformed raster.</param>
    /// <param name="width">The image width.</param>
    /// <param name="codes">The raster codes.</param>
    /// <param name="cancellationToken">Cancels encoding.</param>
    internal static void Write(
        scoped ref WebpEncodeBits bits,
        scoped ReadOnlySpan<uint> pixels,
        int width,
        scoped ReadOnlySpan<WebpEncodeCode> codes,
        CancellationToken cancellationToken)
    {
        var tokens = new WebpEncodeTokens(pixels, width);
        var stop = 0;
        while (tokens.MoveNext(out var token))
        {
            CheckCancellation(tokens.Position, ref stop, cancellationToken);
            if (token.Length == 1)
            {
                WriteColours(ref bits, token.Pixel, codes);
                continue;
            }

            var length = codes[FirstReference + token.Prefix];
            bits.Write(length.Bits, length.Length);
            bits.Write(token.Extra, token.ExtraBits);
            var distance = codes[DistanceOffset + token.Distance];
            bits.Write(distance.Bits, distance.Length);
        }
    }

    /// <summary>Counts one literal in each of the four color alphabets.</summary>
    /// <param name="pixel">The RGBA word.</param>
    /// <param name="frequencies">The symbol counters.</param>
    private static void CountColours(uint pixel, Span<int> frequencies)
    {
        frequencies[(byte)(pixel >> WebpEncodePixels.GreenShift)]++;
        frequencies[RedOffset + (byte)pixel]++;
        frequencies[BlueOffset + (byte)(pixel >> WebpEncodePixels.BlueShift)]++;
        frequencies[AlphaOffset + (byte)(pixel >> WebpEncodePixels.AlphaShift)]++;
    }

    /// <summary>Writes a literal in green, red, blue, alpha order.</summary>
    /// <param name="bits">The writer receiving the raster codes.</param>
    /// <param name="pixel">The RGBA word.</param>
    /// <param name="codes">The raster codes.</param>
    private static void WriteColours(scoped ref WebpEncodeBits bits, uint pixel, scoped ReadOnlySpan<WebpEncodeCode> codes)
    {
        var green = codes[(byte)(pixel >> WebpEncodePixels.GreenShift)];
        var red = codes[RedOffset + (byte)pixel];
        var blue = codes[BlueOffset + (byte)(pixel >> WebpEncodePixels.BlueShift)];
        var alpha = codes[AlphaOffset + (byte)(pixel >> WebpEncodePixels.AlphaShift)];
        bits.Write(green.Bits | ((uint)red.Bits << green.Length), green.Length + red.Length);
        bits.Write(blue.Bits | ((uint)alpha.Bits << blue.Length), blue.Length + alpha.Length);
    }

    /// <summary>Checks cancellation after a bounded number of represented pixels.</summary>
    /// <param name="position">The first pixel after a decoded token.</param>
    /// <param name="threshold">The next index at which cancellation must be checked.</param>
    /// <param name="cancellationToken">Cancels the operation.</param>
    private static void CheckCancellation(int position, ref int threshold, CancellationToken cancellationToken)
    {
        if (position < threshold)
        {
            return;
        }

        cancellationToken.ThrowIfCancellationRequested();
        threshold = position + CancellationInterval;
    }
}
