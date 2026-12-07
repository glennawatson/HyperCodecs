// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers;
using HyperCodecs.Images;
using NativeCom = HyperCodecs.Platform.Video.MediaFoundation.Com;

namespace HyperCodecs.Platform.Imaging.Windows;

/// <summary>Feeds bounded scanline bands to a Microsoft WIC encoder before copying the finished stream.</summary>
internal static unsafe class WicEncoder
{
    /// <summary>The preferred amount of temporary storage for converted rows.</summary>
    private const int BandByteBudget = 64 * 1024;

    /// <summary>Encodes one image and writes only the committed output.</summary>
    /// <param name="encoding">The native encoder and its accepted scanline format.</param>
    /// <param name="pixels">Packed, top-down, straight RGBA bytes.</param>
    /// <param name="size">The validated source dimensions.</param>
    /// <param name="destination">The writer that receives the committed file.</param>
    /// <param name="reason">The encoder or stream failure, if any.</param>
    /// <param name="cancellationToken">Cancels between native calls and before advancing the writer.</param>
    /// <returns>Whether the complete output was written.</returns>
    internal static bool TryWrite(in WicEncoding encoding, ReadOnlySpan<byte> pixels, ImageSize size, IBufferWriter<byte> destination, out string? reason, CancellationToken cancellationToken)
    {
        void* stream = null;
        void* encoder = null;
        try
        {
            var status = WicWriteInterop.OpenEncoder(encoding.ClassId, &stream, &encoder);
            if (status < 0)
            {
                reason = WicCom.Describe("opening the encoder", status);
                return false;
            }

            status = WriteFrame(encoder, encoding, pixels, size, cancellationToken);
            if (status < 0)
            {
                reason = WicCom.Describe("writing the image frame", status);
                return false;
            }

            cancellationToken.ThrowIfCancellationRequested();
            status = WicWriteInterop.CommitEncoder(encoder);
            if (status < 0)
            {
                reason = WicCom.Describe("committing the encoded image", status);
                return false;
            }

            return WicWriteInterop.CopyFile(stream, destination, out reason, cancellationToken);
        }
        finally
        {
            NativeCom.Release(encoder);
            NativeCom.Release(stream);
        }
    }

    /// <summary>Initializes the single frame, submits the pixel bands and commits the frame.</summary>
    /// <param name="encoder">The initialized container encoder.</param>
    /// <param name="encoding">The input format accepted by the native encoder.</param>
    /// <param name="pixels">The packed source pixels.</param>
    /// <param name="size">The image dimensions.</param>
    /// <param name="cancellationToken">Cancels between native calls.</param>
    /// <returns>The WIC status.</returns>
    private static int WriteFrame(void* encoder, in WicEncoding encoding, ReadOnlySpan<byte> pixels, ImageSize size, CancellationToken cancellationToken)
    {
        void* frame = null;
        try
        {
            var status = WicWriteInterop.OpenFrame(encoder, encoding.PixelFormat, size, &frame);
            if (status < 0)
            {
                return status;
            }

            status = WriteBands(frame, pixels, size, encoding.BytesPerPixel, cancellationToken);
            cancellationToken.ThrowIfCancellationRequested();
            return status < 0 ? status : WicWriteInterop.CommitFrame(frame);
        }
        finally
        {
            NativeCom.Release(frame);
        }
    }

    /// <summary>Converts rows to BGR or BGRA without materializing a second full raster.</summary>
    /// <param name="frame">The initialized WIC frame.</param>
    /// <param name="pixels">The packed source pixels.</param>
    /// <param name="size">The image dimensions.</param>
    /// <param name="bytesPerPixel">The destination bytes per pixel.</param>
    /// <param name="cancellationToken">Cancels between bands.</param>
    /// <returns>The first failed native write status or zero when all rows were written.</returns>
    private static int WriteBands(void* frame, ReadOnlySpan<byte> pixels, ImageSize size, int bytesPerPixel, CancellationToken cancellationToken)
    {
        var sourceStride = size.Width * sizeof(uint);
        var targetStride = size.Width * bytesPerPixel;
        var bandRows = Math.Clamp(BandByteBudget / targetStride, 1, size.Height);
        var rental = ArrayPool<byte>.Shared.Rent(bandRows * targetStride);
        try
        {
            while (!pixels.IsEmpty)
            {
                cancellationToken.ThrowIfCancellationRequested();
                var lines = Math.Min(bandRows, pixels.Length / sourceStride);
                var sourceLength = lines * sourceStride;
                var target = rental.AsSpan(0, lines * targetStride);
                WicPixelRows.Copy(pixels[..sourceLength], target, bytesPerPixel);
                var status = WicWriteInterop.WritePixels(frame, (uint)lines, (uint)targetStride, target);
                if (status < 0)
                {
                    return status;
                }

                pixels = pixels[sourceLength..];
            }

            return 0;
        }
        finally
        {
            ArrayPool<byte>.Shared.Return(rental);
        }
    }
}
