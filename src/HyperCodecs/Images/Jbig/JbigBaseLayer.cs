// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Images.Jbig;

/// <summary>Decodes the base layer using the T.82 two-line and three-line model templates.</summary>
internal static class JbigBaseLayer
{
    /// <summary>The number of probability contexts.</summary>
    internal const int ContextCount = 1024;

    /// <summary>The number of rows between the target and the oldest base template row.</summary>
    internal const int OldRowDistance = 2;

    /// <summary>The right edge of the base template on the preceding row.</summary>
    internal const int PreviousRight = 2;

    /// <summary>The number of preceding pixels in a three-line context's current row.</summary>
    internal const int ThreeLineCurrentBits = 2;

    /// <summary>The number of pixels contributed by the previous and current rows of a three-line context.</summary>
    internal const int ThreeLineRecentBits = 7;

    /// <summary>The three-line template's typical prediction context from Figure 11.</summary>
    internal const int ThreeLineTypicalContext = 0x0e5;

    /// <summary>The reference bits from the oldest row.</summary>
    internal const int OlderMask = 0x07;

    /// <summary>The preceding row reference bits in the three-line template.</summary>
    internal const int ThreeLinePreviousMask = 0x1f;

    /// <summary>The number of preceding pixels in a two-line context's current row.</summary>
    private const int TwoLineCurrentBits = 4;

    /// <summary>The two-line template's typical prediction context from Figure 12.</summary>
    private const int TwoLineTypicalContext = 0x195;

    /// <summary>The preceding row reference bits in the two-line template.</summary>
    private const int TwoLinePreviousMask = 0x3f;

    /// <summary>A mask that limits cancellation latency inside a long image row.</summary>
    private const int CancellationMask = 0xfff;

    /// <summary>Decodes one stripe of base-layer samples, preserving its model state for the next stripe.</summary>
    /// <param name="header">The image coding options and bounds.</param>
    /// <param name="samples">The unpacked binary samples for the current layer.</param>
    /// <param name="firstRow">The first image row in the current stripe.</param>
    /// <param name="markers">Floating markers preceding this stripe.</param>
    /// <param name="coder">The initialized stripe decoder.</param>
    /// <param name="state">The state shared by stripes of this layer.</param>
    /// <param name="cancellationToken">Cancels decoding.</param>
    /// <exception cref="InvalidDataException">A template movement exceeds the stripe bounds.</exception>
    internal static void DecodeStripe(
        JbigHeader header,
        Span<byte> samples,
        int firstRow,
        ReadOnlySpan<byte> markers,
        ref JbigArithmeticDecoder coder,
        ref JbigLayerState state,
        CancellationToken cancellationToken)
    {
        var (width, height) = header.Size;
        var twoLine = (header.Options & JbigHeader.TwoLine) != 0;
        var typical = (header.Options & JbigHeader.Typical) != 0;
        var move = JbigMarkers.ReadMove(ref markers, cancellationToken);
        var endRow = Math.Min(firstRow + header.StripeRows, height);
        for (var row = firstRow; row < endRow; row++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            ApplyMove(header, ref state, (uint)(row - firstRow), ref move, ref markers, twoLine, cancellationToken);
            var target = samples.Slice(row * width, width);
            var previous = GetRow(samples, width, row - 1, state.FirstRow);
            state = state with { Typical = typical && (state.Typical ^ (coder.Read(twoLine ? TwoLineTypicalContext : ThreeLineTypicalContext) == 0)) };
            if (state.Typical)
            {
                CopyTypicalRow(previous, target);
                continue;
            }

            var older = twoLine ? default : GetRow(samples, width, row - OldRowDistance, state.FirstRow);
            var adaptive = GetRow(samples, width, row - state.AdaptiveY, state.FirstRow);
            var window = new JbigBaseRow(previous, older, adaptive, state.AdaptiveX, state is { AdaptiveX: 0, AdaptiveY: 0 }, twoLine);
            DecodeRow(window, target, ref coder, cancellationToken);
        }

        if (move.Row != uint.MaxValue)
        {
            throw new InvalidDataException("The JBIG template change lies outside its stripe.");
        }
    }

    /// <summary>Decodes a non-typical row using sliding windows over its reference rows.</summary>
    /// <param name="window">The template configuration and reference rows.</param>
    /// <param name="target">The row being decoded.</param>
    /// <param name="coder">The arithmetic decoder.</param>
    /// <param name="cancellationToken">Cancels decoding.</param>
    private static void DecodeRow(JbigBaseRow window, Span<byte> target, ref JbigArithmeticDecoder coder, CancellationToken cancellationToken)
    {
        var rowBits = window.TwoLine ? TwoLineCurrentBits : ThreeLineCurrentBits;
        var historyMask = (1 << rowBits) - 1;
        var precedingMask = window.TwoLine ? TwoLinePreviousMask : ThreeLinePreviousMask;
        var prior = (Read(window.Previous, 0) << 1) | Read(window.Previous, 1);
        var older = Read(window.Older, 0);
        var history = 0;
        for (var x = 0; x < target.Length; x++)
        {
            if ((x & CancellationMask) == 0)
            {
                cancellationToken.ThrowIfCancellationRequested();
            }

            prior = ((prior << 1) | Read(window.Previous, x + PreviousRight)) & precedingMask;
            older = ((older << 1) | Read(window.Older, x + 1)) & OlderMask;
            var adjusted = window.UseDefaultAdaptive
                ? prior
                : (prior & ~1) | Read(window.Adaptive, x + window.AdaptiveX);
            var context = (older << ThreeLineRecentBits) | (adjusted << rowBits) | history;
            var sample = coder.Read(context);
            target[x] = (byte)sample;
            history = ((history << 1) | sample) & historyMask;
        }
    }

    /// <summary>Applies the next template movement before its effective row.</summary>
    /// <param name="header">The adaptive template limits.</param>
    /// <param name="state">The stripe model state.</param>
    /// <param name="row">The row relative to the stripe.</param>
    /// <param name="move">The next movement.</param>
    /// <param name="markers">The remaining control markers.</param>
    /// <param name="twoLine">Whether the two-line template is in use.</param>
    /// <param name="cancellationToken">Cancels parsing.</param>
    /// <exception cref="InvalidDataException">The template movements do not have strictly increasing line numbers.</exception>
    private static void ApplyMove(
        JbigHeader header,
        ref JbigLayerState state,
        uint row,
        ref JbigTemplateMove move,
        ref ReadOnlySpan<byte> markers,
        bool twoLine,
        CancellationToken cancellationToken)
    {
        if (move.Row != row)
        {
            return;
        }

        ValidateMove(move, header, twoLine);
        state = state with { AdaptiveX = move.X, AdaptiveY = move.Y };
        move = JbigMarkers.ReadMove(ref markers, cancellationToken);
        if (move.Row <= row)
        {
            throw new InvalidDataException("JBIG template changes must be in increasing row order.");
        }
    }

    /// <summary>Checks bounds, causality and overlap with fixed pixels in the base template.</summary>
    /// <param name="move">The proposed template offset.</param>
    /// <param name="header">The limits from the image header.</param>
    /// <param name="twoLine">Whether the two-line template is in use.</param>
    /// <exception cref="InvalidDataException">The new adaptive location is not valid.</exception>
    private static void ValidateMove(JbigTemplateMove move, JbigHeader header, bool twoLine)
    {
        if (move is { X: 0, Y: 0 })
        {
            return;
        }

        if (Math.Abs(move.X) > header.MaximumX || move.Y > header.MaximumY || Overlaps(move, twoLine))
        {
            throw new InvalidDataException("The JBIG adaptive pixel overlaps its context or exceeds the declared limits.");
        }
    }

    /// <summary>Identifies adaptive offsets that overlap fixed pixels or unknown samples.</summary>
    /// <param name="move">The proposed template offset.</param>
    /// <param name="twoLine">Whether the two-line template is in use.</param>
    /// <returns>Whether the new location cannot be used.</returns>
    private static bool Overlaps(JbigTemplateMove move, bool twoLine)
    {
        const int TwoLinePreviousLeft = -3;
        const int ThreeLinePreviousLeft = -2;
        return move.Y switch
        {
            0 => move.X >= -(twoLine ? TwoLineCurrentBits : ThreeLineCurrentBits),
            1 => move.X >= (twoLine ? TwoLinePreviousLeft : ThreeLinePreviousLeft) && move.X <= 1,
            OldRowDistance => !twoLine && move.X is >= -1 and <= 1,
            _ => false
        };
    }

    /// <summary>Copies a predicted row or supplies background pixels at a stripe reset.</summary>
    /// <param name="previous">The reference row, empty at the top of the model.</param>
    /// <param name="target">The predicted output row.</param>
    private static void CopyTypicalRow(ReadOnlySpan<byte> previous, Span<byte> target)
    {
        if (previous.IsEmpty)
        {
            target.Clear();
            return;
        }

        previous.CopyTo(target);
    }

    /// <summary>Returns the reference row or an empty span for the top border.</summary>
    /// <param name="samples">The unpacked binary samples.</param>
    /// <param name="width">The row width.</param>
    /// <param name="row">The reference row index.</param>
    /// <param name="firstRow">The first row available to the model.</param>
    /// <returns>The row or a background border.</returns>
    private static ReadOnlySpan<byte> GetRow(ReadOnlySpan<byte> samples, int width, int row, int firstRow) => row < firstRow ? [] : samples.Slice(row * width, width);

    /// <summary>Reads a sample using a background border outside the reference row.</summary>
    /// <param name="row">The reference row.</param>
    /// <param name="column">The reference column.</param>
    /// <returns>The binary sample.</returns>
    private static int Read(ReadOnlySpan<byte> row, int column) => (uint)column < (uint)row.Length ? row[column] : 0;

    /// <summary>The rows supplying reference pixels for one output row.</summary>
    /// <param name="previous">The preceding row.</param>
    /// <param name="older">The row two lines back.</param>
    /// <param name="adaptive">The row containing an explicitly moved adaptive pixel.</param>
    /// <param name="adaptiveX">The horizontal offset of the adaptive pixel.</param>
    /// <param name="useDefaultAdaptive">Whether the adaptive pixel is in the preceding row at x+2.</param>
    /// <param name="twoLine">Whether the older row is excluded from the template.</param>
    private readonly ref struct JbigBaseRow(
        ReadOnlySpan<byte> previous,
        ReadOnlySpan<byte> older,
        ReadOnlySpan<byte> adaptive,
        int adaptiveX,
        bool useDefaultAdaptive,
        bool twoLine)
    {
        /// <summary>Gets the preceding row.</summary>
        internal ReadOnlySpan<byte> Previous { get; } = previous;

        /// <summary>Gets the row two lines back.</summary>
        internal ReadOnlySpan<byte> Older { get; } = older;

        /// <summary>Gets the row containing an explicitly moved adaptive pixel.</summary>
        internal ReadOnlySpan<byte> Adaptive { get; } = adaptive;

        /// <summary>Gets the horizontal offset of the adaptive pixel.</summary>
        internal int AdaptiveX { get; } = adaptiveX;

        /// <summary>Gets whether the adaptive pixel is in the preceding row at x+2.</summary>
        internal bool UseDefaultAdaptive { get; } = useDefaultAdaptive;

        /// <summary>Gets whether the older row is excluded from the template.</summary>
        internal bool TwoLine { get; } = twoLine;
    }
}
