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
            WicWriteInterop.OpenEncoder(encoding.ClassIdentifier, &stream, &encoder);
            WriteFrame(encoder, encoding, pixels, size, cancellationToken);
            cancellationToken.ThrowIfCancellationRequested();
            WicWriteInterop.CommitEncoder(encoder);
            WicWriteInterop.CopyFile(stream, destination, cancellationToken);
            reason = null;
            return true;
        }
        catch (IOException exception)
        {
            reason = exception.Message;
            return false;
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
    /// <exception cref="IOException">Windows could not write the frame.</exception>
    private static void WriteFrame(void* encoder, in WicEncoding encoding, ReadOnlySpan<byte> pixels, ImageSize size, CancellationToken cancellationToken)
    {
        void* frame = null;
        try
        {
            WicWriteInterop.OpenFrame(encoder, encoding.PixelFormat, size, &frame);
            WriteBands(frame, pixels, size, encoding.BytesPerPixel, cancellationToken);
            cancellationToken.ThrowIfCancellationRequested();
            WicWriteInterop.CommitFrame(frame);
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
    /// <exception cref="IOException">Windows could not take a band of rows.</exception>
    private static void WriteBands(void* frame, ReadOnlySpan<byte> pixels, ImageSize size, int bytesPerPixel, CancellationToken cancellationToken)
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
                WicWriteInterop.WritePixels(frame, (uint)lines, (uint)targetStride, target);
                pixels = pixels[sourceLength..];
            }
        }
        finally
        {
            ArrayPool<byte>.Shared.Return(rental);
        }
    }
}
