// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Numerics;

namespace HyperCodecs.Images.Jpeg2000;

/// <summary>Decodes one T.814 high throughput cleanup segment into its native signed coefficient rectangle.</summary>
internal static class Jpeg2000HighThroughputCleanup
{
    /// <summary>The width and height of one quad in samples.</summary>
    private const int QuadSide = 2;

    /// <summary>The number of columns decoded by one interleaved quad pair.</summary>
    private const int PairWidth = QuadSide * QuadSide;

    /// <summary>The largest permitted suffix length, excluding reserved marker patterns.</summary>
    private const int MaximumSuffix = 4079;

    /// <summary>The minimum and final variable length code suffix fields occupy two bytes.</summary>
    private const int SuffixLengthBytes = sizeof(ushort);

    /// <summary>The bit field in the last byte represents complete groups of sixteen suffix bytes.</summary>
    private const int SuffixRadix = 16;

    /// <summary>The widest MagSgn field read at once; the forward reader holds at most 32 bits.</summary>
    private const int MagnitudeChunk = 24;

    /// <summary>Decodes the magnitude and sign of each coefficient, consuming no separate block buffer.</summary>
    /// <typeparam name="T">The signed coefficient type, wide enough for <paramref name="coefficientBits"/> plus a sign.</typeparam>
    /// <param name="segment">The complete nonempty high throughput cleanup codeword segment.</param>
    /// <param name="block">The strided coefficient rectangle.</param>
    /// <param name="coefficientBits">The supported magnitude depth before T.814 7.6 shifts it onto the output bit-plane.</param>
    /// <param name="token">Cancels decoding.</param>
    internal static void Decode<T>(ReadOnlySpan<byte> segment, Jpeg2000HighThroughputRectangle<T> block, int coefficientBits, CancellationToken token)
        where T : unmanaged, IBinaryInteger<T>, ISignedNumber<T>
    {
        var suffixStart = GetSuffixStart(segment);
        Jpeg2000HighThroughputCoding.ValidateSegment(segment);
        var suffix = segment[suffixStart..];
        var magnitude = new Jpeg2000HighThroughputForwardBits(segment[..suffixStart], true);
        var adaptiveRunLength = new Jpeg2000HighThroughputAdaptiveRunLengthSymbols(suffix);
        var variableLengthCode = new Jpeg2000HighThroughputBackwardBits(suffix, false);
        for (var y = 0; y < block.Height; y += QuadSide)
        {
            token.ThrowIfCancellationRequested();
            DecodePairRows(block, y, coefficientBits, ref magnitude, ref adaptiveRunLength, ref variableLengthCode);
        }
    }

    /// <summary>Rejects a quad that marks padding samples significant or whose exponent bound exceeds the block depth.</summary>
    /// <param name="significance">The significance bits of the quad's four samples.</param>
    /// <param name="topLength">The samples left in the top row from the quad's column.</param>
    /// <param name="hasBottom">Whether the bottom row exists.</param>
    /// <param name="bound">The common exponent bound U for the quad.</param>
    /// <param name="coefficientBits">The maximum coefficient depth for this code-block.</param>
    /// <exception cref="InvalidDataException">The code indicates nonzero padding or an oversized magnitude.</exception>
    internal static void CheckQuad(int significance, int topLength, bool hasBottom, int bound, int coefficientBits)
    {
        var allowed = (topLength < QuadSide ? 0x3 : 0xF) & (hasBottom ? 0xF : 0x5);
        if ((significance & ~allowed) != 0 || bound > coefficientBits + 1)
        {
            throw new InvalidDataException("Invalid JPEG 2000 HT coefficient bounds or padding.");
        }
    }

    /// <summary>Finds Scup and checks the suffix and prefix boundaries in T.814 7.1.1.</summary>
    /// <param name="segment">The complete cleanup segment.</param>
    /// <returns>The byte position at which the adaptive run length stream begins.</returns>
    /// <exception cref="InvalidDataException">The segment cannot contain both its prefix and suffix.</exception>
    private static int GetSuffixStart(ReadOnlySpan<byte> segment)
    {
        if (segment.Length is < SuffixLengthBytes or >= ushort.MaxValue)
        {
            throw new InvalidDataException("Invalid JPEG 2000 HT cleanup segment length.");
        }

        var suffix = (segment[^1] * SuffixRadix) + (segment[^SuffixLengthBytes] & Jpeg2000HighThroughputQuadCodes.QuadMask);
        if (suffix is < SuffixLengthBytes or > MaximumSuffix || suffix > segment.Length)
        {
            throw new InvalidDataException("Invalid JPEG 2000 HT cleanup suffix length.");
        }

        var prefix = segment.Length - suffix;
        if (prefix > 0 && segment[prefix - 1] == byte.MaxValue)
        {
            throw new InvalidDataException("Invalid JPEG 2000 HT magnitude and sign termination.");
        }

        return prefix;
    }

    /// <summary>Decodes interleaved quad pairs using the preceding row's magnitudes as context.</summary>
    /// <typeparam name="T">The signed coefficient type.</typeparam>
    /// <param name="block">The destination rectangle.</param>
    /// <param name="y">The first of the current two native rows.</param>
    /// <param name="coefficientBits">The allowed cleanup magnitude depth.</param>
    /// <param name="magnitude">The forward magnitude and sign stream.</param>
    /// <param name="adaptiveRunLength">The zero-context run decoder.</param>
    /// <param name="variableLengthCode">The backward codeword stream.</param>
    private static void DecodePairRows<T>(
        scoped Jpeg2000HighThroughputRectangle<T> block,
        int y,
        int coefficientBits,
        scoped ref Jpeg2000HighThroughputForwardBits magnitude,
        scoped ref Jpeg2000HighThroughputAdaptiveRunLengthSymbols adaptiveRunLength,
        scoped ref Jpeg2000HighThroughputBackwardBits variableLengthCode)
        where T : unmanaged, IBinaryInteger<T>, ISignedNumber<T>
    {
        var north = y == 0 ? default : block.GetRow(y - 1);
        var top = block.GetRow(y);
        var bottom = y + 1 < block.Height ? block.GetRow(y + 1) : default;
        var west = 0;
        for (var x = 0; x < block.Width; x += PairWidth)
        {
            var first = ReadQuad(north, x, west, ref adaptiveRunLength, ref variableLengthCode);
            var hasSecond = x + QuadSide < block.Width;
            var second = hasSecond ? ReadQuad(north, x + QuadSide, first.Significance, ref adaptiveRunLength, ref variableLengthCode) : default;
            var residuals = ReadResiduals(north.IsEmpty, first, second, ref adaptiveRunLength, ref variableLengthCode);
            WriteQuad(top[x..], Tail(bottom, x), first, first.Exponent + residuals.First, coefficientBits, ref magnitude);
            if (hasSecond)
            {
                var next = x + QuadSide;
                WriteQuad(top[next..], Tail(bottom, next), second, second.Exponent + residuals.Second, coefficientBits, ref magnitude);
            }

            west = second.Significance;
        }
    }

    /// <summary>Forms the local context in T.814 7.3.5 and the exponent predictor in 7.3.7.</summary>
    /// <typeparam name="T">The signed coefficient type.</typeparam>
    /// <param name="north">The previous coefficient row, or empty for the first quad row.</param>
    /// <param name="x">The quad's left sample coordinate.</param>
    /// <param name="west">The significance pattern of the preceding quad.</param>
    /// <param name="adaptiveRunLength">The zero-context run decoder.</param>
    /// <param name="variableLengthCode">The backward context codeword stream.</param>
    /// <returns>The decoded significance and exponent class.</returns>
    private static Quad ReadQuad<T>(
        scoped ReadOnlySpan<T> north,
        int x,
        int west,
        scoped ref Jpeg2000HighThroughputAdaptiveRunLengthSymbols adaptiveRunLength,
        scoped ref Jpeg2000HighThroughputBackwardBits variableLengthCode)
        where T : unmanaged, IBinaryInteger<T>, ISignedNumber<T>
    {
        const int WestPair = 0xC;
        const int WestNear = 0x4;
        const int WestFar = 0x8;
        var left = Math.Max(MagnitudeAt(north, x - 1), MagnitudeAt(north, x));
        var right = Math.Max(MagnitudeAt(north, x + 1), MagnitudeAt(north, x + QuadSide));
        var initial = north.IsEmpty;
        var context = initial
            ? Flag(west & ~WestPair, 1) | Flag(west & WestNear, QuadSide) | Flag(west & WestFar, PairWidth)
            : Flag(left, 1) | Flag(west & WestPair, QuadSide) | Flag(right, PairWidth);
        if (context == 0 && !adaptiveRunLength.Read())
        {
            return new(0, 1);
        }

        var entry = Jpeg2000HighThroughputQuadCodes.Lookup(initial, context, variableLengthCode.Peek(Jpeg2000HighThroughputQuadCodes.PrefixBits));
        variableLengthCode.Advance(entry & Jpeg2000HighThroughputQuadCodes.LengthMask);
        var significant = (entry >> Jpeg2000HighThroughputQuadCodes.SignificanceShift) & Jpeg2000HighThroughputQuadCodes.QuadMask;
        return new(entry, Predictor(significant, Math.Max(left, right)));
    }

    /// <summary>Reads extra residual codes only when either Annex C symbol requests them.</summary>
    /// <param name="initial">Whether this pair belongs to the first line pair.</param>
    /// <param name="first">The left quad.</param>
    /// <param name="second">The right quad, or default if absent.</param>
    /// <param name="adaptiveRunLength">The zero-context run reader.</param>
    /// <param name="variableLengthCode">The reverse codeword stream.</param>
    /// <returns>The residuals to add to the predicted exponents.</returns>
    private static Jpeg2000HighThroughputResidualsPair ReadResiduals(
        bool initial,
        Quad first,
        Quad second,
        scoped ref Jpeg2000HighThroughputAdaptiveRunLengthSymbols adaptiveRunLength,
        scoped ref Jpeg2000HighThroughputBackwardBits variableLengthCode) =>
        ((first.Entry | second.Entry) & Jpeg2000HighThroughputQuadCodes.Residual) == 0
            ? default
            : Jpeg2000HighThroughputResiduals.Read(initial, first.HasResidual, second.HasResidual, ref adaptiveRunLength, ref variableLengthCode);

    /// <summary>Computes the multi-sample exponent predictor from the maximum north magnitude.</summary>
    /// <param name="significant">The current quad significance.</param>
    /// <param name="maximum">The maximum of its four northern neighbours.</param>
    /// <returns>The predicted exponent bound.</returns>
    private static int Predictor(int significant, ulong maximum) =>
        // Table 1 uses bit length of 2*magnitude-1; the maximum can lie on a power-of-two boundary.
        maximum <= QuadSide || (significant & (significant - 1)) == 0 ? 1 : BitOperations.Log2((maximum << 1) - 1);

    /// <summary>Writes the four samples in T.814 7.2 order, checking any odd-edge padding.</summary>
    /// <typeparam name="T">The signed coefficient type.</typeparam>
    /// <param name="top">The top row beginning at the quad's left sample.</param>
    /// <param name="bottom">The bottom row beginning at the same column, or empty at the edge.</param>
    /// <param name="quad">The decoded significance and exponent information.</param>
    /// <param name="bound">The common exponent bound U for the quad.</param>
    /// <param name="coefficientBits">The maximum coefficient depth for this code-block.</param>
    /// <param name="magnitude">The forward magnitude and sign stream.</param>
    /// <exception cref="InvalidDataException">The code indicates nonzero padding or an oversized magnitude.</exception>
    private static void WriteQuad<T>(scoped Span<T> top, scoped Span<T> bottom, Quad quad, int bound, int coefficientBits, scoped ref Jpeg2000HighThroughputForwardBits magnitude)
        where T : unmanaged, IBinaryInteger<T>, ISignedNumber<T>
    {
        const int BottomLeft = 1;
        const int TopRight = 2;
        const int BottomRight = 3;
        CheckQuad(quad.Significance, top.Length, !bottom.IsEmpty, bound, coefficientBits);
        top[0] = ReadCoefficient<T>(quad.Entry, 0, bound, ref magnitude);
        if (!bottom.IsEmpty)
        {
            bottom[0] = ReadCoefficient<T>(quad.Entry, BottomLeft, bound, ref magnitude);
        }

        if (top.Length > 1)
        {
            top[1] = ReadCoefficient<T>(quad.Entry, TopRight, bound, ref magnitude);
        }

        if (bottom.Length > 1)
        {
            bottom[1] = ReadCoefficient<T>(quad.Entry, BottomRight, bound, ref magnitude);
        }
    }

    /// <summary>Unpacks one sign and bounded magnitude as defined by T.814 7.3.8.</summary>
    /// <typeparam name="T">The signed coefficient type.</typeparam>
    /// <param name="entry">The packed significance and exponent bits.</param>
    /// <param name="sample">One of the four quad sample indices.</param>
    /// <param name="bound">The common exponent bound U.</param>
    /// <param name="magnitude">The forward MagSgn bits.</param>
    /// <returns>The signed, unshifted coefficient.</returns>
    private static T ReadCoefficient<T>(int entry, int sample, int bound, scoped ref Jpeg2000HighThroughputForwardBits magnitude)
        where T : unmanaged, IBinaryInteger<T>, ISignedNumber<T>
    {
        var data = entry >> sample;
        if (((data >> Jpeg2000HighThroughputQuadCodes.SignificanceShift) & 1) == 0)
        {
            return T.Zero;
        }

        var bits = bound - ((data >> Jpeg2000HighThroughputQuadCodes.KnownShift) & 1);
        var code = ReadMagnitude(bits, ref magnitude) | ((ulong)((data >> Jpeg2000HighThroughputQuadCodes.OneShift) & 1) << bits);
        var value = T.CreateTruncating(code >> 1) + T.One;
        return (code & 1) == 0 ? value : -value;
    }

    /// <summary>Reads a MagSgn field that may be wider than the forward reader's window.</summary>
    /// <param name="bits">The field width.</param>
    /// <param name="magnitude">The forward MagSgn bits.</param>
    /// <returns>The field with its first bit least significant.</returns>
    private static ulong ReadMagnitude(int bits, scoped ref Jpeg2000HighThroughputForwardBits magnitude)
    {
        if (bits <= MagnitudeChunk)
        {
            return magnitude.Read(bits);
        }

        var low = (ulong)magnitude.Read(MagnitudeChunk);
        return low | ((ulong)magnitude.Read(bits - MagnitudeChunk) << MagnitudeChunk);
    }

    /// <summary>Maps a nonzero sample or group to a single context bit.</summary>
    /// <param name="value">The contributing mask.</param>
    /// <param name="bit">The bit associated with this neighbour group.</param>
    /// <returns>The context bit if the group is significant.</returns>
    private static int Flag(int value, int bit) => value == 0 ? 0 : bit;

    /// <summary>Maps a nonzero neighbour magnitude to a single context bit.</summary>
    /// <param name="value">The contributing magnitude.</param>
    /// <param name="bit">The bit associated with this neighbour group.</param>
    /// <returns>The context bit if the group is significant.</returns>
    private static int Flag(ulong value, int bit) => value == 0 ? 0 : bit;

    /// <summary>Reads a northern exponent input, using zero beyond a block's edges.</summary>
    /// <typeparam name="T">The signed coefficient type.</typeparam>
    /// <param name="row">The row above the current quad.</param>
    /// <param name="column">The requested sample coordinate.</param>
    /// <returns>The magnitude at that position or zero.</returns>
    private static ulong MagnitudeAt<T>(ReadOnlySpan<T> row, int column)
        where T : unmanaged, IBinaryInteger<T>, ISignedNumber<T> =>
        (uint)column < (uint)row.Length ? ulong.CreateTruncating(T.Abs(row[column])) : 0;

    /// <summary>Gets the columns starting at the quad origin, preserving an absent bottom row.</summary>
    /// <typeparam name="T">The signed coefficient type.</typeparam>
    /// <param name="row">The complete coefficient row, which may be absent.</param>
    /// <param name="column">The quad origin.</param>
    /// <returns>The cursor for writing the quad.</returns>
    private static Span<T> Tail<T>(Span<T> row, int column) => row.IsEmpty ? [] : row[column..];

    /// <summary>Combines an Annex C symbol and its sample-dependent exponent predictor.</summary>
    /// <param name="Entry">The packed table result.</param>
    /// <param name="Exponent">The exponent predictor kappa.</param>
    private readonly record struct Quad(int Entry, int Exponent)
    {
        /// <summary>Gets the significant samples in top-left, bottom-left, top-right, bottom-right order.</summary>
        internal int Significance => (Entry >> Jpeg2000HighThroughputQuadCodes.SignificanceShift) & Jpeg2000HighThroughputQuadCodes.QuadMask;

        /// <summary>Gets whether the quad needs a positive residual for its exponent bound.</summary>
        internal bool HasResidual => (Entry & Jpeg2000HighThroughputQuadCodes.Residual) != 0;
    }
}
