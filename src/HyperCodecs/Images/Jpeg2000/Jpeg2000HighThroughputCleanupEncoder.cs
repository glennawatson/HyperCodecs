// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Numerics;
using System.Runtime.CompilerServices;

namespace HyperCodecs.Images.Jpeg2000;

/// <summary>Encodes one T.814 high throughput cleanup segment at bit-plane zero, following the informative procedure in Annex F.</summary>
internal static class Jpeg2000HighThroughputCleanupEncoder
{
    /// <summary>The width and height of one quad in samples.</summary>
    private const int QuadSide = 2;

    /// <summary>The number of columns covered by one interleaved quad pair.</summary>
    private const int PairWidth = QuadSide * QuadSide;

    /// <summary>The bit of the bottom-right sample in a quad pattern.</summary>
    private const int BottomRightBit = PairWidth + PairWidth;

    /// <summary>The largest permitted suffix length (T.814 7.1.1).</summary>
    private const int MaximumSuffix = 4079;

    /// <summary>Adaptive run length space for a 4096-sample block: at most 1536 symbols of at most six bits, plus stuffing.</summary>
    private const int AdaptiveRunLengthCapacity = 0x600;

    /// <summary>Variable length code space for a 4096-sample block: at most 38 bits per quad pair, plus stuffing and termination.</summary>
    private const int VariableLengthCodeCapacity = 0xC00;

    /// <summary>The bit field in the last byte represents complete groups of sixteen suffix bytes.</summary>
    private const int SuffixRadix = 4;

    /// <summary>The first-row pair residual bias selected by a adaptive run length one.</summary>
    private const int PairBias = 2;

    /// <summary>Writes the cleanup segment for one code-block.</summary>
    /// <typeparam name="TCode">The MagSgn value type.</typeparam>
    /// <param name="plane">The padded exponents and MagSgn values, with at least one nonzero exponent.</param>
    /// <param name="target">Space for the segment.</param>
    /// <param name="token">Cancels between quad rows.</param>
    /// <returns>The segment length.</returns>
    /// <exception cref="NotSupportedException">The adaptive run length and variable length code streams exceed the T.814 suffix limit.</exception>
    [SkipLocalsInit]
    internal static int Encode<TCode>(Jpeg2000HighThroughputEncodePlane<TCode> plane, Span<byte> target, CancellationToken token)
        where TCode : unmanaged, IBinaryInteger<TCode>
    {
        Span<byte> adaptiveRunLength = stackalloc byte[AdaptiveRunLengthCapacity];
        Span<byte> variableLengthCode = stackalloc byte[VariableLengthCodeCapacity];
        scoped var magnitudeSignWriter = new Jpeg2000HighThroughputMagnitudeSignWriter(target);
        scoped var adaptiveRunLengthWriter = new Jpeg2000HighThroughputAdaptiveRunLengthWriter(adaptiveRunLength);
        scoped var variableLengthCodeWriter = new Jpeg2000HighThroughputVariableLengthCodeWriter(variableLengthCode);
        for (var y = 0; y < plane.Height; y += QuadSide)
        {
            token.ThrowIfCancellationRequested();
            EncodePairRows(plane, y, ref magnitudeSignWriter, ref adaptiveRunLengthWriter, ref variableLengthCodeWriter);
        }

        magnitudeSignWriter.Finish();
        adaptiveRunLengthWriter.Finish();
        variableLengthCodeWriter.Finish();
        FinishSuffix(ref adaptiveRunLengthWriter, ref variableLengthCodeWriter);
        var prefix = magnitudeSignWriter.Length;
        var adaptiveRunLengthLength = adaptiveRunLengthWriter.Length;
        var variableLengthCodeLength = variableLengthCodeWriter.Length;
        var suffix = adaptiveRunLengthLength + variableLengthCodeLength;
        CheckSuffixLength(suffix);
        adaptiveRunLength[..adaptiveRunLengthLength].CopyTo(target[prefix..]);
        var reversed = target.Slice(prefix + adaptiveRunLengthLength, variableLengthCodeLength);
        variableLengthCode[..variableLengthCodeLength].CopyTo(reversed);
        reversed.Reverse();
        var length = prefix + suffix;
        target[length - 1] = (byte)(suffix >> SuffixRadix);
        target[length - sizeof(ushort)] = (byte)((target[length - sizeof(ushort)] & 0xF0) | (suffix & Jpeg2000HighThroughputQuadCodes.QuadMask));
        return length;
    }

    /// <summary>Rejects an adaptive run length and variable length code suffix that the two length fields cannot describe.</summary>
    /// <param name="suffix">The combined suffix length in bytes.</param>
    /// <exception cref="NotSupportedException">The suffix exceeds the T.814 limit.</exception>
    internal static void CheckSuffixLength(int suffix)
    {
        if (suffix > MaximumSuffix)
        {
            throw new NotSupportedException("The JPEG 2000 HT cleanup suffix exceeds the T.814 limit.");
        }
    }

    /// <summary>Shares or separates the final partial adaptive run length and variable length code bytes (termMELandVLCPackers).</summary>
    /// <param name="adaptiveRunLength">The finished adaptive run length stream.</param>
    /// <param name="variableLengthCode">The finished variable length code stream.</param>
    internal static void FinishSuffix(scoped ref Jpeg2000HighThroughputAdaptiveRunLengthWriter adaptiveRunLength, scoped ref Jpeg2000HighThroughputVariableLengthCodeWriter variableLengthCode)
    {
        var adaptiveRunLengthMask = adaptiveRunLength.PendingMask;
        var variableLengthCodeMask = variableLengthCode.PendingMask;
        if ((adaptiveRunLengthMask | variableLengthCodeMask) == 0)
        {
            return;
        }

        var adaptiveRunLengthByte = adaptiveRunLength.Pending;
        var variableLengthCodeByte = variableLengthCode.Pending;
        var fuse = adaptiveRunLengthByte | variableLengthCodeByte;
        if ((((fuse ^ adaptiveRunLengthByte) & adaptiveRunLengthMask) | ((fuse ^ variableLengthCodeByte) & variableLengthCodeMask)) == 0 && fuse != byte.MaxValue)
        {
            adaptiveRunLength.Append(fuse);
            return;
        }

        adaptiveRunLength.Append(adaptiveRunLengthByte);
        variableLengthCode.Append();
    }

    /// <summary>Encodes interleaved quad pairs in the scan order of T.814 7.2.</summary>
    /// <typeparam name="TCode">The MagSgn value type.</typeparam>
    /// <param name="plane">The padded block.</param>
    /// <param name="y">The first of the two current rows.</param>
    /// <param name="magnitudeSign">The MagSgn bit-stream.</param>
    /// <param name="adaptiveRunLength">The adaptive run length bit-stream.</param>
    /// <param name="variableLengthCode">The variable length code bit-stream.</param>
    private static void EncodePairRows<TCode>(
        Jpeg2000HighThroughputEncodePlane<TCode> plane,
        int y,
        scoped ref Jpeg2000HighThroughputMagnitudeSignWriter magnitudeSign,
        scoped ref Jpeg2000HighThroughputAdaptiveRunLengthWriter adaptiveRunLength,
        scoped ref Jpeg2000HighThroughputVariableLengthCodeWriter variableLengthCode)
        where TCode : unmanaged, IBinaryInteger<TCode>
    {
        var initial = y == 0;
        var rows = new Rows<TCode>(plane.Exponents, plane.Codes, plane.RowStart(y), plane.Stride);
        var west = 0;
        for (var x = 0; x < plane.Width; x += PairWidth)
        {
            var first = Analyze(rows, x, west, initial);
            var hasSecond = x + QuadSide < plane.Width;
            var second = hasSecond ? Analyze(rows, x + QuadSide, first.Significance, initial) : default;
            var firstKnown = WriteQuad(initial, first, ref adaptiveRunLength, ref variableLengthCode);
            var secondKnown = hasSecond ? WriteQuad(initial, second, ref adaptiveRunLength, ref variableLengthCode) : 0;
            WriteResiduals(initial, first.Residual, second.Residual, ref adaptiveRunLength, ref variableLengthCode);
            WriteMagnitudes(rows, x, first, firstKnown, ref magnitudeSign);
            if (hasSecond)
            {
                WriteMagnitudes(rows, x + QuadSide, second, secondKnown, ref magnitudeSign);
            }

            west = second.Significance;
        }
    }

    /// <summary>Computes significance, context and exponent bound for one quad (F.3).</summary>
    /// <typeparam name="TCode">The MagSgn value type.</typeparam>
    /// <param name="rows">The padded rows around the quad row.</param>
    /// <param name="x">The quad's left column.</param>
    /// <param name="west">The significance pattern of the preceding quad.</param>
    /// <param name="initial">Whether the quad lies in the first quad row.</param>
    /// <returns>The quad's coding decisions.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static Quad Analyze<TCode>(scoped in Rows<TCode> rows, int x, int west, bool initial)
        where TCode : unmanaged, IBinaryInteger<TCode>
    {
        const int WestPair = 0xC;
        const int WestNear = 0x4;
        const int WestFar = 0x8;
        var exponents = rows.Exponents;
        var top = rows.Top + x;
        var bottom = top + rows.Stride;
        var north = top - rows.Stride;
        var topLeft = exponents[top];
        var bottomLeft = exponents[bottom];
        var topRight = exponents[top + 1];
        var bottomRight = exponents[bottom + 1];
        var significance = Flag(topLeft, 1) | Flag(bottomLeft, QuadSide) | Flag(topRight, PairWidth) | Flag(bottomRight, BottomRightBit);
        var northLeft = Math.Max(exponents[north - 1], exponents[north]);
        var northRight = Math.Max(exponents[north + 1], exponents[north + QuadSide]);
        var context = initial
            ? Flag(west & ~WestPair, 1) | Flag(west & WestNear, QuadSide) | Flag(west & WestFar, PairWidth)
            : Flag(northLeft, 1) | Flag(west & WestPair, QuadSide) | Flag(northRight, PairWidth);

        // T.814 7.3.7: kappa is one unless several samples are significant and a northern magnitude exceeds two.
        var northMaximum = Math.Max(northLeft, northRight);
        var predictor = northMaximum <= QuadSide || (significance & (significance - 1)) == 0 ? 1 : northMaximum - 1;
        var maximum = Math.Max(Math.Max(topLeft, bottomLeft), Math.Max(topRight, bottomRight));
        var bound = Math.Max(maximum, predictor);
        var residual = bound - predictor;
        var exponentMaximumBound = residual == 0
            ? 0
            : Equal(topLeft, maximum, 1) | Equal(bottomLeft, maximum, QuadSide) | Equal(topRight, maximum, PairWidth) | Equal(bottomRight, maximum, BottomRightBit);
        return new(significance, context, bound, residual, exponentMaximumBound);
    }

    /// <summary>Codes the quad's significance with adaptive run length and its context codeword.</summary>
    /// <param name="initial">Whether the quad lies in the first quad row.</param>
    /// <param name="quad">The quad's coding decisions.</param>
    /// <param name="adaptiveRunLength">The adaptive run length bit-stream.</param>
    /// <param name="variableLengthCode">The variable length code bit-stream.</param>
    /// <returns>The EMB bits the decoder will know.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static int WriteQuad(
        bool initial,
        in Quad quad,
        scoped ref Jpeg2000HighThroughputAdaptiveRunLengthWriter adaptiveRunLength,
        scoped ref Jpeg2000HighThroughputVariableLengthCodeWriter variableLengthCode)
    {
        if (quad.Context == 0)
        {
            adaptiveRunLength.Write(quad.Significance != 0);
            if (quad.Significance == 0)
            {
                return 0;
            }
        }

        var entry = Jpeg2000HighThroughputEncodeCodes.Lookup(initial, quad.Context, quad.Significance, quad.Emb);
        variableLengthCode.Write(entry & Jpeg2000HighThroughputEncodeCodes.CodewordMask, (entry >> Jpeg2000HighThroughputEncodeCodes.LengthShift) & Jpeg2000HighThroughputEncodeCodes.LengthMask);
        return entry >> Jpeg2000HighThroughputEncodeCodes.KnownShift;
    }

    /// <summary>Codes the pair's residuals, including the first-row joint adaptive run length symbol (F.3).</summary>
    /// <param name="initial">Whether the pair lies in the first quad row.</param>
    /// <param name="first">The first quad's residual.</param>
    /// <param name="second">The second quad's residual, or zero.</param>
    /// <param name="adaptiveRunLength">The adaptive run length bit-stream.</param>
    /// <param name="variableLengthCode">The variable length code bit-stream.</param>
    private static void WriteResiduals(
        bool initial,
        int first,
        int second,
        scoped ref Jpeg2000HighThroughputAdaptiveRunLengthWriter adaptiveRunLength,
        scoped ref Jpeg2000HighThroughputVariableLengthCodeWriter variableLengthCode)
    {
        if ((first | second) == 0)
        {
            return;
        }

        if (initial && first > 0 && second > 0)
        {
            var joint = Math.Min(first, second) > PairBias;
            adaptiveRunLength.Write(joint);
            if (joint)
            {
                WriteCodes(Jpeg2000HighThroughputEncodeCodes.Residual(first - PairBias), Jpeg2000HighThroughputEncodeCodes.Residual(second - PairBias), ref variableLengthCode);
                return;
            }

            if (first > PairBias)
            {
                // The second residual is then 1 or 2 and its prefix shrinks to a single bit.
                WriteCodes(Jpeg2000HighThroughputEncodeCodes.Residual(first), new(second - 1, 1, 0, 0, 0, 0), ref variableLengthCode);
                return;
            }
        }

        WriteCodes(Code(first), Code(second), ref variableLengthCode);
    }

    /// <summary>Interleaves two U-VLC codes as prefixes, suffixes, then extensions (T.814 Figure 4).</summary>
    /// <param name="first">The first quad's code.</param>
    /// <param name="second">The second quad's code.</param>
    /// <param name="variableLengthCode">The variable length code bit-stream.</param>
    private static void WriteCodes(
        in Jpeg2000HighThroughputResidualCode first,
        in Jpeg2000HighThroughputResidualCode second,
        scoped ref Jpeg2000HighThroughputVariableLengthCodeWriter variableLengthCode)
    {
        variableLengthCode.Write(first.Prefix, first.PrefixLength);
        variableLengthCode.Write(second.Prefix, second.PrefixLength);
        variableLengthCode.Write(first.Suffix, first.SuffixLength);
        variableLengthCode.Write(second.Suffix, second.SuffixLength);
        variableLengthCode.Write(first.Extension, first.ExtensionLength);
        variableLengthCode.Write(second.Extension, second.ExtensionLength);
    }

    /// <summary>Emits m_n = U - k_n MagSgn bits for each significant sample in quad order.</summary>
    /// <typeparam name="TCode">The MagSgn value type.</typeparam>
    /// <param name="rows">The padded rows around the quad row.</param>
    /// <param name="x">The quad's left column.</param>
    /// <param name="quad">The quad's coding decisions.</param>
    /// <param name="known">The EMB bits the decoder knows.</param>
    /// <param name="magnitudeSign">The MagSgn bit-stream.</param>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static void WriteMagnitudes<TCode>(scoped in Rows<TCode> rows, int x, in Quad quad, int known, scoped ref Jpeg2000HighThroughputMagnitudeSignWriter magnitudeSign)
        where TCode : unmanaged, IBinaryInteger<TCode>
    {
        const int BottomLeft = 1;
        const int TopRight = 2;
        const int BottomRight = 3;
        var significance = quad.Significance;
        if (significance == 0)
        {
            return;
        }

        var codes = rows.Codes;
        var top = rows.Top + x;
        var bottom = top + rows.Stride;
        var bound = quad.Bound;
        WriteSample(codes[top], significance, known, bound, 0, ref magnitudeSign);
        WriteSample(codes[bottom], significance, known, bound, BottomLeft, ref magnitudeSign);
        WriteSample(codes[top + 1], significance, known, bound, TopRight, ref magnitudeSign);
        WriteSample(codes[bottom + 1], significance, known, bound, BottomRight, ref magnitudeSign);
    }

    /// <summary>Emits one sample's MagSgn bits when it is significant.</summary>
    /// <typeparam name="TCode">The MagSgn value type.</typeparam>
    /// <param name="code">The MagSgn value.</param>
    /// <param name="significance">The quad significance pattern.</param>
    /// <param name="known">The EMB bits the decoder knows.</param>
    /// <param name="bound">The exponent bound U.</param>
    /// <param name="sample">The sample's quad index.</param>
    /// <param name="magnitudeSign">The MagSgn bit-stream.</param>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static void WriteSample<TCode>(TCode code, int significance, int known, int bound, int sample, scoped ref Jpeg2000HighThroughputMagnitudeSignWriter magnitudeSign)
        where TCode : unmanaged, IBinaryInteger<TCode>
    {
        if (((significance >> sample) & 1) == 0)
        {
            return;
        }

        var count = bound - ((known >> sample) & 1);
        if (typeof(TCode) == typeof(int))
        {
            magnitudeSign.Write(uint.CreateTruncating(code), count);
        }
        else
        {
            magnitudeSign.WriteWide(ulong.CreateTruncating(code), count);
        }
    }

    /// <summary>Maps a nonzero value to one context bit.</summary>
    /// <param name="value">The contributing exponent or mask.</param>
    /// <param name="bit">The context bit.</param>
    /// <returns>The bit when the value is nonzero.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static int Flag(int value, int bit) => value == 0 ? 0 : bit;

    /// <summary>Maps an exponent equal to the quad maximum to one EMB bit (F.5).</summary>
    /// <param name="value">The sample exponent.</param>
    /// <param name="maximum">The quad's largest exponent.</param>
    /// <param name="bit">The pattern bit.</param>
    /// <returns>The bit when equal.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static int Equal(int value, int maximum, int bit) => value == maximum ? bit : 0;

    /// <summary>Selects a residual's U-VLC code, or no bits for a zero residual.</summary>
    /// <param name="residual">The residual.</param>
    /// <returns>The code components.</returns>
    private static Jpeg2000HighThroughputResidualCode Code(int residual) => residual == 0 ? default : Jpeg2000HighThroughputEncodeCodes.Residual(residual);

    /// <summary>The coding decisions for one quad.</summary>
    /// <param name="Significance">The significance pattern rho.</param>
    /// <param name="Context">The context label c.</param>
    /// <param name="Bound">The exponent bound U.</param>
    /// <param name="Residual">The unsigned residual u.</param>
    /// <param name="Emb">The complete EMB pattern.</param>
    private readonly record struct Quad(int Significance, int Context, int Bound, int Residual, int Emb);

    /// <summary>The padded arrays and the current quad row's position.</summary>
    /// <typeparam name="TCode">The MagSgn value type.</typeparam>
    /// <param name="exponents">The padded exponents.</param>
    /// <param name="codes">The padded MagSgn values.</param>
    /// <param name="top">The index of the quad row's first sample.</param>
    /// <param name="stride">The padded row distance.</param>
    private readonly ref struct Rows<TCode>(ReadOnlySpan<int> exponents, ReadOnlySpan<TCode> codes, int top, int stride)
        where TCode : unmanaged
    {
        /// <summary>Gets the padded exponents.</summary>
        internal ReadOnlySpan<int> Exponents { get; } = exponents;

        /// <summary>Gets the padded MagSgn values.</summary>
        internal ReadOnlySpan<TCode> Codes { get; } = codes;

        /// <summary>Gets the index of the quad row's first sample.</summary>
        internal int Top { get; } = top;

        /// <summary>Gets the padded row distance.</summary>
        internal int Stride { get; } = stride;
    }
}
