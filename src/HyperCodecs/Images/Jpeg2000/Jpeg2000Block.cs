// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Numerics;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Runtime.Intrinsics;

namespace HyperCodecs.Images.Jpeg2000;

/// <summary>Decodes the Annex D significance, magnitude and cleanup passes of a code-block.</summary>
internal static class Jpeg2000Block
{
    /// <summary>The vertical stripe size in samples.</summary>
    internal const int StripeRows = 4;

    /// <summary>Marks a sample already considered by the significance pass.</summary>
    internal const byte Visited = 0x40;

    /// <summary>Marks a sample whose magnitude has been refined before.</summary>
    internal const byte Refined = 0x80;

    /// <summary>Extracts the mixed-radix neighborhood counts from a padded state byte.</summary>
    internal const byte NeighborMask = 0x3F;

    /// <summary>The MQ context for a magnitude already refined in a higher plane.</summary>
    internal const int LaterRefinementContext = 16;

    /// <summary>The arithmetic context for cleanup run lengths.</summary>
    internal const int RunContext = 17;

    /// <summary>The arithmetic context with equal probability for each bit.</summary>
    internal const int UniformContext = 18;

    /// <summary>The arithmetic context count.</summary>
    internal const int ContextCount = UniformContext + 1;

    /// <summary>The supported coded depth for ordinary wide blocks, including transformed 24-bit source samples.</summary>
    internal const int MaximumWideBitPlanes = 26;

    /// <summary>The largest padded buffer is for a 1024-by-4 or 4-by-1024 code-block (T.800 A.6.1).</summary>
    internal const int MaximumPaddedArea = (Jpeg2000Header.MaximumBlockSide + Border) * (StripeRows + Border);

    /// <summary>The number of magnitude bits available in an untagged signed coefficient.</summary>
    private const int WorkspaceBitPlanes = (sizeof(short) * Jpeg2000SamplePrecision.ByteBits) - 1;

    /// <summary>The three counts possible along a horizontal or vertical axis.</summary>
    private const int AxisStates = 3;

    /// <summary>The five possible counts of significant diagonal neighbors.</summary>
    private const int DiagonalStates = 5;

    /// <summary>The contribution made by one newly significant vertical neighbor.</summary>
    private const byte VerticalWeight = AxisStates;

    /// <summary>The contribution made by one newly significant diagonal neighbor.</summary>
    private const byte DiagonalWeight = AxisStates * AxisStates;

    /// <summary>The number of different packed neighborhood counts.</summary>
    private const int NeighborStates = DiagonalWeight * DiagonalStates;

    /// <summary>The lookup base for the diagonally high-pass band.</summary>
    private const int DiagonalBase = NeighborStates + NeighborStates;

    /// <summary>The added border sample on each side of the block.</summary>
    private const int Border = 2;

    /// <summary>The arithmetic context for each neighborhood and subband orientation in T.800 Table D.1.</summary>
    private static readonly byte[] NeighborContexts = BuildNeighborContexts();

    /// <summary>Decodes all included passes and writes the coefficients into their subband rectangle.</summary>
    /// <param name="body">The single compressed codeword segment.</param>
    /// <param name="packet">The packet parameters.</param>
    /// <param name="band">The subband bounds and orientation.</param>
    /// <param name="destination">The full coefficient plane.</param>
    /// <param name="planeWidth">The full coefficient-plane stride.</param>
    /// <param name="cancellationToken">Cancels coefficient decoding.</param>
    internal static void Decode(ReadOnlySpan<byte> body, Jpeg2000Packet packet, in Jpeg2000TileBand band, Span<int> destination, int planeWidth, CancellationToken cancellationToken)
    {
        var segments = new Jpeg2000BlockSegments(body);
        Decode(ref segments, packet, band, destination, planeWidth, Jpeg2000BlockStyle.None, cancellationToken);
    }

    /// <summary>Decodes a block's codeword segments using the signalled Annex D coding modes.</summary>
    /// <param name="segments">The compressed codeword segments in pass order.</param>
    /// <param name="packet">The cumulative pass count and magnitude depth.</param>
    /// <param name="band">The clipped output rectangle and band orientation.</param>
    /// <param name="destination">The full coefficient plane.</param>
    /// <param name="planeWidth">The full coefficient-plane stride.</param>
    /// <param name="style">The flags from COD.</param>
    /// <param name="cancellationToken">Cancels coefficient decoding.</param>
    /// <exception cref="NotSupportedException">A code-block requires wider coefficient storage.</exception>
    internal static void Decode(
        scoped ref Jpeg2000BlockSegments segments,
        Jpeg2000Packet packet,
        in Jpeg2000TileBand band,
        scoped Span<int> destination,
        int planeWidth,
        Jpeg2000BlockStyle style,
        CancellationToken cancellationToken)
    {
        if ((style & Jpeg2000HighThroughputCoding.Style) != 0)
        {
            Jpeg2000HighThroughputBlock.Decode(ref segments, packet, band, destination, planeWidth, style, cancellationToken);
            return;
        }

        var precision = band.Quantization;
        var fits = precision.RegionShift == 0 ? packet.BitPlanes <= MaximumWideBitPlanes : precision.BitPlanes <= Jpeg2000Quantization.MaximumBitPlanes;
        if (!fits)
        {
            throw new NotSupportedException("The JPEG 2000 code-block requires a wider coefficient workspace.");
        }

        if (precision.RegionShift == 0 && packet.BitPlanes > WorkspaceBitPlanes)
        {
            DecodeBlock<int>(ref segments, packet, band, destination, planeWidth, style, cancellationToken);
        }
        else
        {
            DecodeBlock<short>(ref segments, packet, band, destination, planeWidth, style, cancellationToken);
        }
    }

    /// <summary>Decodes an ordinary reversible block into a 64-bit coefficient plane.</summary>
    /// <param name="segments">The compressed codewords in pass order.</param>
    /// <param name="packet">The included passes and magnitude depth.</param>
    /// <param name="band">The block's subband rectangle and orientation.</param>
    /// <param name="destination">The coefficient plane containing the subband.</param>
    /// <param name="planeWidth">The coefficient-plane stride.</param>
    /// <param name="style">The flags from COD.</param>
    /// <param name="token">Cancels coefficient decoding.</param>
    /// <exception cref="NotSupportedException">An high throughput block needs more than 64-bit coefficients.</exception>
    /// <exception cref="InvalidDataException">The block's magnitude depth exceeds the Part 1 range.</exception>
    [SkipLocalsInit]
    internal static void DecodeWide(
        scoped ref Jpeg2000BlockSegments segments,
        Jpeg2000Packet packet,
        in Jpeg2000TileBand band,
        scoped Span<long> destination,
        int planeWidth,
        Jpeg2000BlockStyle style,
        CancellationToken token)
    {
        if ((style & Jpeg2000HighThroughputCoding.Style) != 0)
        {
            Jpeg2000HighThroughputBlock.DecodeWide(ref segments, packet, band, destination, planeWidth, style, token);
            return;
        }

        if ((uint)packet.BitPlanes > band.Quantization.CodedBitPlanes)
        {
            throw new InvalidDataException("The JPEG 2000 block exceeds the Part 1 magnitude range.");
        }

        var area = (band.Width + Border) * (band.Height + Border);
        if (area is <= 0 or > MaximumPaddedArea)
        {
            throw new InvalidDataException("The padded JPEG 2000 code-block exceeds its supported area.");
        }

        Span<long> samples = stackalloc long[area];
        Span<byte> flags = stackalloc byte[area];
        var block = new Block<long>(samples, flags, band, (style & Jpeg2000BlockStyle.VerticalCausal) != 0);
        DecodeCodewords(ref segments, block, packet, style, token);
        StoreWideBand(block, destination, planeWidth, packet);
    }

    /// <summary>Initializes the context labels to the states in T.800 Table D.7.</summary>
    /// <param name="contexts">The arithmetic contexts for the current block.</param>
    internal static void ResetContexts(Span<byte> contexts)
    {
        contexts.Clear();
        contexts[0] = 0x08;
        contexts[RunContext] = 0x06;
        contexts[UniformContext] = 0x5C;
    }

    /// <summary>Gets the significance context for a sample's cached neighborhood.</summary>
    /// <param name="state">The neighborhood and pass state byte.</param>
    /// <param name="contextBase">The table offset for the orientation.</param>
    /// <returns>The context label from T.800 Table D.1.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static int SignificanceContext(byte state, int contextBase) => NeighborContexts[contextBase + (state & NeighborMask)];

    /// <summary>Selects the first-refinement context based on existing significant neighbors (T.800 Table D.4).</summary>
    /// <param name="flags">The padded sample state.</param>
    /// <returns>The MQ context number.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static int FirstRefinementContext(byte flags)
    {
        const int Isolated = 14;
        const int HasNeighbors = 15;
        return (flags & NeighborMask) == 0 ? Isolated : HasNeighbors;
    }

    /// <summary>Returns the T.800 D.3 refinement context and marks the first refinement.</summary>
    /// <param name="flags">The padded sample state.</param>
    /// <returns>The MQ context number.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static int RefinementContext(ref byte flags)
    {
        var state = flags;
        if ((state & Refined) != 0)
        {
            return LaterRefinementContext;
        }

        flags = (byte)(state | Refined);
        return FirstRefinementContext(state);
    }

    /// <summary>Finds the significance context table for the orientation in T.800 Table D.1.</summary>
    /// <param name="kind">The subband orientation.</param>
    /// <returns>The offset of the orientation's table.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static int ContextBase(Jpeg2000Tile.BandKind kind) => kind switch
    {
        Jpeg2000Tile.BandKind.Horizontal => NeighborStates,
        Jpeg2000Tile.BandKind.Diagonal => DiagonalBase,
        _ => 0,
    };

    /// <summary>Updates the cached counts once when a coefficient first becomes significant.</summary>
    /// <param name="flags">The padded state bytes, including unused edge neighbors.</param>
    /// <param name="index">The newly significant coefficient's index.</param>
    /// <param name="stride">The distance between rows in the padded block.</param>
    /// <param name="skipAbove">Whether the row above belongs to an earlier causal stripe.</param>
    internal static void AddNeighbor(Span<byte> flags, int index, int stride, bool skipAbove)
    {
        var above = index - stride;
        var below = index + stride;
        if (!skipAbove)
        {
            flags[above - 1] += DiagonalWeight;
            flags[above] += VerticalWeight;
            flags[above + 1] += DiagonalWeight;
        }

        flags[index - 1]++;
        flags[index + 1]++;
        flags[below - 1] += DiagonalWeight;
        flags[below] += VerticalWeight;
        flags[below + 1] += DiagonalWeight;
    }

    /// <summary>Runs one significance propagation scan and one refinement scan of a block with any symbol source.</summary>
    /// <typeparam name="TReader">The arithmetic or raw symbol source.</typeparam>
    /// <param name="decoder">The symbol reader.</param>
    /// <param name="samples">The padded sample storage.</param>
    /// <param name="flags">The padded state storage.</param>
    /// <param name="band">The unpadded subband geometry.</param>
    /// <param name="contexts">The arithmetic contexts.</param>
    /// <param name="magnitude">The current bit-plane value.</param>
    internal static void ScanSignificanceAndRefinement<TReader>(
        scoped ref TReader decoder,
        scoped Span<short> samples,
        scoped Span<byte> flags,
        in Jpeg2000TileBand band,
        scoped Span<byte> contexts,
        short magnitude)
        where TReader : IJpeg2000SymbolReader, allows ref struct
    {
        var block = new Block<short>(samples, flags, band, false);
        Propagate(ref decoder, block, contexts, magnitude);
        Refine(ref decoder, block, contexts, magnitude);
    }

    /// <summary>Decodes Annex D codewords in the narrowest supported signed workspace.</summary>
    /// <typeparam name="T">The signed coefficient type.</typeparam>
    /// <param name="segments">The compressed codeword segments.</param>
    /// <param name="packet">The cumulative passes and significant planes.</param>
    /// <param name="band">The subband rectangle.</param>
    /// <param name="destination">The full coefficient plane.</param>
    /// <param name="planeWidth">The coefficient row stride.</param>
    /// <param name="style">The block coding style.</param>
    /// <param name="token">Cancels arithmetic decoding.</param>
    /// <exception cref="InvalidDataException">The padded block does not fit the supported dimensions.</exception>
    [SkipLocalsInit]
    private static void DecodeBlock<T>(
        scoped ref Jpeg2000BlockSegments segments,
        Jpeg2000Packet packet,
        in Jpeg2000TileBand band,
        scoped Span<int> destination,
        int planeWidth,
        Jpeg2000BlockStyle style,
        CancellationToken token)
        where T : unmanaged, IBinaryInteger<T>
    {
        var area = (band.Width + Border) * (band.Height + Border);
        if (area is <= 0 or > MaximumPaddedArea)
        {
            throw new InvalidDataException("The padded JPEG 2000 code-block exceeds its supported area.");
        }

        Span<T> samples = stackalloc T[area];
        Span<byte> flags = stackalloc byte[area];
        var block = new Block<T>(samples, flags, band, (style & Jpeg2000BlockStyle.VerticalCausal) != 0);
        DecodeCodewords(ref segments, block, packet, style, token);
        StoreBand(block, destination, planeWidth, packet);
    }

    /// <summary>Decodes every available pass using the prepared coefficient workspace.</summary>
    /// <typeparam name="T">The signed coefficient type.</typeparam>
    /// <param name="segments">The compressed codewords in pass order.</param>
    /// <param name="block">The padded coefficient buffers.</param>
    /// <param name="packet">The included passes and magnitude depth.</param>
    /// <param name="style">The flags from COD.</param>
    /// <param name="token">Cancels coefficient decoding.</param>
    [SkipLocalsInit]
    private static void DecodeCodewords<T>(
        scoped ref Jpeg2000BlockSegments segments,
        scoped Block<T> block,
        Jpeg2000Packet packet,
        Jpeg2000BlockStyle style,
        CancellationToken token)
        where T : unmanaged, IBinaryInteger<T>
    {
        // Only the clipped block and its border need clearing. The context reset initializes every state.
        Span<byte> contexts = stackalloc byte[ContextCount];
        block.Samples.Clear();
        block.Flags.Clear();
        ResetContexts(contexts);

        if (style == Jpeg2000BlockStyle.None)
        {
            var decoder = new Jpeg2000Mq(segments.Read(0));
            DecodePlanes(ref decoder, block, contexts, packet, token);
        }
        else
        {
            DecodeStyled(ref segments, block, contexts, packet, style, token);
        }
    }

    /// <summary>Starts a new symbol reader at each terminated arithmetic or raw segment (T.800 D.4 and D.6).</summary>
    /// <typeparam name="T">The signed coefficient type.</typeparam>
    /// <param name="segments">The codeword segments of the block.</param>
    /// <param name="block">The code-block's coefficient and context-neighbor state.</param>
    /// <param name="contexts">The arithmetic contexts shared by the block's coding passes.</param>
    /// <param name="packet">The total coding passes and magnitude depth.</param>
    /// <param name="style">The active COD block style.</param>
    /// <param name="token">Cancels decoding.</param>
    private static void DecodeStyled<T>(
        scoped ref Jpeg2000BlockSegments segments,
        scoped Block<T> block,
        scoped Span<byte> contexts,
        Jpeg2000Packet packet,
        Jpeg2000BlockStyle style,
        CancellationToken token)
        where T : unmanaged, IBinaryInteger<T>
    {
        int count;
        for (var pass = 0; pass < packet.Passes; pass += count)
        {
            token.ThrowIfCancellationRequested();
            count = Jpeg2000CodingPasses.SegmentPasses(style, pass, packet.Passes - pass);
            var body = segments.Read(pass);
            var window = new PassWindow(pass, pass + count, packet.BitPlanes, style);
            if (Jpeg2000CodingPasses.IsRaw(style, pass))
            {
                DecodeRaw(body, block, contexts, window);
            }
            else
            {
                DecodeArithmetic(body, block, contexts, window, token);
            }
        }
    }

    /// <summary>Decodes a terminated or truncated raw segment (T.800 D.6).</summary>
    /// <typeparam name="T">The signed coefficient type.</typeparam>
    /// <param name="body">The encoded raw symbols.</param>
    /// <param name="block">The partially reconstructed block.</param>
    /// <param name="contexts">The contexts to reset when requested.</param>
    /// <param name="window">The consecutive passes in this segment.</param>
    private static void DecodeRaw<T>(ReadOnlySpan<byte> body, scoped Block<T> block, scoped Span<byte> contexts, PassWindow window)
        where T : unmanaged, IBinaryInteger<T>
    {
        var reader = new Jpeg2000RawSymbols(body);
        for (var pass = window.First; pass < window.End; pass++)
        {
            var magnitude = Magnitude(block, Jpeg2000CodingPasses.Plane(window.BitPlanes, pass));
            if ((uint)pass % Jpeg2000CodingPasses.PassesPerPlane == 1)
            {
                Propagate(ref reader, block, contexts, magnitude);
            }
            else
            {
                Refine(ref reader, block, contexts, magnitude);
            }
        }

        if ((window.Style & Jpeg2000BlockStyle.ResetContexts) != 0)
        {
            ResetContexts(contexts);
        }
    }

    /// <summary>Decodes an MQ segment, applying the context reset and cleanup symbol options (T.800 D.3 and D.5).</summary>
    /// <typeparam name="T">The signed coefficient type.</typeparam>
    /// <param name="body">The arithmetic codeword bytes.</param>
    /// <param name="block">The partially reconstructed block.</param>
    /// <param name="contexts">The arithmetic contexts to carry or reset.</param>
    /// <param name="window">The consecutive passes in this segment.</param>
    /// <param name="token">Cancels decoding between passes.</param>
    private static void DecodeArithmetic<T>(ReadOnlySpan<byte> body, scoped Block<T> block, scoped Span<byte> contexts, PassWindow window, CancellationToken token)
        where T : unmanaged, IBinaryInteger<T>
    {
        var decoder = new Jpeg2000Mq(body);
        for (var pass = window.First; pass < window.End; pass++)
        {
            token.ThrowIfCancellationRequested();
            var plane = Jpeg2000CodingPasses.Plane(window.BitPlanes, pass);
            var magnitude = Magnitude(block, plane);
            switch (pass % Jpeg2000CodingPasses.PassesPerPlane)
            {
                case 0:
                    {
                        Cleanup(ref decoder, block, contexts, magnitude);
                        if ((window.Style & Jpeg2000BlockStyle.SegmentationSymbols) != 0)
                        {
                            var mayBeTruncated = pass + 1 == window.End && !Jpeg2000CodingPasses.IsTerminatedCleanup(window.Style, pass, plane);
                            CheckSegmentationSymbol(ref decoder, ref contexts[UniformContext], mayBeTruncated);
                        }

                        break;
                    }

                case 1:
                    {
                        Propagate(ref decoder, block, contexts, magnitude);
                        break;
                    }

                default:
                    {
                        Refine(ref decoder, block, contexts, magnitude);
                        break;
                    }
            }

            if ((window.Style & Jpeg2000BlockStyle.ResetContexts) == 0)
            {
                continue;
            }

            ResetContexts(contexts);
        }
    }

    /// <summary>Checks the error resilience symbol 1010 at the end of a cleanup pass (T.800 D.5).</summary>
    /// <param name="decoder">The MQ reader.</param>
    /// <param name="context">The uniform arithmetic context.</param>
    /// <param name="mayBeTruncated">Whether the segment ends at a quality cut before its termination.</param>
    /// <exception cref="InvalidDataException">The signalled segmentation symbol is incorrect.</exception>
    private static void CheckSegmentationSymbol(scoped ref Jpeg2000Mq decoder, ref byte context, bool mayBeTruncated)
    {
        const int SymbolBits = 4;
        const int Expected = 0xA;
        var symbol = 0;
        for (var bit = 0; bit < SymbolBits; bit++)
        {
            symbol = (symbol << 1) | decoder.Read(ref context);
        }

        // Padding can complete coefficients at a quality cut without preserving the final check symbol.
        if (symbol != Expected && (!mayBeTruncated || !decoder.IsPadding))
        {
            throw new InvalidDataException("Invalid JPEG 2000 segmentation symbol.");
        }
    }

    /// <summary>Copies the unpadded block to the target subband rectangle.</summary>
    /// <typeparam name="T">The signed coefficient type.</typeparam>
    /// <param name="block">The block working buffers.</param>
    /// <param name="destination">The full coefficient plane.</param>
    /// <param name="planeWidth">The full coefficient-plane stride.</param>
    /// <param name="packet">The number of passes actually decoded.</param>
    private static void StoreBand<T>(Block<T> block, Span<int> destination, int planeWidth, Jpeg2000Packet packet)
        where T : unmanaged, IBinaryInteger<T>
    {
        var band = block.Band;
        if (band.Quantization.RegionShift != 0)
        {
            StoreRegionBand(block, destination, planeWidth, packet);
            return;
        }

        var scale = band.Quantization.Scale;
        if (scale != 0)
        {
            var step = Jpeg2000QuantizationReconstruction.ForPacket(packet, scale);
            StoreIrreversible(block, MemoryMarshal.Cast<int, float>(destination), planeWidth, step);
            return;
        }

        var interval = Jpeg2000QuantizationReconstruction.ForPacket(packet, 1);
        if (interval.HasReversibleMidpoint)
        {
            StoreReversibleMidpoints(block, destination, planeWidth, interval);
            return;
        }

        for (var y = 0; y < band.Height; y++)
        {
            var samples = block.Samples.Slice(block.Index(0, y), band.Width);
            var target = destination.Slice(((band.Top + y) * planeWidth) + band.Left, band.Width);
            if (typeof(T) == typeof(short))
            {
                WidenRow(MemoryMarshal.Cast<T, short>(samples), target);
            }
            else
            {
                MemoryMarshal.Cast<T, int>(samples).CopyTo(target);
            }
        }
    }

    /// <summary>Restores partially decoded reversible magnitudes at the integer midpoint (T.800 E.1.2.2).</summary>
    /// <typeparam name="T">The signed working coefficient type.</typeparam>
    /// <param name="block">The decoded magnitudes.</param>
    /// <param name="destination">The reusable coefficient plane.</param>
    /// <param name="planeWidth">The distance between plane rows.</param>
    /// <param name="interval">The reconstruction intervals implied by the last pass.</param>
    private static void StoreReversibleMidpoints<T>(Block<T> block, Span<int> destination, int planeWidth, Jpeg2000QuantizationReconstruction interval)
        where T : unmanaged, IBinaryInteger<T>
    {
        var band = block.Band;
        for (var y = 0; y < band.Height; y++)
        {
            var row = block.Samples.Slice(block.Index(0, y), band.Width);
            var target = destination.Slice(((band.Top + y) * planeWidth) + band.Left, band.Width);
            for (var x = 0; x < row.Length; x++)
            {
                target[x] = interval.RestoreReversible(int.CreateTruncating(row[x]));
            }
        }
    }

    /// <summary>Copies exact coefficients or writes their irreversible double-precision reconstruction in place.</summary>
    /// <param name="block">The decoded signed magnitudes and subband geometry.</param>
    /// <param name="destination">The reusable integer or floating-point coefficient plane.</param>
    /// <param name="planeWidth">The distance between plane rows.</param>
    /// <param name="packet">The coded magnitude depth and passes.</param>
    private static void StoreWideBand(Block<long> block, Span<long> destination, int planeWidth, Jpeg2000Packet packet)
    {
        var band = block.Band;
        var quantization = band.Quantization;
        var shifted = quantization.RegionShift != 0;
        var steps = GetWideReconstruction(packet, quantization);
        var partial = steps.Background.HasReversibleMidpoint || (shifted && steps.Region.HasReversibleMidpoint);
        for (var y = 0; y < band.Height; y++)
        {
            var samples = block.Samples.Slice(block.Index(0, y), band.Width);
            var target = destination.Slice(((band.Top + y) * planeWidth) + band.Left, band.Width);
            if (quantization.Scale != 0)
            {
                ReconstructWideRow(samples, MemoryMarshal.Cast<long, double>(target), steps);
            }
            else if (partial)
            {
                ReconstructWideReversible(samples, target, steps, shifted);
            }
            else if (shifted)
            {
                Jpeg2000Region.RestoreRow(samples, target);
            }
            else
            {
                samples.CopyTo(target);
            }
        }
    }

    /// <summary>Reconstructs integers from the available magnitude bits, removing Maxshift tags when present.</summary>
    /// <param name="source">The decoded signed magnitudes.</param>
    /// <param name="target">The integer coefficients.</param>
    /// <param name="steps">The intervals for region and background coefficients.</param>
    /// <param name="shifted">Whether the magnitudes can contain a region tag.</param>
    private static void ReconstructWideReversible(ReadOnlySpan<long> source, Span<long> target, in WideReconstruction steps, bool shifted)
    {
        for (var index = 0; index < source.Length; index++)
        {
            var value = source[index];
            if (shifted && Math.Abs(value) >= Jpeg2000Region.WideTag)
            {
                target[index] = steps.Region.RestoreReversible(value - (Math.Sign(value) * Jpeg2000Region.WideTag));
            }
            else
            {
                target[index] = steps.Background.RestoreReversible(value);
            }
        }
    }

    /// <summary>Builds the separate midpoint intervals for background and ROI magnitudes.</summary>
    /// <param name="packet">The available bit planes and passes.</param>
    /// <param name="quantization">The scale and Maxshift parameters.</param>
    /// <returns>The reconstruction intervals for each coefficient class.</returns>
    private static WideReconstruction GetWideReconstruction(Jpeg2000Packet packet, Jpeg2000QuantizationParameters quantization)
    {
        const int AfterPropagation = 2;
        const double Half = 0.5;
        var plane = Jpeg2000CodingPasses.Plane(packet.BitPlanes, packet.Passes - 1);
        var propagate = (uint)packet.Passes % Jpeg2000CodingPasses.PassesPerPlane == AfterPropagation;
        var background = 1L << Math.Min(plane, quantization.BitPlanes);
        var shifted = plane - quantization.RegionShift;
        var region = 1L << Math.Max(0, shifted);
        return new(
            quantization.Scale * Half,
            new(background, propagate ? background + background : long.MaxValue),
            new(region, propagate && shifted >= 0 ? region + region : long.MaxValue));
    }

    /// <summary>Applies the quantization scale and the midpoint for each coefficient's available magnitude bits.</summary>
    /// <param name="samples">The decoded signed magnitudes.</param>
    /// <param name="target">The dequantized coefficient row.</param>
    /// <param name="step">The reconstruction intervals from T.800 E.1.1.2.</param>
    private static void ReconstructWideRow(ReadOnlySpan<long> samples, Span<double> target, in WideReconstruction step)
    {
        for (var index = 0; index < samples.Length; index++)
        {
            var value = samples[index];
            var sign = Math.Sign(value);
            var isRegion = Math.Abs(value) >= Jpeg2000Region.WideTag;
            var restored = isRegion ? value - (sign * Jpeg2000Region.WideTag) : value;
            var interval = isRegion ? step.Region : step.Background;
            var midpoint = Math.Abs(restored) >= interval.Threshold ? interval.Threshold : interval.Midpoint;
            target[index] = ((restored + restored) + (sign * midpoint)) * step.HalfScale;
        }
    }

    /// <summary>Stores Maxshift magnitudes and reconstructs their separate precision intervals.</summary>
    /// <typeparam name="T">The signed coefficient type.</typeparam>
    /// <param name="block">The unpadded block and its coefficient state.</param>
    /// <param name="destination">The full coefficient plane.</param>
    /// <param name="planeWidth">The component plane stride.</param>
    /// <param name="packet">The available coding passes.</param>
    private static void StoreRegionBand<T>(Block<T> block, Span<int> destination, int planeWidth, Jpeg2000Packet packet)
        where T : unmanaged, IBinaryInteger<T>
    {
        var band = block.Band;
        var scale = band.Quantization.Scale;
        var steps = Jpeg2000RegionSteps.ForPacket(packet, band.Quantization);
        for (var y = 0; y < band.Height; y++)
        {
            // Tagged Maxshift magnitudes always use the narrow representation.
            var samples = MemoryMarshal.Cast<T, short>(block.Samples.Slice(block.Index(0, y), band.Width));
            var target = destination.Slice(((band.Top + y) * planeWidth) + band.Left, band.Width);
            if (scale == 0)
            {
                Jpeg2000Region.RestoreRow(samples, target, steps);
            }
            else
            {
                Jpeg2000Region.RestoreRow(samples, MemoryMarshal.Cast<int, float>(target), steps);
            }
        }
    }

    /// <summary>Reconstructs irreversible coefficients into the same storage used by reversible tiles.</summary>
    /// <typeparam name="T">The signed coefficient type.</typeparam>
    /// <param name="block">The decoded signed magnitudes.</param>
    /// <param name="destination">The full floating-point coefficient plane.</param>
    /// <param name="planeWidth">The plane stride, in samples.</param>
    /// <param name="step">The quantization scale and midpoint for the decoded passes.</param>
    private static void StoreIrreversible<T>(Block<T> block, Span<float> destination, int planeWidth, Jpeg2000QuantizationReconstruction step)
        where T : unmanaged, IBinaryInteger<T>
    {
        var band = block.Band;
        for (var y = 0; y < band.Height; y++)
        {
            var samples = block.Samples.Slice(block.Index(0, y), band.Width);
            var target = destination.Slice(((band.Top + y) * planeWidth) + band.Left, band.Width);
            if (typeof(T) == typeof(short))
            {
                Jpeg2000Quantization.ReconstructRow(MemoryMarshal.Cast<T, short>(samples), target, step);
            }
            else
            {
                Jpeg2000Quantization.ReconstructRow(MemoryMarshal.Cast<T, int>(samples), target, step);
            }
        }
    }

    /// <summary>Sign-extends decoded magnitudes into the in-place wavelet workspace.</summary>
    /// <param name="source">One code-block row without its padded border.</param>
    /// <param name="target">The matching slice of the component plane.</param>
    private static void WidenRow(ReadOnlySpan<short> source, Span<int> target)
    {
        var index = 0;
        if (Vector128.IsHardwareAccelerated)
        {
            for (; index <= source.Length - Vector128<short>.Count; index += Vector128<short>.Count)
            {
                var values = Vector128.LoadUnsafe(in source[index]);
                Vector128.WidenLower(values).StoreUnsafe(ref target[index]);
                Vector128.WidenUpper(values).StoreUnsafe(ref target[index + Vector128<int>.Count]);
            }
        }

        for (; index < source.Length; index++)
        {
            target[index] = source[index];
        }
    }

    /// <summary>Decodes the initial cleanup pass and the remaining bit planes.</summary>
    /// <typeparam name="T">The signed coefficient type.</typeparam>
    /// <param name="decoder">The MQ decoder.</param>
    /// <param name="block">The block working buffers.</param>
    /// <param name="contexts">The arithmetic contexts.</param>
    /// <param name="packet">The packet parameters.</param>
    /// <param name="cancellationToken">Cancels between bit planes.</param>
    private static void DecodePlanes<T>(scoped ref Jpeg2000Mq decoder, scoped Block<T> block, scoped Span<byte> contexts, Jpeg2000Packet packet, CancellationToken cancellationToken)
        where T : unmanaged, IBinaryInteger<T>
    {
        var plane = packet.BitPlanes - 1;
        Cleanup(ref decoder, block, contexts, Magnitude(block, plane));
        var remaining = packet.Passes - 1;
        while (remaining > 0)
        {
            cancellationToken.ThrowIfCancellationRequested();
            plane--;
            var magnitude = Magnitude(block, plane);
            Propagate(ref decoder, block, contexts, magnitude);
            remaining--;
            if (remaining > 0)
            {
                Refine(ref decoder, block, contexts, magnitude);
                remaining--;
            }

            if (remaining <= 0)
            {
                continue;
            }

            Cleanup(ref decoder, block, contexts, magnitude);
            remaining--;
        }
    }

    /// <summary>Maps a coded bit plane to a magnitude in the padded coefficient state.</summary>
    /// <typeparam name="T">The signed coefficient type.</typeparam>
    /// <param name="block">The subband's quantization and ROI settings.</param>
    /// <param name="plane">The zero-based coded plane.</param>
    /// <returns>The significance magnitude, optionally tagged as a region coefficient.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static T Magnitude<T>(scoped Block<T> block, int plane)
        where T : unmanaged, IBinaryInteger<T> =>
        block.RegionShift == 0 ? T.One << plane : Jpeg2000Region.Magnitude<T>(plane, block.Band.Quantization);

    /// <summary>Visits previously insignificant coefficients with significant neighbors.</summary>
    /// <typeparam name="T">The signed coefficient type.</typeparam>
    /// <typeparam name="TReader">The arithmetic or raw symbol source.</typeparam>
    /// <param name="decoder">The symbol reader.</param>
    /// <param name="block">The block working buffers.</param>
    /// <param name="contexts">The arithmetic contexts.</param>
    /// <param name="magnitude">The current bit-plane value.</param>
    private static void Propagate<TReader, T>(scoped ref TReader decoder, scoped Block<T> block, scoped Span<byte> contexts, T magnitude)
        where TReader : IJpeg2000SymbolReader, allows ref struct
        where T : unmanaged, IBinaryInteger<T>
    {
        for (var y = 0; y < block.Band.Height; y += StripeRows)
        {
            var rows = Math.Min(StripeRows, block.Band.Height - y);
            var start = block.Index(0, y);
            var end = start + block.Band.Width;
            for (var column = start; column < end; column++)
            {
                PropagateColumn(ref decoder, block, contexts, column, magnitude, rows);
            }
        }
    }

    /// <summary>Scans a constant-size stripe column in packet order, with a bounded tail at the bottom of the block.</summary>
    /// <typeparam name="T">The signed coefficient type.</typeparam>
    /// <typeparam name="TReader">The arithmetic or raw symbol source.</typeparam>
    /// <param name="decoder">The symbol reader.</param>
    /// <param name="block">The block working buffers.</param>
    /// <param name="contexts">The arithmetic contexts.</param>
    /// <param name="top">The padded index of the column's first row.</param>
    /// <param name="magnitude">The current bit-plane value.</param>
    /// <param name="rows">The number of samples in this column.</param>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static void PropagateColumn<TReader, T>(scoped ref TReader decoder, scoped Block<T> block, scoped Span<byte> contexts, int top, T magnitude, int rows)
        where TReader : IJpeg2000SymbolReader, allows ref struct
        where T : unmanaged, IBinaryInteger<T>
    {
        if (rows != StripeRows)
        {
            for (var row = 0; row < rows; row++, top += block.Stride)
            {
                PropagateSample(ref decoder, block, contexts, top, magnitude, row);
            }

            return;
        }

        const int ThirdRow = 2;
        const int LastRow = StripeRows - 1;
        var stride = block.Stride;
        PropagateSample(ref decoder, block, contexts, top, magnitude, 0);
        PropagateSample(ref decoder, block, contexts, top + stride, magnitude, 1);
        PropagateSample(ref decoder, block, contexts, top + (stride * ThirdRow), magnitude, ThirdRow);
        PropagateSample(ref decoder, block, contexts, top + (stride * LastRow), magnitude, LastRow);
    }

    /// <summary>Decodes one significance-propagation candidate.</summary>
    /// <typeparam name="T">The signed coefficient type.</typeparam>
    /// <typeparam name="TReader">The arithmetic or raw symbol source.</typeparam>
    /// <param name="decoder">The symbol reader.</param>
    /// <param name="block">The block working buffers.</param>
    /// <param name="contexts">The arithmetic contexts.</param>
    /// <param name="index">The padded sample index.</param>
    /// <param name="magnitude">The current bit-plane value.</param>
    /// <param name="stripeRow">The current row in the four-row stripe.</param>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static void PropagateSample<TReader, T>(scoped ref TReader decoder, scoped Block<T> block, scoped Span<byte> contexts, int index, T magnitude, int stripeRow)
        where TReader : IJpeg2000SymbolReader, allows ref struct
        where T : unmanaged, IBinaryInteger<T>
    {
        var neighbors = block.Flags[index] & NeighborMask;
        if (neighbors == 0 || block.Samples[index] != T.Zero)
        {
            return;
        }

        var context = decoder.IsRaw ? 0 : NeighborContexts[block.ContextBase + neighbors];
        ReadSignificance(ref decoder, block, contexts, index, magnitude, context, stripeRow);
        block.Flags[index] |= Visited;
    }

    /// <summary>Extends the magnitudes of coefficients significant before this bit plane.</summary>
    /// <typeparam name="T">The signed coefficient type.</typeparam>
    /// <typeparam name="TReader">The arithmetic or raw symbol source.</typeparam>
    /// <param name="decoder">The symbol reader.</param>
    /// <param name="block">The block working buffers.</param>
    /// <param name="contexts">The arithmetic contexts.</param>
    /// <param name="magnitude">The current bit-plane value.</param>
    private static void Refine<TReader, T>(scoped ref TReader decoder, scoped Block<T> block, scoped Span<byte> contexts, T magnitude)
        where TReader : IJpeg2000SymbolReader, allows ref struct
        where T : unmanaged, IBinaryInteger<T>
    {
        var coefficients = block.Samples;
        var flags = block.Flags;
        var regionShift = block.RegionShift;
        for (var y = 0; y < block.Band.Height; y += StripeRows)
        {
            var rows = Math.Min(StripeRows, block.Band.Height - y);
            for (var x = 0; x < block.Band.Width; x++)
            {
                var index = block.Index(x, y);
                for (var row = 0; row < rows; row++, index += block.Stride)
                {
                    RefineSample(ref decoder, contexts, ref coefficients[index], ref flags[index], magnitude, regionShift);
                }
            }
        }
    }

    /// <summary>Decodes one magnitude-refinement candidate.</summary>
    /// <typeparam name="T">The signed coefficient type.</typeparam>
    /// <typeparam name="TReader">The arithmetic or raw symbol source.</typeparam>
    /// <param name="decoder">The symbol reader.</param>
    /// <param name="contexts">The arithmetic contexts.</param>
    /// <param name="coefficient">The signed decoded magnitude.</param>
    /// <param name="flags">The padded significance and refinement state.</param>
    /// <param name="magnitude">The current bit-plane value.</param>
    /// <param name="regionShift">The component's Maxshift value, or zero without Maxshift.</param>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static void RefineSample<TReader, T>(
        scoped ref TReader decoder,
        scoped Span<byte> contexts,
        scoped ref T coefficient,
        scoped ref byte flags,
        T magnitude,
        int regionShift)
        where TReader : IJpeg2000SymbolReader, allows ref struct
        where T : unmanaged, IBinaryInteger<T>
    {
        if (coefficient == T.Zero || (flags & Visited) != 0)
        {
            return;
        }

        // Once bypass begins, every later refinement uses raw bits and never reads the MQ refinement state.
        var context = decoder.IsRaw ? 0 : RefinementContext(ref flags);
        if (decoder.Read(ref contexts[context]) == 0)
        {
            return;
        }

        if (regionShift != 0)
        {
            magnitude = Jpeg2000Region.Refinement(coefficient, magnitude);
        }

        coefficient += coefficient < T.Zero ? -magnitude : magnitude;
    }

    /// <summary>Decodes the coefficients that were not handled by the earlier passes.</summary>
    /// <typeparam name="T">The signed coefficient type.</typeparam>
    /// <param name="decoder">The MQ decoder.</param>
    /// <param name="block">The block working buffers.</param>
    /// <param name="contexts">The arithmetic contexts.</param>
    /// <param name="magnitude">The current bit-plane value.</param>
    private static void Cleanup<T>(scoped ref Jpeg2000Mq decoder, scoped Block<T> block, scoped Span<byte> contexts, T magnitude)
        where T : unmanaged, IBinaryInteger<T>
    {
        for (var y = 0; y < block.Band.Height; y += StripeRows)
        {
            var rows = Math.Min(StripeRows, block.Band.Height - y);
            var start = block.Index(0, y);
            var end = start + block.Band.Width;
            for (var column = start; column < end; column++)
            {
                CleanupColumn(ref decoder, block, contexts, magnitude, column, rows);
            }
        }
    }

    /// <summary>Decodes a stripe column, using the run-length mode when the four contexts are zero.</summary>
    /// <typeparam name="T">The signed coefficient type.</typeparam>
    /// <param name="decoder">The MQ decoder.</param>
    /// <param name="block">The block working buffers.</param>
    /// <param name="contexts">The arithmetic contexts.</param>
    /// <param name="magnitude">The current bit-plane value.</param>
    /// <param name="index">The stripe's first padded sample index.</param>
    /// <param name="rows">The number of rows in the stripe.</param>
    private static void CleanupColumn<T>(scoped ref Jpeg2000Mq decoder, scoped Block<T> block, scoped Span<byte> contexts, T magnitude, int index, int rows)
        where T : unmanaged, IBinaryInteger<T>
    {
        var start = 0;
        var stride = block.Stride;
        if (rows == StripeRows && EligibleRun(block, index))
        {
            if (decoder.Read(ref contexts[RunContext]) == 0)
            {
                return;
            }

            var first = (decoder.Read(ref contexts[UniformContext]) << 1) | decoder.Read(ref contexts[UniformContext]);
            index += first * stride;
            ReadSign(ref decoder, block, contexts, index, magnitude, first);
            start = first + 1;
            index += stride;
        }

        for (var row = start; row < rows; row++, index += stride)
        {
            ref var flags = ref block.Flags[index];
            if ((flags & Visited) == 0 && block.Samples[index] == T.Zero)
            {
                var context = NeighborContexts[block.ContextBase + (flags & NeighborMask)];
                ReadSignificance(ref decoder, block, contexts, index, magnitude, context, row);
            }

            flags &= unchecked((byte)~Visited);
        }
    }

    /// <summary>Checks that an entire four-sample stripe column qualifies for run-length coding.</summary>
    /// <typeparam name="T">The signed coefficient type.</typeparam>
    /// <param name="block">The block working buffers.</param>
    /// <param name="index">The first padded sample index.</param>
    /// <returns>Whether all samples are unvisited, insignificant, and isolated.</returns>
    private static bool EligibleRun<T>(Block<T> block, int index)
        where T : unmanaged, IBinaryInteger<T>
    {
        for (var row = 0; row < StripeRows; row++, index += block.Stride)
        {
            if ((block.Flags[index] & (Visited | NeighborMask)) != 0 || block.Samples[index] != T.Zero)
            {
                return false;
            }
        }

        return true;
    }

    /// <summary>Reads the bit that may make a sample significant.</summary>
    /// <typeparam name="T">The signed coefficient type.</typeparam>
    /// <typeparam name="TReader">The arithmetic or raw symbol source.</typeparam>
    /// <param name="decoder">The symbol reader.</param>
    /// <param name="block">The block working buffers.</param>
    /// <param name="contexts">The arithmetic contexts.</param>
    /// <param name="index">The padded sample index.</param>
    /// <param name="magnitude">The first magnitude bit.</param>
    /// <param name="context">The neighborhood context.</param>
    /// <param name="stripeRow">The current row in the four-row stripe.</param>
    private static void ReadSignificance<TReader, T>(scoped ref TReader decoder, scoped Block<T> block, scoped Span<byte> contexts, int index, T magnitude, int context, int stripeRow)
        where TReader : IJpeg2000SymbolReader, allows ref struct
        where T : unmanaged, IBinaryInteger<T>
    {
        if (decoder.Read(ref contexts[context]) != 0)
        {
            ReadSign(ref decoder, block, contexts, index, magnitude, stripeRow);
        }
    }

    /// <summary>Reads a newly significant sample's sign using Table D.3 or the raw bit from D.6.</summary>
    /// <typeparam name="T">The signed coefficient type.</typeparam>
    /// <typeparam name="TReader">The arithmetic or raw symbol source.</typeparam>
    /// <param name="decoder">The symbol reader.</param>
    /// <param name="block">The block working buffers.</param>
    /// <param name="contexts">The arithmetic contexts.</param>
    /// <param name="index">The padded sample index.</param>
    /// <param name="magnitude">The first magnitude bit.</param>
    /// <param name="stripeRow">The current row in the four-row stripe.</param>
    /// <exception cref="InvalidDataException">The codestream turned on a plane outside the unscaled range.</exception>
    private static void ReadSign<TReader, T>(scoped ref TReader decoder, scoped Block<T> block, scoped Span<byte> contexts, int index, T magnitude, int stripeRow)
        where TReader : IJpeg2000SymbolReader, allows ref struct
        where T : unmanaged, IBinaryInteger<T>
    {
        if (magnitude == T.Zero)
        {
            throw new InvalidDataException("JPEG 2000 background magnitude exceeds its subband precision.");
        }

        var sign = decoder.IsRaw ? decoder.Read(ref contexts[0]) : PredictSign(ref decoder, block, contexts, index, stripeRow);
        block.Samples[index] = sign == 0 ? magnitude : -magnitude;
        AddNeighbor(block.Flags, index, block.Stride, block.VerticalCausal && stripeRow == 0);
    }

    /// <summary>Reads a sign using horizontal and vertical neighbors as context (T.800 Table D.3).</summary>
    /// <typeparam name="T">The signed coefficient type.</typeparam>
    /// <typeparam name="TReader">The arithmetic reader type.</typeparam>
    /// <param name="decoder">The arithmetic symbol reader.</param>
    /// <param name="block">The block working buffers.</param>
    /// <param name="contexts">The arithmetic contexts.</param>
    /// <param name="index">The padded sample index.</param>
    /// <param name="stripeRow">The current row in the four-row stripe.</param>
    /// <returns>The coefficient's actual sign bit.</returns>
    private static int PredictSign<TReader, T>(scoped ref TReader decoder, scoped Block<T> block, scoped Span<byte> contexts, int index, int stripeRow)
        where TReader : IJpeg2000SymbolReader, allows ref struct
        where T : unmanaged, IBinaryInteger<T>
    {
        const int Isolated = 9;
        const int VerticalOnly = 10;
        const int HorizontalOnly = 12;
        var samples = block.Samples;
        var horizontal = Math.Sign(T.Sign(samples[index - 1]) + T.Sign(samples[index + 1]));
        var below = block.VerticalCausal && stripeRow == StripeRows - 1 ? 0 : T.Sign(samples[index + block.Stride]);
        var vertical = Math.Sign(T.Sign(samples[index - block.Stride]) + below);
        var predictor = horizontal;
        var context = HorizontalOnly + (horizontal * vertical);
        if (horizontal == 0)
        {
            predictor = vertical;
            context = vertical == 0 ? Isolated : VerticalOnly;
        }

        return decoder.Read(ref contexts[context]) ^ (predictor < 0 ? 1 : 0);
    }

    /// <summary>Precomputes Table D.1 for the three distinct orientations.</summary>
    /// <returns>The context lookup in ordinary, transposed, and diagonal order.</returns>
    private static byte[] BuildNeighborContexts()
    {
        var table = new byte[DiagonalBase + NeighborStates];
        for (var diagonal = 0; diagonal < DiagonalStates; diagonal++)
        {
            for (var vertical = 0; vertical < AxisStates; vertical++)
            {
                for (var horizontal = 0; horizontal < AxisStates; horizontal++)
                {
                    var state = horizontal + (vertical * VerticalWeight) + (diagonal * DiagonalWeight);
                    table[state] = (byte)LowLowContext(horizontal, vertical, diagonal);
                    table[NeighborStates + state] = (byte)LowLowContext(vertical, horizontal, diagonal);
                    table[DiagonalBase + state] = (byte)HighHighContext(horizontal + vertical, diagonal);
                }
            }
        }

        return table;
    }

    /// <summary>Maps the neighbor counts for the LL and LH subbands.</summary>
    /// <param name="primary">The count along the subband's dominant axis.</param>
    /// <param name="secondary">The count along the other axis.</param>
    /// <param name="diagonals">The diagonal count.</param>
    /// <returns>The context label.</returns>
    private static int LowLowContext(int primary, int secondary, int diagonals)
    {
        const int Two = 2;
        const int HorizontalOnly = 5;
        const int OneHorizontalDiagonal = 6;
        const int BothDirections = 7;
        const int TwoHorizontal = 8;
        return primary switch
        {
            Two => TwoHorizontal,
            1 when secondary != 0 => BothDirections,
            1 when diagonals != 0 => OneHorizontalDiagonal,
            1 => HorizontalOnly,
            _ when secondary != 0 => Two + secondary,
            _ => Math.Min(Two, diagonals),
        };
    }

    /// <summary>Maps the neighbor counts for the HH subband.</summary>
    /// <param name="axes">The combined horizontal and vertical count.</param>
    /// <param name="diagonals">The diagonal count.</param>
    /// <returns>The context label.</returns>
    private static int HighHighContext(int axes, int diagonals)
    {
        const int Two = 2;
        const int OneDiagonalBase = 3;
        const int TwoDiagonalsBase = 6;
        const int AllDiagonals = 8;
        return diagonals switch
        {
            0 => Math.Min(Two, axes),
            1 => OneDiagonalBase + Math.Min(Two, axes),
            Two => TwoDiagonalsBase + Math.Min(1, axes),
            _ => AllDiagonals,
        };
    }

    /// <summary>Identifies the coding passes held in a single codeword segment.</summary>
    /// <param name="First">The first coding pass.</param>
    /// <param name="End">The exclusive end of the segment's coding passes.</param>
    /// <param name="BitPlanes">The number of magnitude bit planes in the code-block.</param>
    /// <param name="Style">The code-block coding options.</param>
    private readonly record struct PassWindow(int First, int End, int BitPlanes, Jpeg2000BlockStyle Style);

    /// <summary>The intervals available after a code-block's last irreversible pass.</summary>
    /// <param name="HalfScale">The quantizer step divided by two.</param>
    /// <param name="Background">The interval for background samples.</param>
    /// <param name="Region">The interval for ROI samples.</param>
    private readonly record struct WideReconstruction(double HalfScale, MagnitudeInterval Background, MagnitudeInterval Region);

    /// <summary>The irreversible reconstruction interval for one class of magnitude.</summary>
    /// <param name="Midpoint">The interval width reconstructed in the active magnitude plane.</param>
    /// <param name="Threshold">The first magnitude that missed refinement in that plane.</param>
    private readonly record struct MagnitudeInterval(long Midpoint, long Threshold)
    {
        /// <summary>Gets whether an integer coefficient may have one or more missing low bits.</summary>
        internal bool HasReversibleMidpoint => Midpoint > 1 || Threshold != long.MaxValue;

        /// <summary>Reconstructs the integer midpoint of the remaining magnitude interval (T.800 E.1.2.2).</summary>
        /// <param name="value">The known signed magnitude.</param>
        /// <returns>The reconstructed integer coefficient.</returns>
        internal long RestoreReversible(long value)
        {
            var interval = Math.Abs(value) >= Threshold ? Threshold : Midpoint;
            return value + (Math.Sign(value) * (interval >> 1));
        }
    }

    /// <summary>Stores samples and flags with one zero-valued border on every side.</summary>
    /// <typeparam name="T">The signed coefficient type.</typeparam>
    /// <param name="samples">The padded sample storage.</param>
    /// <param name="flags">The padded state storage.</param>
    /// <param name="band">The unpadded subband geometry.</param>
    /// <param name="verticalCausal">Whether neighborhoods exclude the stripe below.</param>
    private readonly ref struct Block<T>(Span<T> samples, Span<byte> flags, Jpeg2000TileBand band, bool verticalCausal)
        where T : unmanaged, IBinaryInteger<T>
    {
        /// <summary>Gets the padded sample storage.</summary>
        internal Span<T> Samples { get; } = samples;

        /// <summary>Gets the padded state flags.</summary>
        internal Span<byte> Flags { get; } = flags;

        /// <summary>Gets the unpadded subband geometry.</summary>
        internal Jpeg2000TileBand Band { get; } = band;

        /// <summary>Gets the effective component's Maxshift value.</summary>
        internal int RegionShift => Band.Quantization.RegionShift;

        /// <summary>Gets the padded row stride.</summary>
        internal int Stride { get; } = band.Width + Border;

        /// <summary>Gets whether neighborhoods exclude the stripe below.</summary>
        internal bool VerticalCausal { get; } = verticalCausal;

        /// <summary>Gets the start of this orientation's neighborhood table.</summary>
        internal int ContextBase { get; } = Jpeg2000Block.ContextBase(band.Kind);

        /// <summary>Finds the padded index of a sample.</summary>
        /// <param name="x">The sample column.</param>
        /// <param name="y">The sample row.</param>
        /// <returns>The padded sample index.</returns>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        internal int Index(int x, int y) => ((y + 1) * Stride) + x + 1;
    }
}
