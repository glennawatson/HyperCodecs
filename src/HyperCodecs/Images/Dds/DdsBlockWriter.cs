// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers;
using System.Runtime.CompilerServices;

namespace HyperCodecs.Images.Dds;

/// <summary>Writes row-major compressed blocks for a DDS mipmap level.</summary>
internal static class DdsBlockWriter
{
    /// <summary>Encodes a level using bounded writes and stack-only block buffers.</summary>
    /// <param name="pixels">The packed source RGBA8 pixels.</param>
    /// <param name="size">The level's dimensions.</param>
    /// <param name="format">The selected BC format.</param>
    /// <param name="destination">The DDS writer.</param>
    /// <param name="cancellationToken">Cancels between block chunks.</param>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static void Write(ReadOnlySpan<byte> pixels, ImageSize size, DdsBlockFormat format, IBufferWriter<byte> destination, CancellationToken cancellationToken) =>
        WriteBlocks(pixels, size, format, ref destination, cancellationToken);

    /// <summary>Encodes a mipmap level into pre-sized memory.</summary>
    /// <param name="pixels">The packed source RGBA8 pixels.</param>
    /// <param name="size">The level's dimensions.</param>
    /// <param name="format">The selected BC format.</param>
    /// <param name="destination">The memory reserved for the compressed blocks.</param>
    /// <param name="cancellationToken">Cancels between block chunks.</param>
    internal static void Write(ReadOnlySpan<byte> pixels, ImageSize size, DdsBlockFormat format, Memory<byte> destination, CancellationToken cancellationToken)
    {
        var output = new FixedBlockOutput(destination);
        WriteBlocks(pixels, size, format, ref output, cancellationToken);
    }

    /// <summary>Encodes rows of BC blocks to the selected destination.</summary>
    /// <typeparam name="TDestination">The writer implementation.</typeparam>
    /// <param name="pixels">The packed source RGBA8 pixels.</param>
    /// <param name="size">The level's dimensions.</param>
    /// <param name="format">The selected BC format.</param>
    /// <param name="destination">The destination for compressed blocks.</param>
    /// <param name="cancellationToken">Cancels between block chunks.</param>
    private static void WriteBlocks<TDestination>(
        ReadOnlySpan<byte> pixels,
        ImageSize size,
        DdsBlockFormat format,
        scoped ref TDestination destination,
        CancellationToken cancellationToken)
        where TDestination : IBufferWriter<byte>, allows ref struct
    {
        const int edge = DdsBlockDecoder.Edge;
        var blockLength = DdsBlockDecoder.GetBlockLength(format);
        var columns = DdsMipmapLayout.BlockCount(size.Width);
        var maximumBlocks = DdsEncoder.WriteChunkBytes / blockLength;
        var stride = size.Width * ImageSize.PixelBytes;
        Span<byte> scratch = stackalloc byte[DdsBlockDecoder.DecodedLength];
        for (var y = 0; y < size.Height; y += edge)
        {
            var rows = pixels[(y * stride)..];
            var height = Math.Min(edge, size.Height - y);
            for (var start = 0; start < columns;)
            {
                cancellationToken.ThrowIfCancellationRequested();
                var count = Math.Min(maximumBlocks, columns - start);
                var length = count * blockLength;
                var output = destination.GetSpan(length)[..length];
                for (var index = 0; index < count; index++)
                {
                    var x = (start + index) * edge;
                    var width = Math.Min(edge, size.Width - x);
                    Gather(rows[(x * ImageSize.PixelBytes)..], scratch, stride, width, height);
                    EncodeBlock(scratch, output[(index * blockLength)..], format);
                }

                destination.Advance(length);
                start += count;
            }
        }
    }

    /// <summary>Copies an input block, repeating the right and bottom edges when partial.</summary>
    /// <param name="source">The input starting at the block's upper-left pixel.</param>
    /// <param name="block">The packed 4 by 4 scratch block.</param>
    /// <param name="stride">The input row length.</param>
    /// <param name="width">The number of input columns in the block.</param>
    /// <param name="height">The number of input rows in the block.</param>
    private static void Gather(ReadOnlySpan<byte> source, Span<byte> block, int stride, int width, int height)
    {
        var bytes = width * ImageSize.PixelBytes;
        for (var row = 0; row < DdsBlockDecoder.Edge; row++)
        {
            var input = source.Slice(Math.Min(row, height - 1) * stride, bytes);
            var output = block.Slice(row * DdsBlockDecoder.RowBytes, DdsBlockDecoder.RowBytes);
            input.CopyTo(output);
            for (var x = bytes; x < output.Length; x += ImageSize.PixelBytes)
            {
                input[^ImageSize.PixelBytes..].CopyTo(output[x..]);
            }
        }
    }

    /// <summary>Writes the planes in the order required by the selected BC format.</summary>
    /// <param name="pixels">The 4 by 4 source block.</param>
    /// <param name="destination">The encoded block.</param>
    /// <param name="format">The selected BC format.</param>
    private static void EncodeBlock(ReadOnlySpan<byte> pixels, Span<byte> destination, DdsBlockFormat format)
    {
        switch (format)
        {
            case DdsBlockFormat.Bc1:
            {
                DdsBlockColorEncoder.Encode(pixels, destination, format);
                break;
            }

            case DdsBlockFormat.Bc2:
            {
                DdsBlockChannelEncoder.WriteExplicitAlpha(pixels, destination);
                DdsBlockColorEncoder.Encode(pixels, destination[DdsBlockDecoder.ColorBlockLength..], format);
                break;
            }

            case DdsBlockFormat.Bc3:
            {
                DdsBlockChannelEncoder.WriteChannel(pixels, destination, ImageSize.PixelBytes - 1, signed: false);
                DdsBlockColorEncoder.Encode(pixels, destination[DdsBlockDecoder.ColorBlockLength..], format);
                break;
            }

            case DdsBlockFormat.Bc7:
            {
                DdsBc7Encoder.Encode(pixels, destination);
                break;
            }

            default:
            {
                var signed = format is DdsBlockFormat.Bc4Signed or DdsBlockFormat.Bc5Signed;
                DdsBlockChannelEncoder.WriteChannel(pixels, destination, 0, signed);
                if (format is DdsBlockFormat.Bc5Unsigned or DdsBlockFormat.Bc5Signed)
                {
                    DdsBlockChannelEncoder.WriteChannel(pixels, destination[DdsBlockChannel.BlockLength..], 1, signed);
                }

                break;
            }
        }
    }

    /// <summary>Fills the reserved block memory without allocating an output writer.</summary>
    /// <param name="destination">The pre-sized block memory.</param>
    internal ref struct FixedBlockOutput(Memory<byte> destination) : IBufferWriter<byte>
    {
        /// <summary>The slice not yet filled.</summary>
        private Memory<byte> _remaining = destination;

        /// <inheritdoc/>
        void IBufferWriter<byte>.Advance(int count) => _remaining = _remaining[count..];

        /// <inheritdoc/>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        readonly Memory<byte> IBufferWriter<byte>.GetMemory(int sizeHint) => Reserve(sizeHint);

        /// <inheritdoc/>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        readonly Span<byte> IBufferWriter<byte>.GetSpan(int sizeHint) => Reserve(sizeHint).Span;

        /// <summary>Exposes the remaining space after ensuring it can hold the next block chunk.</summary>
        /// <param name="sizeHint">The needed byte count.</param>
        /// <returns>The remaining writable memory.</returns>
        /// <exception cref="ArgumentOutOfRangeException">The space cannot hold the requested chunk.</exception>
        private readonly Memory<byte> Reserve(int sizeHint)
        {
            ArgumentOutOfRangeException.ThrowIfNegative(sizeHint);
            ArgumentOutOfRangeException.ThrowIfGreaterThan(sizeHint, _remaining.Length);
            return _remaining;
        }
    }
}
