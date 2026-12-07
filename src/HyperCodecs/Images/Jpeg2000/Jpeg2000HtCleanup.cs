// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Numerics;

namespace HyperCodecs.Images.Jpeg2000;

/// <summary>Decodes one T.814 HT cleanup segment into its native signed coefficient rectangle.</summary>
internal static class Jpeg2000HtCleanup
{
    /// <summary>The width and height of one quad in samples.</summary>
    private const int QuadSide = 2;

    /// <summary>The number of columns decoded by one interleaved quad pair.</summary>
    private const int PairWidth = QuadSide * QuadSide;

    /// <summary>The largest permitted suffix length, excluding reserved marker patterns.</summary>
    private const int MaximumSuffix = 4079;

    /// <summary>The minimum and final VLC suffix fields occupy two bytes.</summary>
    private const int SuffixLengthBytes = sizeof(ushort);

    /// <summary>The bit field in the last byte represents complete groups of sixteen suffix bytes.</summary>
    private const int SuffixRadix = 16;

    /// <summary>Decodes the magnitude and sign of each coefficient, consuming no separate block buffer.</summary>
    /// <param name="segment">The complete nonempty HT cleanup codeword segment.</param>
    /// <param name="block">The strided coefficient rectangle.</param>
    /// <param name="coefficientBits">The supported magnitude depth before T.814 7.6 shifts it onto the output bit-plane.</param>
    /// <param name="token">Cancels decoding.</param>
    internal static void Decode(ReadOnlySpan<byte> segment, Jpeg2000HtRectangle block, int coefficientBits, CancellationToken token)
    {
        var suffixStart = GetSuffixStart(segment);
        Jpeg2000HtCoding.ValidateSegment(segment);
        var suffix = segment[suffixStart..];
        var magnitude = new Jpeg2000HtForwardBits(segment[..suffixStart], true);
        var mel = new Jpeg2000HtMelSymbols(suffix);
        var vlc = new Jpeg2000HtBackwardBits(suffix, false);
        for (var y = 0; y < block.Height; y += QuadSide)
        {
            token.ThrowIfCancellationRequested();
            DecodePairRows(block, y, coefficientBits, ref magnitude, ref mel, ref vlc);
        }
    }

    /// <summary>Finds Scup and checks the suffix and prefix boundaries in T.814 7.1.1.</summary>
    /// <param name="segment">The complete cleanup segment.</param>
    /// <returns>The byte position at which the MEL stream begins.</returns>
    /// <exception cref="InvalidDataException">The segment cannot contain both its prefix and suffix.</exception>
    private static int GetSuffixStart(ReadOnlySpan<byte> segment)
    {
        if (segment.Length is < SuffixLengthBytes or >= ushort.MaxValue)
        {
            throw new InvalidDataException("Invalid JPEG 2000 HT cleanup segment length.");
        }

        var suffix = (segment[^1] * SuffixRadix) + (segment[^SuffixLengthBytes] & Jpeg2000HtQuadCodes.QuadMask);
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
    /// <param name="block">The destination rectangle.</param>
    /// <param name="y">The first of the current two native rows.</param>
    /// <param name="coefficientBits">The allowed cleanup magnitude depth.</param>
    /// <param name="magnitude">The forward magnitude and sign stream.</param>
    /// <param name="mel">The zero-context run decoder.</param>
    /// <param name="vlc">The backward codeword stream.</param>
    private static void DecodePairRows(
        scoped Jpeg2000HtRectangle block,
        int y,
        int coefficientBits,
        scoped ref Jpeg2000HtForwardBits magnitude,
        scoped ref Jpeg2000HtMelSymbols mel,
        scoped ref Jpeg2000HtBackwardBits vlc)
    {
        var north = y == 0 ? default : block.GetRow(y - 1);
        var top = block.GetRow(y);
        var bottom = y + 1 < block.Height ? block.GetRow(y + 1) : default;
        var west = 0;
        for (var x = 0; x < block.Width; x += PairWidth)
        {
            var first = ReadQuad(north, x, west, ref mel, ref vlc);
            var hasSecond = x + QuadSide < block.Width;
            var second = hasSecond ? ReadQuad(north, x + QuadSide, first.Significance, ref mel, ref vlc) : default;
            var residuals = ReadResiduals(north.IsEmpty, first, second, ref mel, ref vlc);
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
    /// <param name="north">The previous coefficient row, or empty for the first quad row.</param>
    /// <param name="x">The quad's left sample coordinate.</param>
    /// <param name="west">The significance pattern of the preceding quad.</param>
    /// <param name="mel">The zero-context run decoder.</param>
    /// <param name="vlc">The backward context codeword stream.</param>
    /// <returns>The decoded significance and exponent class.</returns>
    private static Quad ReadQuad(scoped ReadOnlySpan<int> north, int x, int west, scoped ref Jpeg2000HtMelSymbols mel, scoped ref Jpeg2000HtBackwardBits vlc)
    {
        const int WestPair = 0xC;
        const int WestNear = 0x4;
        const int WestFar = 0x8;
        var left = Math.Max(MagnitudeAt(north, x - 1), MagnitudeAt(north, x));
        var right = Math.Max(MagnitudeAt(north, x + 1), MagnitudeAt(north, x + QuadSide));
        var initial = north.IsEmpty;
        var context = initial
            ? Flag(west & ~WestPair, 1) | Flag(west & WestNear, QuadSide) | Flag(west & WestFar, PairWidth)
            : Flag((int)left, 1) | Flag(west & WestPair, QuadSide) | Flag((int)right, PairWidth);
        if (context == 0 && !mel.Read())
        {
            return new(0, 1);
        }

        var entry = Jpeg2000HtQuadCodes.Lookup(initial, context, vlc.Peek(Jpeg2000HtQuadCodes.PrefixBits));
        vlc.Advance(entry & Jpeg2000HtQuadCodes.LengthMask);
        var significant = (entry >> Jpeg2000HtQuadCodes.SignificanceShift) & Jpeg2000HtQuadCodes.QuadMask;
        return new(entry, Predictor(significant, Math.Max(left, right)));
    }

    /// <summary>Reads extra residual codes only when either Annex C symbol requests them.</summary>
    /// <param name="initial">Whether this pair belongs to the first line pair.</param>
    /// <param name="first">The left quad.</param>
    /// <param name="second">The right quad, or default if absent.</param>
    /// <param name="mel">The zero-context run reader.</param>
    /// <param name="vlc">The reverse codeword stream.</param>
    /// <returns>The residuals to add to the predicted exponents.</returns>
    private static Jpeg2000HtResidualsPair ReadResiduals(bool initial, Quad first, Quad second, scoped ref Jpeg2000HtMelSymbols mel, scoped ref Jpeg2000HtBackwardBits vlc) =>
        ((first.Entry | second.Entry) & Jpeg2000HtQuadCodes.Residual) == 0 ? default : Jpeg2000HtResiduals.Read(initial, first.HasResidual, second.HasResidual, ref mel, ref vlc);

    /// <summary>Computes the multi-sample exponent predictor from the maximum north magnitude.</summary>
    /// <param name="significant">The current quad significance.</param>
    /// <param name="maximum">The maximum of its four northern neighbours.</param>
    /// <returns>The predicted exponent bound.</returns>
    private static int Predictor(int significant, uint maximum) =>
        // Table 1 uses bit length of 2*magnitude-1; the maximum can lie on a power-of-two boundary.
        maximum <= QuadSide || (significant & (significant - 1)) == 0 ? 1 : BitOperations.Log2((maximum << 1) - 1);

    /// <summary>Writes the four samples in T.814 7.2 order, checking any odd-edge padding.</summary>
    /// <param name="top">The top row beginning at the quad's left sample.</param>
    /// <param name="bottom">The bottom row beginning at the same column, or empty at the edge.</param>
    /// <param name="quad">The decoded significance and exponent information.</param>
    /// <param name="bound">The common exponent bound U for the quad.</param>
    /// <param name="coefficientBits">The maximum coefficient depth for this code-block.</param>
    /// <param name="magnitude">The forward magnitude and sign stream.</param>
    /// <exception cref="InvalidDataException">The code indicates nonzero padding or an oversized magnitude.</exception>
    private static void WriteQuad(scoped Span<int> top, scoped Span<int> bottom, Quad quad, int bound, int coefficientBits, scoped ref Jpeg2000HtForwardBits magnitude)
    {
        const int BottomLeft = 1;
        const int TopRight = 2;
        const int BottomRight = 3;
        var allowed = (top.Length < QuadSide ? 0x3 : 0xF) & (bottom.IsEmpty ? 0x5 : 0xF);
        if ((quad.Significance & ~allowed) != 0 || bound > coefficientBits + 1)
        {
            throw new InvalidDataException("Invalid JPEG 2000 HT coefficient bounds or padding.");
        }

        top[0] = ReadCoefficient(quad.Entry, 0, bound, ref magnitude);
        if (!bottom.IsEmpty)
        {
            bottom[0] = ReadCoefficient(quad.Entry, BottomLeft, bound, ref magnitude);
        }

        if (top.Length > 1)
        {
            top[1] = ReadCoefficient(quad.Entry, TopRight, bound, ref magnitude);
        }

        if (bottom.Length > 1)
        {
            bottom[1] = ReadCoefficient(quad.Entry, BottomRight, bound, ref magnitude);
        }
    }

    /// <summary>Unpacks one sign and bounded magnitude as defined by T.814 7.3.8.</summary>
    /// <param name="entry">The packed significance and exponent bits.</param>
    /// <param name="sample">One of the four quad sample indices.</param>
    /// <param name="bound">The common exponent bound U.</param>
    /// <param name="magnitude">The forward MagSgn bits.</param>
    /// <returns>The signed, unshifted coefficient.</returns>
    private static int ReadCoefficient(int entry, int sample, int bound, scoped ref Jpeg2000HtForwardBits magnitude)
    {
        var data = entry >> sample;
        if (((data >> Jpeg2000HtQuadCodes.SignificanceShift) & 1) == 0)
        {
            return 0;
        }

        var bits = bound - ((data >> Jpeg2000HtQuadCodes.KnownShift) & 1);
        var code = magnitude.Read(bits) | ((uint)((data >> Jpeg2000HtQuadCodes.OneShift) & 1) << bits);
        var value = (int)(code >> 1) + 1;
        return (code & 1) == 0 ? value : -value;
    }

    /// <summary>Maps a nonzero sample or group to a single context bit.</summary>
    /// <param name="value">The contributing magnitude or mask.</param>
    /// <param name="bit">The bit associated with this neighbour group.</param>
    /// <returns>The context bit if the group is significant.</returns>
    private static int Flag(int value, int bit) => value == 0 ? 0 : bit;

    /// <summary>Reads a northern exponent input, using zero beyond a block's edges.</summary>
    /// <param name="row">The row above the current quad.</param>
    /// <param name="column">The requested sample coordinate.</param>
    /// <returns>The magnitude at that position or zero.</returns>
    private static uint MagnitudeAt(ReadOnlySpan<int> row, int column) => (uint)column < (uint)row.Length ? (uint)Math.Abs(row[column]) : 0;

    /// <summary>Gets the columns starting at the quad origin, preserving an absent bottom row.</summary>
    /// <param name="row">The complete coefficient row, which may be absent.</param>
    /// <param name="column">The quad origin.</param>
    /// <returns>The cursor for writing the quad.</returns>
    private static Span<int> Tail(Span<int> row, int column) => row.IsEmpty ? [] : row[column..];

    /// <summary>Combines an Annex C symbol and its sample-dependent exponent predictor.</summary>
    /// <param name="Entry">The packed table result.</param>
    /// <param name="Exponent">The exponent predictor kappa.</param>
    private readonly record struct Quad(int Entry, int Exponent)
    {
        /// <summary>Gets the significant samples in top-left, bottom-left, top-right, bottom-right order.</summary>
        internal int Significance => (Entry >> Jpeg2000HtQuadCodes.SignificanceShift) & Jpeg2000HtQuadCodes.QuadMask;

        /// <summary>Gets whether the quad needs a positive residual for its exponent bound.</summary>
        internal bool HasResidual => (Entry & Jpeg2000HtQuadCodes.Residual) != 0;
    }
}
