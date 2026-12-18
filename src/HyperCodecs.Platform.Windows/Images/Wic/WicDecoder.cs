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
    private const uint MaximumPixelCount = int.MaxValue / sizeof(uint);

    /// <summary>Reads the first frame dimensions, optionally copying that frame to the caller's buffer.</summary>
    /// <param name="classIdentifier">The exact Microsoft decoder class.</param>
    /// <param name="source">The complete encoded image.</param>
    /// <param name="destination">The disjoint pixel buffer when copying is requested.</param>
    /// <param name="copyPixels">Whether to copy the pixels.</param>
    /// <param name="size">The dimensions on success.</param>
    /// <param name="reason">The reason when the frame cannot be read or copied.</param>
    /// <param name="cancellationToken">Cancels between native calls.</param>
    /// <returns>Whether the first frame was read.</returns>
    internal static bool TryRead(Guid classIdentifier, ReadOnlySpan<byte> source, Span<byte> destination, bool copyPixels, out ImageSize size, out string? reason, CancellationToken cancellationToken)
    {
        fixed (byte* bytes = source)
        {
            void* stream = null;
            void* decoder = null;
            void* frame = null;
            try
            {
                size = default;
                WicReadInterop.OpenStream(bytes, (uint)source.Length, &stream);
                WicReadInterop.OpenFirstFrame(classIdentifier, stream, &decoder, &frame);
                cancellationToken.ThrowIfCancellationRequested();
                return ReadFrame(frame, destination, copyPixels, out size, out reason, cancellationToken);
            }
            catch (IOException exception)
            {
                size = default;
                reason = exception.Message;
                return false;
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
    /// <exception cref="IOException">Windows could not read the dimensions or copy the pixels.</exception>
    internal static bool ReadFrame(void* frame, Span<byte> destination, bool copyPixels, out ImageSize size, out string? reason, CancellationToken cancellationToken)
    {
        size = ReadSize(frame);
        reason = null;
        if (!copyPixels)
        {
            return true;
        }

        var length = size.RedGreenBlueAlphaByteCount;
        ArgumentOutOfRangeException.ThrowIfLessThan(destination.Length, length, nameof(destination));
        WicReadInterop.CopyRedGreenBlueAlpha(frame, (uint)size.Width * sizeof(uint), destination[..length], cancellationToken);
        cancellationToken.ThrowIfCancellationRequested();
        return true;
    }

    /// <summary>Reads only dimensions that fit a packed span.</summary>
    /// <param name="frame">The open WIC frame.</param>
    /// <returns>The dimensions.</returns>
    /// <exception cref="IOException">Windows could not read the dimensions, or they do not fit a packed span.</exception>
    private static ImageSize ReadSize(void* frame)
    {
        WicReadInterop.GetSize(frame, out var width, out var height);
        WicCom.Check(width == 0 || height == 0 || width > MaximumPixelCount / height ? ImageSizeOutOfRange : 0, "reading the packed frame dimensions");
        return new((int)width, (int)height);
    }
}
