// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using HyperCodecs.Images;
using NativeCom = HyperCodecs.Platform.Video.MediaFoundation.Com;

namespace HyperCodecs.Platform.Imaging.Windows;

/// <summary>Reads the first frame from a pinned encoded buffer in the caller's COM apartment.</summary>
internal static unsafe class WicDecoder
{
    /// <summary>An HRESULT for a decoder report that cannot fit packed RGBA bytes.</summary>
    private const int ImageSizeOutOfRange = unchecked((int)0x88982F51);

    /// <summary>The maximum number of pixels in a signed-length RGBA span.</summary>
    private const uint MaxPixelCount = int.MaxValue / sizeof(uint);

    /// <summary>Reads the first frame dimensions, optionally copying that frame to the caller's buffer.</summary>
    /// <param name="classId">The exact Microsoft decoder class.</param>
    /// <param name="source">The complete encoded image.</param>
    /// <param name="destination">The disjoint pixel buffer when copying is requested.</param>
    /// <param name="copyPixels">Whether to copy the pixels.</param>
    /// <param name="size">The dimensions on success.</param>
    /// <param name="reason">The reason when the frame cannot be read or copied.</param>
    /// <param name="cancellationToken">Cancels between native calls.</param>
    /// <returns>Whether the first frame was read.</returns>
    internal static bool TryRead(Guid classId, ReadOnlySpan<byte> source, Span<byte> destination, bool copyPixels, out ImageSize size, out string? reason, CancellationToken cancellationToken)
    {
        fixed (byte* bytes = source)
        {
            void* stream = null;
            void* decoder = null;
            void* frame = null;
            try
            {
                size = default;
                var status = WicReadInterop.OpenStream(bytes, (uint)source.Length, &stream);
                if (status < 0)
                {
                    reason = WicCom.Describe("opening the encoded input", status);
                    return false;
                }

                status = WicReadInterop.OpenFirstFrame(classId, stream, &decoder, &frame);
                if (status < 0)
                {
                    reason = WicCom.Describe("opening the first frame", status);
                    return false;
                }

                cancellationToken.ThrowIfCancellationRequested();
                return ReadFrame(frame, destination, copyPixels, out size, out reason, cancellationToken);
            }
            finally
            {
                // The stream borrows the pinned input until the frame, decoder and stream are released.
                NativeCom.Release(frame);
                NativeCom.Release(decoder);
                NativeCom.Release(stream);
            }
        }
    }

    /// <summary>Reports dimensions or copies the first frame as native straight RGBA.</summary>
    /// <param name="frame">The open WIC frame.</param>
    /// <param name="destination">The pixel buffer when copying is requested.</param>
    /// <param name="copyPixels">Whether to copy the pixels.</param>
    /// <param name="size">The dimensions on success.</param>
    /// <param name="reason">The failure reason, if any.</param>
    /// <param name="cancellationToken">Cancels before and after the pixel copy.</param>
    /// <returns>Whether the requested frame operation succeeded.</returns>
    /// <exception cref="ArgumentOutOfRangeException">The destination cannot hold the decoded pixels.</exception>
    private static bool ReadFrame(void* frame, Span<byte> destination, bool copyPixels, out ImageSize size, out string? reason, CancellationToken cancellationToken)
    {
        var status = ReadSize(frame, out size);
        if (status < 0)
        {
            reason = WicCom.Describe("reading the packed frame dimensions", status);
            return false;
        }

        reason = null;
        if (!copyPixels)
        {
            return true;
        }

        var length = size.RgbaByteCount;
        ArgumentOutOfRangeException.ThrowIfLessThan(destination.Length, length, nameof(destination));
        status = WicReadInterop.CopyRgba(frame, (uint)size.Width * sizeof(uint), destination[..length], cancellationToken);
        cancellationToken.ThrowIfCancellationRequested();
        if (status >= 0)
        {
            return true;
        }

        size = default;
        reason = WicCom.Describe("copying straight RGBA pixels", status);
        return false;
    }

    /// <summary>Reads only dimensions that fit a packed span.</summary>
    /// <param name="frame">The open WIC frame.</param>
    /// <param name="size">The dimensions on success.</param>
    /// <returns>The native or layout status.</returns>
    private static int ReadSize(void* frame, out ImageSize size)
    {
        size = default;
        var status = WicReadInterop.GetSize(frame, out var width, out var height);
        if (status < 0)
        {
            return status;
        }

        if (width == 0 || height == 0 || width > MaxPixelCount / height)
        {
            return ImageSizeOutOfRange;
        }

        size = new((int)width, (int)height);
        return 0;
    }
}
