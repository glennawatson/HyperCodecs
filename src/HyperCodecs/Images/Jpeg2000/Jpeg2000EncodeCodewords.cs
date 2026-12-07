// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Numerics;
using System.Runtime.CompilerServices;

namespace HyperCodecs.Images.Jpeg2000;

/// <summary>Frames arithmetic and bypass codewords for JPEG 2000 Part 1 block styles.</summary>
internal static class Jpeg2000EncodeCodewords
{
    /// <summary>Writes the Annex D codewords and determines each pass's contribution to its segment.</summary>
    /// <typeparam name="T">The signed coefficient type.</typeparam>
    /// <param name="source">The quantized coefficient plane.</param>
    /// <param name="stride">The distance between tile rows.</param>
    /// <param name="band">The clipped code-block and subband orientation.</param>
    /// <param name="target">Space for all segments, with one scratch byte before each payload.</param>
    /// <param name="lengths">Receives each pass's contribution, excluding scratch bytes.</param>
    /// <param name="coding">The block style and whether quality layers can split segments.</param>
    /// <param name="token">Cancels between magnitude planes.</param>
    /// <returns>The number of significant magnitude planes.</returns>
    /// <exception cref="ArgumentOutOfRangeException">The padded block exceeds the Part 1 workspace.</exception>
    [SkipLocalsInit]
    internal static int WriteCodewords<T>(
        scoped ReadOnlySpan<T> source,
        int stride,
        in Jpeg2000TileBand band,
        scoped Span<byte> target,
        scoped Span<int> lengths,
        Jpeg2000EncodeCodewordsCoding coding,
        CancellationToken token)
        where T : unmanaged, IBinaryInteger<T>, IMinMaxValue<T>
    {
        var size = new ImageSize(band.Width, band.Height);
        var area = (size.Width + Jpeg2000EncodeBlock.Border) * (size.Height + Jpeg2000EncodeBlock.Border);
        if (area is <= 0 or > Jpeg2000Block.MaximumPaddedArea)
        {
            throw new ArgumentOutOfRangeException(nameof(band));
        }

        Span<T> values = stackalloc T[area];
        var bits = Jpeg2000EncodeSamples.ReadBand(source, stride, band, values);
        if (bits == T.Zero)
        {
            return 0;
        }

        var planes = int.CreateTruncating(T.Log2(bits)) + 1;
        ArgumentOutOfRangeException.ThrowIfGreaterThan(planes, band.Quantization.BitPlanes);
        Span<sbyte> signs = stackalloc sbyte[area];
        Span<byte> flags = stackalloc byte[area];
        signs.Clear();
        flags.Clear();
        var verticalCausal = (coding.Style & Jpeg2000BlockStyle.VerticalCausal) != 0;
        var block = new Jpeg2000EncodeBlockWorkspace<T>(values, signs, flags, size, Jpeg2000Block.ContextBase(band.Kind), verticalCausal);
        WriteCodewords(block, planes, target, lengths, coding, token);
        return planes;
    }

    /// <summary>Encodes arithmetic and bypass segments while retaining the significance and probability state.</summary>
    /// <typeparam name="T">The signed coefficient type.</typeparam>
    /// <param name="block">The coefficients and significance state.</param>
    /// <param name="planes">The number of significant planes in the block.</param>
    /// <param name="target">The staged arithmetic output.</param>
    /// <param name="lengths">Receives the pass lengths.</param>
    /// <param name="coding">The code-block flags and prefix requirement.</param>
    /// <param name="token">Cancels between magnitude planes.</param>
    private static void WriteCodewords<T>(
        scoped in Jpeg2000EncodeBlockWorkspace<T> block,
        int planes,
        scoped Span<byte> target,
        scoped Span<int> lengths,
        Jpeg2000EncodeCodewordsCoding coding,
        CancellationToken token)
        where T : unmanaged, IBinaryInteger<T>, IMinMaxValue<T>
    {
        Span<byte> contexts = stackalloc byte[Jpeg2000Block.ContextCount];
        Jpeg2000Block.ResetContexts(contexts);
        var count = Jpeg2000CodingPasses.Count(planes);
        var cursor = 0;
        for (var index = 0; index < count;)
        {
            var passes = Jpeg2000CodingPasses.SegmentPasses(coding.Style, index, count - index);
            var window = new PassWindow(planes, index, coding);
            var passLengths = lengths.Slice(index, passes);
            var length = Jpeg2000CodingPasses.IsRaw(coding.Style, index)
                ? WriteRaw(block, target[(cursor + 1)..], contexts, passLengths, window, token)
                : WriteArithmetic(block, target[cursor..], contexts, passLengths, window, token);
            index += passes;
            cursor += length + 1;
        }
    }

    /// <summary>Writes a complete MQ codeword (T.800 D.4) and bounds the prefixes needed to decode quality cuts.</summary>
    /// <typeparam name="T">The signed coefficient type.</typeparam>
    /// <param name="block">The coefficients and significance state.</param>
    /// <param name="target">The remaining output, starting with a dummy byte.</param>
    /// <param name="contexts">The shared probability states.</param>
    /// <param name="lengths">Receives the per-pass length increments.</param>
    /// <param name="window">The coded bit planes, initial pass number and flags.</param>
    /// <param name="token">Cancels between passes.</param>
    /// <returns>The segment length without the MQ dummy byte.</returns>
    private static int WriteArithmetic<T>(
        scoped in Jpeg2000EncodeBlockWorkspace<T> block,
        scoped Span<byte> target,
        scoped Span<byte> contexts,
        scoped Span<int> lengths,
        PassWindow window,
        CancellationToken token)
        where T : unmanaged, IBinaryInteger<T>, IMinMaxValue<T>
    {
        scoped var writer = new Jpeg2000MqWriter(target);
        var prefix = 0;
        for (var index = 0; index < lengths.Length; index++)
        {
            token.ThrowIfCancellationRequested();
            var number = window.First + index;
            var pass = GetPass(number);
            Jpeg2000EncodeBlock.WritePass(ref writer, block, contexts, T.One << Jpeg2000CodingPasses.Plane(window.Planes, number), pass);
            if (pass == Jpeg2000EncodeBlock.Pass.Cleanup && (window.Coding.Style & Jpeg2000BlockStyle.SegmentationSymbols) != 0)
            {
                WriteSegmentationSymbol(ref writer, ref contexts[Jpeg2000Block.UniformContext]);
            }

            ResetIfRequested(contexts, window.Coding.Style);
            if (window.Coding.TrackPrefixes && pass == Jpeg2000EncodeBlock.Pass.Cleanup)
            {
                prefix = writer.PrefixLength;
            }

            lengths[index] = prefix;
        }

        var end = (window.Coding.Style & Jpeg2000BlockStyle.PredictableTermination) != 0
            ? writer.FinishPredictably()
            : writer.Finish().Length;
        FinishLengths(target, lengths, end);
        return end;
    }

    /// <summary>Writes raw propagation and refinement passes without prediction or MQ updates (T.800 D.6).</summary>
    /// <typeparam name="T">The signed coefficient type.</typeparam>
    /// <param name="block">The coefficients and significance state.</param>
    /// <param name="target">The segment payload space.</param>
    /// <param name="contexts">The shared probability states.</param>
    /// <param name="lengths">Receives the per-pass length increments.</param>
    /// <param name="window">The coded bit planes, initial pass number and flags.</param>
    /// <param name="token">Cancels between passes.</param>
    /// <returns>The segment length including stuffing but not the scratch byte.</returns>
    private static int WriteRaw<T>(
        scoped in Jpeg2000EncodeBlockWorkspace<T> block,
        scoped Span<byte> target,
        scoped Span<byte> contexts,
        scoped Span<int> lengths,
        PassWindow window,
        CancellationToken token)
        where T : unmanaged, IBinaryInteger<T>, IMinMaxValue<T>
    {
        scoped var writer = new Jpeg2000RawWriter(target);
        for (var index = 0; index < lengths.Length; index++)
        {
            token.ThrowIfCancellationRequested();
            var number = window.First + index;
            Jpeg2000EncodeBlock.WritePass(ref writer, block, contexts, T.One << Jpeg2000CodingPasses.Plane(window.Planes, number), GetPass(number));
            ResetIfRequested(contexts, window.Coding.Style);
        }

        // Quality layers end at cleanup passes, never between the two raw passes of a shared segment.
        lengths[..^1].Clear();
        var end = writer.Finish();
        lengths[^1] = end;
        return end;
    }

    /// <summary>Converts prefix endpoints into lengths and moves a trailing FF to the next packet (T.800 B.10.7).</summary>
    /// <param name="target">The terminated codeword including the leading dummy byte.</param>
    /// <param name="lengths">The cumulative bounds that become length increments.</param>
    /// <param name="end">The actual length of the terminated codeword.</param>
    private static void FinishLengths(scoped ReadOnlySpan<byte> target, scoped Span<int> lengths, int end)
    {
        var previous = 0;
        for (var index = 0; index < lengths.Length - 1; index++)
        {
            var current = Math.Min(lengths[index], end);
            if (current > 0 && target[current] == byte.MaxValue)
            {
                current--;
            }

            lengths[index] = current - previous;
            previous = current;
        }

        lengths[^1] = end - previous;
    }

    /// <summary>Restores the initial contexts if requested by the COD flags.</summary>
    /// <param name="contexts">The block's adaptive probability states.</param>
    /// <param name="style">The code-block style.</param>
    private static void ResetIfRequested(scoped Span<byte> contexts, Jpeg2000BlockStyle style)
    {
        if ((style & Jpeg2000BlockStyle.ResetContexts) != 0)
        {
            Jpeg2000Block.ResetContexts(contexts);
        }
    }

    /// <summary>Writes the uniform 1010 symbol after cleanup (T.800 D.5).</summary>
    /// <param name="writer">The MQ writer for the cleanup pass.</param>
    /// <param name="context">The uniform context.</param>
    private static void WriteSegmentationSymbol(scoped ref Jpeg2000MqWriter writer, scoped ref byte context)
    {
        writer.Write(ref context, 1);
        writer.Write(ref context, 0);
        writer.Write(ref context, 1);
        writer.Write(ref context, 0);
    }

    /// <summary>Maps a block-relative pass index to the scan operation inside its bit plane.</summary>
    /// <param name="index">The pass index, starting with the first cleanup.</param>
    /// <returns>The scan operation.</returns>
    private static Jpeg2000EncodeBlock.Pass GetPass(int index) => (Jpeg2000EncodeBlock.Pass)((index + (int)Jpeg2000EncodeBlock.Pass.Cleanup) % Jpeg2000CodingPasses.PassesPerPlane);

    /// <summary>Describes a codeword's position within the block's bit planes.</summary>
    /// <param name="Planes">The total significant planes.</param>
    /// <param name="First">The first pass in the segment.</param>
    /// <param name="Coding">The coding flags and prefix requirement.</param>
    private readonly record struct PassWindow(int Planes, int First, Jpeg2000EncodeCodewordsCoding Coding);
}
