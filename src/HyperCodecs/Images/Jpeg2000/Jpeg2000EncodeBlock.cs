// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Numerics;
using System.Runtime.CompilerServices;

namespace HyperCodecs.Images.Jpeg2000;

/// <summary>Writes the Annex D coding passes of a quantized code-block.</summary>
internal static class Jpeg2000EncodeBlock
{
    /// <summary>The number of one-sample edges in each dimension.</summary>
    internal const int Border = 2;

    /// <summary>The largest number of coding passes of a nonempty code-block.</summary>
    internal const int MaximumPasses = 1 + ((Jpeg2000Quantization.MaximumNominalBitPlanes - 1) * Jpeg2000CodingPasses.PassesPerPlane);

    /// <summary>The largest padded block for the fixed 64-by-64, untransformed tile path.</summary>
    private const int FixedPaddedArea = (Jpeg2000Encoder.TileSide + Border) * (Jpeg2000Encoder.TileSide + Border);

    /// <summary>The three passes that describe a plane's magnitude bits.</summary>
    internal enum Pass
    {
        /// <summary>New significance near an existing significant coefficient.</summary>
        Propagate = 0,

        /// <summary>Further bits for previously significant coefficients.</summary>
        Refine = 1,

        /// <summary>Coefficients not visited by earlier passes.</summary>
        Cleanup = 2,
    }

    /// <summary>Encodes one original-resolution component block and writes its packet.</summary>
    /// <param name="source">The packed RGBA image.</param>
    /// <param name="component">The input channel number.</param>
    /// <param name="tile">The clipped tile dimensions and source row stride.</param>
    /// <param name="target">The packet's output space.</param>
    /// <param name="token">Cancels between coefficient bit planes.</param>
    /// <returns>The encoded packet length.</returns>
    [SkipLocalsInit]
    internal static int Write(ReadOnlySpan<byte> source, int component, Jpeg2000EncoderTile tile, Span<byte> target, CancellationToken token)
    {
        var area = (tile.Width + Border) * (tile.Height + Border);
        Span<short> sampleStorage = stackalloc short[FixedPaddedArea];
        Span<sbyte> signStorage = stackalloc sbyte[FixedPaddedArea];
        Span<byte> flagStorage = stackalloc byte[FixedPaddedArea];
        var values = sampleStorage[..area];
        var magnitudeBits = Jpeg2000EncodeSamples.Read(source, component, tile, values, token);
        var size = new ImageSize(tile.Width, tile.Height);
        var block = new Jpeg2000EncodeBlockWorkspace<short>(values, signStorage[..area], flagStorage[..area], size, Jpeg2000Block.ContextBase(Jpeg2000Tile.BandKind.Low), verticalCausal: false);
        var contribution = WriteBody(
            block,
            Jpeg2000EncodePacket.ByteNominalPlanes,
            (uint)magnitudeBits,
            target[Jpeg2000EncodePacket.MaximumHeaderBytes..],
            token);
        return Jpeg2000EncodePacket.Write(target, [contribution]);
    }

    /// <summary>Writes the codeword for one clipped subband without writing its enclosing packet header.</summary>
    /// <typeparam name="T">The signed coefficient type.</typeparam>
    /// <param name="source">The transformed tile in packed subband order.</param>
    /// <param name="stride">The distance between tile rows.</param>
    /// <param name="band">The subband rectangle and its coding parameters.</param>
    /// <param name="target">Space for the MQ dummy byte and codeword.</param>
    /// <param name="token">Cancels coefficient extraction and coding.</param>
    /// <returns>The block contribution to its packet.</returns>
    /// <exception cref="ArgumentOutOfRangeException">The padded block exceeds the Part 1 workspace.</exception>
    [SkipLocalsInit]
    internal static Jpeg2000EncodePacketBlock WriteBand<T>(ReadOnlySpan<T> source, int stride, in Jpeg2000TileBand band, Span<byte> target, CancellationToken token)
        where T : unmanaged, IBinaryInteger<T>, IMinMaxValue<T>
    {
        if (band.Width == 0 || band.Height == 0)
        {
            return default;
        }

        var size = new ImageSize(band.Width, band.Height);
        var area = (size.Width + Border) * (size.Height + Border);
        if (area is <= 0 or > Jpeg2000Block.MaximumPaddedArea)
        {
            throw new ArgumentOutOfRangeException(nameof(band));
        }

        Span<T> values = stackalloc T[area];
        Span<sbyte> signs = stackalloc sbyte[area];
        Span<byte> flags = stackalloc byte[area];
        var magnitudeBits = Jpeg2000EncodeSamples.ReadBand(source, stride, band, values);
        var block = new Jpeg2000EncodeBlockWorkspace<T>(values, signs, flags, size, Jpeg2000Block.ContextBase(band.Kind), verticalCausal: false);
        return WriteBody(block, band.Quantization.BitPlanes, ulong.CreateTruncating(magnitudeBits), target, token);
    }

    /// <summary>Visits stripe columns in the Annex D.1 order.</summary>
    /// <typeparam name="T">The signed coefficient type.</typeparam>
    /// <typeparam name="TWriter">The coding segment's symbol writer.</typeparam>
    /// <param name="writer">The MQ arithmetic writer.</param>
    /// <param name="block">The values and padded significance state.</param>
    /// <param name="contexts">The Annex D arithmetic contexts.</param>
    /// <param name="magnitude">The active magnitude bit.</param>
    /// <param name="pass">The scan's bit-plane pass.</param>
    internal static void WritePass<T, TWriter>(scoped ref TWriter writer, scoped in Jpeg2000EncodeBlockWorkspace<T> block, scoped Span<byte> contexts, T magnitude, Pass pass)
        where T : unmanaged, IBinaryInteger<T>, IMinMaxValue<T>
        where TWriter : IJpeg2000SymbolWriter, allows ref struct
    {
        for (var row = 0; row < block.Size.Height; row += Jpeg2000Block.StripeRows)
        {
            var stripe = new Stripe(((row + 1) * block.Stride) + 1, Math.Min(block.Size.Height - row, Jpeg2000Block.StripeRows));
            switch (pass)
            {
                case Pass.Propagate:
                    {
                        PropagateStripe(ref writer, block, contexts, magnitude, stripe);
                        break;
                    }

                case Pass.Refine:
                    {
                        RefineStripe(ref writer, block, contexts, magnitude, stripe);
                        break;
                    }

                default:
                    {
                        CleanupStripe(ref writer, block, contexts, magnitude, stripe);
                        break;
                    }
            }
        }
    }

    /// <summary>Encodes the magnitude planes of one nonempty block.</summary>
    /// <typeparam name="T">The signed coefficient type.</typeparam>
    /// <param name="block">The padded coefficients and writable significance state.</param>
    /// <param name="nominalPlanes">The available bit planes from the quantizer.</param>
    /// <param name="magnitudeBits">The OR of all coefficient magnitudes.</param>
    /// <param name="target">Space for the MQ dummy byte and codeword.</param>
    /// <param name="token">Cancels between magnitude planes.</param>
    /// <returns>The block contribution to its packet.</returns>
    [SkipLocalsInit]
    private static Jpeg2000EncodePacketBlock WriteBody<T>(
        scoped in Jpeg2000EncodeBlockWorkspace<T> block,
        int nominalPlanes,
        ulong magnitudeBits,
        scoped Span<byte> target,
        CancellationToken token)
        where T : unmanaged, IBinaryInteger<T>, IMinMaxValue<T>
    {
        if (magnitudeBits == 0)
        {
            return new(nominalPlanes, 0, 0);
        }

        var planes = BitOperations.Log2(magnitudeBits) + 1;
        ArgumentOutOfRangeException.ThrowIfGreaterThan(planes, nominalPlanes);
        Span<byte> contexts = stackalloc byte[Jpeg2000Block.ContextCount];
        block.Signs.Clear();
        block.Flags.Clear();
        Jpeg2000Block.ResetContexts(contexts);
        scoped var writer = new Jpeg2000MqWriter(target);
        WritePlanes(ref writer, block, contexts, planes, token);
        return new(nominalPlanes, planes, writer.Finish().Length);
    }

    /// <summary>Scans the initial cleanup plane, then three passes for each remaining plane.</summary>
    /// <typeparam name="T">The signed coefficient type.</typeparam>
    /// <param name="writer">The MQ arithmetic writer.</param>
    /// <param name="block">The values and padded significance state.</param>
    /// <param name="contexts">The Annex D arithmetic contexts.</param>
    /// <param name="planes">The number of significant bit planes.</param>
    /// <param name="token">Cancels between bit planes.</param>
    private static void WritePlanes<T>(scoped ref Jpeg2000MqWriter writer, scoped in Jpeg2000EncodeBlockWorkspace<T> block, scoped Span<byte> contexts, int planes, CancellationToken token)
        where T : unmanaged, IBinaryInteger<T>, IMinMaxValue<T>
    {
        var magnitude = T.One << (planes - 1);
        WritePass(ref writer, block, contexts, magnitude, Pass.Cleanup);
        while (magnitude > T.One)
        {
            token.ThrowIfCancellationRequested();
            magnitude >>= 1;
            WritePass(ref writer, block, contexts, magnitude, Pass.Propagate);
            WritePass(ref writer, block, contexts, magnitude, Pass.Refine);
            WritePass(ref writer, block, contexts, magnitude, Pass.Cleanup);
        }
    }

    /// <summary>Writes the significance propagation pass for candidates with significant neighbors.</summary>
    /// <typeparam name="T">The signed coefficient type.</typeparam>
    /// <typeparam name="TWriter">The coding segment's symbol writer.</typeparam>
    /// <param name="writer">The MQ arithmetic writer.</param>
    /// <param name="block">The values and padded significance state.</param>
    /// <param name="contexts">The Annex D arithmetic contexts.</param>
    /// <param name="magnitude">The active magnitude bit.</param>
    /// <param name="stripe">The stripe's first coefficient and number of rows.</param>
    private static void PropagateStripe<T, TWriter>(scoped ref TWriter writer, scoped in Jpeg2000EncodeBlockWorkspace<T> block, scoped Span<byte> contexts, T magnitude, Stripe stripe)
        where T : unmanaged, IBinaryInteger<T>
        where TWriter : IJpeg2000SymbolWriter, allows ref struct
    {
        var signs = block.Signs;
        var flags = block.Flags;
        var stride = block.Stride;
        for (var column = 0; column < block.Size.Width; column++)
        {
            var index = stripe.Start + column;
            for (var row = 0; row < stripe.Rows; row++, index += stride)
            {
                if (signs[index] != 0 || (flags[index] & Jpeg2000Block.NeighborMask) == 0)
                {
                    continue;
                }

                WriteSignificance(ref writer, block, contexts, magnitude, index, row);
                flags[index] |= Jpeg2000Block.Visited;
            }
        }
    }

    /// <summary>Writes one magnitude bit for coefficients already significant before this plane.</summary>
    /// <typeparam name="T">The signed coefficient type.</typeparam>
    /// <typeparam name="TWriter">The coding segment's symbol writer.</typeparam>
    /// <param name="writer">The MQ arithmetic writer.</param>
    /// <param name="block">The values and padded significance state.</param>
    /// <param name="contexts">The Annex D arithmetic contexts.</param>
    /// <param name="magnitude">The active magnitude bit.</param>
    /// <param name="stripe">The stripe's first coefficient and number of rows.</param>
    private static void RefineStripe<T, TWriter>(scoped ref TWriter writer, scoped in Jpeg2000EncodeBlockWorkspace<T> block, scoped Span<byte> contexts, T magnitude, Stripe stripe)
        where T : unmanaged, IBinaryInteger<T>, IMinMaxValue<T>
        where TWriter : IJpeg2000SymbolWriter, allows ref struct
    {
        var values = block.Values;
        var flags = block.Flags;
        var stride = block.Stride;
        var active = ulong.CreateTruncating(magnitude);
        var priorSignificance = active << 1;
        var alreadyRefined = priorSignificance << 1;
        for (var column = 0; column < block.Size.Width; column++)
        {
            var index = stripe.Start + column;
            for (var row = 0; row < stripe.Rows; row++, index += stride)
            {
                var absolute = ulong.CreateTruncating(values[index] & T.MaxValue);

                // Annex D.3 refines only samples that became significant above the active bit-plane.
                if (absolute < priorSignificance)
                {
                    continue;
                }

                // The original magnitude reveals when significance began, without tracking a refinement flag.
                var context = writer.IsRaw ? 0 : GetRefinementContext(absolute, alreadyRefined, flags, index);
                writer.Write(ref contexts[context], (absolute & active) != 0 ? 1 : 0);
            }
        }
    }

    /// <summary>Uses the neighborhood only for coefficients that first became significant in the previous plane.</summary>
    /// <param name="absolute">The original coefficient magnitude.</param>
    /// <param name="alreadyRefined">The lowest magnitude significant two or more planes ago.</param>
    /// <param name="flags">The neighborhood states in this block.</param>
    /// <param name="index">The padded coefficient index.</param>
    /// <returns>The MQ refinement context.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static int GetRefinementContext(ulong absolute, ulong alreadyRefined, scoped ReadOnlySpan<byte> flags, int index) =>
        absolute >= alreadyRefined ? Jpeg2000Block.LaterRefinementContext : Jpeg2000Block.FirstRefinementContext(flags[index]);

    /// <summary>Writes cleanup runs and the unvisited significance bits in a stripe.</summary>
    /// <typeparam name="T">The signed coefficient type.</typeparam>
    /// <typeparam name="TWriter">The coding segment's symbol writer.</typeparam>
    /// <param name="writer">The MQ arithmetic writer.</param>
    /// <param name="block">The values and padded significance state.</param>
    /// <param name="contexts">The Annex D arithmetic contexts.</param>
    /// <param name="magnitude">The active magnitude bit.</param>
    /// <param name="stripe">The stripe's first coefficient and number of rows.</param>
    private static void CleanupStripe<T, TWriter>(scoped ref TWriter writer, scoped in Jpeg2000EncodeBlockWorkspace<T> block, scoped Span<byte> contexts, T magnitude, Stripe stripe)
        where T : unmanaged, IBinaryInteger<T>
        where TWriter : IJpeg2000SymbolWriter, allows ref struct
    {
        var full = stripe.Rows == Jpeg2000Block.StripeRows;
        for (var column = 0; column < block.Size.Width; column++)
        {
            var index = stripe.Start + column;
            var skipped = full && CanRun(block, index) ? WriteRun(ref writer, block, contexts, magnitude, index) : 0;
            CleanupColumn(ref writer, block, contexts, magnitude, new(index, stripe.Rows), skipped);
        }
    }

    /// <summary>Clears propagation markers and encodes the remaining significance bits of one column.</summary>
    /// <typeparam name="T">The signed coefficient type.</typeparam>
    /// <typeparam name="TWriter">The coding segment's symbol writer.</typeparam>
    /// <param name="writer">The MQ arithmetic writer.</param>
    /// <param name="block">The values and padded significance state.</param>
    /// <param name="contexts">The Annex D arithmetic contexts.</param>
    /// <param name="magnitude">The active magnitude bit.</param>
    /// <param name="column">The column's first coefficient and number of rows.</param>
    /// <param name="skipped">The number of rows already resolved by a run.</param>
    private static void CleanupColumn<T, TWriter>(scoped ref TWriter writer, scoped in Jpeg2000EncodeBlockWorkspace<T> block, scoped Span<byte> contexts, T magnitude, Stripe column, int skipped)
        where T : unmanaged, IBinaryInteger<T>
        where TWriter : IJpeg2000SymbolWriter, allows ref struct
    {
        var signs = block.Signs;
        var flags = block.Flags;
        var stride = block.Stride;
        var index = column.Start + (skipped * stride);
        for (var row = skipped; row < column.Rows; row++, index += stride)
        {
            var state = flags[index];
            if ((state & Jpeg2000Block.Visited) != 0)
            {
                flags[index] = (byte)(state & ~Jpeg2000Block.Visited);
            }
            else if (signs[index] == 0)
            {
                WriteSignificance(ref writer, block, contexts, magnitude, index, row);
            }
        }
    }

    /// <summary>Tests whether the four coefficients are isolated cleanup candidates.</summary>
    /// <typeparam name="T">The signed coefficient type.</typeparam>
    /// <param name="block">The padded significance state.</param>
    /// <param name="index">The first coefficient in the stripe column.</param>
    /// <returns>Whether the run-length shortcut is available.</returns>
    private static bool CanRun<T>(scoped in Jpeg2000EncodeBlockWorkspace<T> block, int index)
        where T : unmanaged, IBinaryInteger<T>
    {
        const byte Excluded = Jpeg2000Block.NeighborMask | Jpeg2000Block.Visited;
        for (var row = 0; row < Jpeg2000Block.StripeRows; row++, index += block.Stride)
        {
            if (block.Signs[index] != 0 || (block.Flags[index] & Excluded) != 0)
            {
                return false;
            }
        }

        return true;
    }

    /// <summary>Writes the first significant row in a four-row run, if any.</summary>
    /// <typeparam name="T">The signed coefficient type.</typeparam>
    /// <typeparam name="TWriter">The coding segment's symbol writer.</typeparam>
    /// <param name="writer">The MQ arithmetic writer.</param>
    /// <param name="block">The values and padded significance state.</param>
    /// <param name="contexts">The Annex D arithmetic contexts.</param>
    /// <param name="magnitude">The active magnitude bit.</param>
    /// <param name="index">The first coefficient in the stripe column.</param>
    /// <returns>The number of rows consumed.</returns>
    private static int WriteRun<T, TWriter>(scoped ref TWriter writer, scoped in Jpeg2000EncodeBlockWorkspace<T> block, scoped Span<byte> contexts, T magnitude, int index)
        where T : unmanaged, IBinaryInteger<T>
        where TWriter : IJpeg2000SymbolWriter, allows ref struct
    {
        for (var row = 0; row < Jpeg2000Block.StripeRows; row++, index += block.Stride)
        {
            if ((block.Values[index] & magnitude) == T.Zero)
            {
                continue;
            }

            writer.Write(ref contexts[Jpeg2000Block.RunContext], 1);
            writer.Write(ref contexts[Jpeg2000Block.UniformContext], row >> 1);
            writer.Write(ref contexts[Jpeg2000Block.UniformContext], row & 1);
            WriteSign(ref writer, block, contexts, index, row);
            return row + 1;
        }

        writer.Write(ref contexts[Jpeg2000Block.RunContext], 0);
        return Jpeg2000Block.StripeRows;
    }

    /// <summary>Writes the bit that can make a coefficient significant.</summary>
    /// <typeparam name="T">The signed coefficient type.</typeparam>
    /// <typeparam name="TWriter">The coding segment's symbol writer.</typeparam>
    /// <param name="writer">The MQ arithmetic writer.</param>
    /// <param name="block">The values and padded significance state.</param>
    /// <param name="contexts">The Annex D arithmetic contexts.</param>
    /// <param name="magnitude">The active magnitude bit.</param>
    /// <param name="index">The padded coefficient position.</param>
    /// <param name="row">The zero-based row in the four-row stripe.</param>
    private static void WriteSignificance<T, TWriter>(scoped ref TWriter writer, scoped in Jpeg2000EncodeBlockWorkspace<T> block, scoped Span<byte> contexts, T magnitude, int index, int row)
        where T : unmanaged, IBinaryInteger<T>
        where TWriter : IJpeg2000SymbolWriter, allows ref struct
    {
        var value = (block.Values[index] & magnitude) != T.Zero ? 1 : 0;
        var context = writer.IsRaw ? 0 : Jpeg2000Block.SignificanceContext(block.Flags[index], block.ContextBase);
        writer.Write(ref contexts[context], value);
        if (value == 0)
        {
            return;
        }

        WriteSign(ref writer, block, contexts, index, row);
    }

    /// <summary>Writes a sign using Table D.3 and marks the newly significant coefficient.</summary>
    /// <typeparam name="T">The signed coefficient type.</typeparam>
    /// <typeparam name="TWriter">The coding segment's symbol writer.</typeparam>
    /// <param name="writer">The MQ arithmetic writer.</param>
    /// <param name="block">The values and padded significance state.</param>
    /// <param name="contexts">The Annex D arithmetic contexts.</param>
    /// <param name="index">The padded coefficient position.</param>
    /// <param name="row">The zero-based row in the four-row stripe.</param>
    private static void WriteSign<T, TWriter>(scoped ref TWriter writer, scoped in Jpeg2000EncodeBlockWorkspace<T> block, scoped Span<byte> contexts, int index, int row)
        where T : unmanaged, IBinaryInteger<T>
        where TWriter : IJpeg2000SymbolWriter, allows ref struct
    {
        var sign = T.IsNegative(block.Values[index]) ? (sbyte)-1 : (sbyte)1;
        if (writer.IsRaw)
        {
            writer.Write(ref contexts[0], sign < 0 ? 1 : 0);
        }
        else
        {
            WritePredictedSign(ref writer, block, contexts, index, row, sign);
        }

        block.Signs[index] = sign;
        Jpeg2000Block.AddNeighbor(block.Flags, index, block.Stride, block.VerticalCausal && row == 0);
    }

    /// <summary>Codes a sign using the Table D.3 prediction and vertical causal rule.</summary>
    /// <typeparam name="T">The signed coefficient type.</typeparam>
    /// <typeparam name="TWriter">The arithmetic symbol writer.</typeparam>
    /// <param name="writer">The symbol writer.</param>
    /// <param name="block">The padded significance state.</param>
    /// <param name="contexts">The Annex D arithmetic contexts.</param>
    /// <param name="index">The padded coefficient position.</param>
    /// <param name="row">The zero-based row in the four-row stripe.</param>
    /// <param name="sign">The sign of the newly significant coefficient.</param>
    private static void WritePredictedSign<T, TWriter>(scoped ref TWriter writer, scoped in Jpeg2000EncodeBlockWorkspace<T> block, scoped Span<byte> contexts, int index, int row, sbyte sign)
        where T : unmanaged, IBinaryInteger<T>
        where TWriter : IJpeg2000SymbolWriter, allows ref struct
    {
        const int Isolated = 9;
        const int VerticalOnly = 10;
        const int HorizontalOnly = 12;
        var signs = block.Signs;
        var horizontal = Math.Sign(signs[index - 1] + signs[index + 1]);
        var below = block.VerticalCausal && row == Jpeg2000Block.StripeRows - 1 ? 0 : signs[index + block.Stride];
        var vertical = Math.Sign(signs[index - block.Stride] + below);
        var context = HorizontalOnly + (horizontal * vertical);
        var predictor = horizontal;
        if (horizontal == 0)
        {
            context = vertical == 0 ? Isolated : VerticalOnly;
            predictor = vertical;
        }

        writer.Write(ref contexts[context], (sign < 0 ? 1 : 0) ^ (predictor < 0 ? 1 : 0));
    }

    /// <summary>The coordinates of one stripe in the Annex D scan order.</summary>
    /// <param name="Start">The first padded coefficient index.</param>
    /// <param name="Rows">The number of rows in the stripe.</param>
    private readonly record struct Stripe(int Start, int Rows);
}
