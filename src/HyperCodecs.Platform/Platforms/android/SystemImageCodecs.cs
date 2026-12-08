// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers;
using System.Runtime.CompilerServices;
using HyperCodecs.Images;
using HyperCodecs.Platform.Images;

namespace HyperCodecs.Platform;

/// <summary>Uses Android's built-in decoder and encoder when their native API is available.</summary>
internal static unsafe class SystemImageCodecs
{
    /// <summary>Reads the logical dimensions of the first image.</summary>
    /// <param name="source">The complete encoded image bytes.</param>
    /// <param name="size">Receives the dimensions on success.</param>
    /// <param name="reason">Receives why the dimensions could not be read.</param>
    /// <param name="cancellationToken">Cancels the metadata read.</param>
    /// <returns>Whether Android recognized the image and its dimensions fit in one RGBA span.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static bool TryGetSize(ReadOnlySpan<byte> source, out ImageSize size, out string? reason, CancellationToken cancellationToken) =>
        TryRead(source, [], decode: false, out size, out reason, cancellationToken);

    /// <summary>Decodes the first image directly into packed straight RGBA8.</summary>
    /// <param name="source">The complete encoded image bytes.</param>
    /// <param name="destination">A separate output buffer large enough to hold the raster. Its contents are unspecified on decoding failure.</param>
    /// <param name="size">Receives the dimensions on success.</param>
    /// <param name="reason">Receives why decoding could not complete.</param>
    /// <param name="cancellationToken">Cancels before or after the native decode.</param>
    /// <returns>Whether Android successfully decoded the full image.</returns>
    /// <exception cref="ArgumentException">The source and destination overlap.</exception>
    internal static bool TryDecode(ReadOnlySpan<byte> source, Span<byte> destination, out ImageSize size, out string? reason, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (source.Overlaps(destination))
        {
            throw new ArgumentException("The encoded image and destination must not overlap.", nameof(destination));
        }

        return TryRead(source, destination, decode: true, out size, out reason, cancellationToken);
    }

    /// <summary>Compresses packed RGBA8 using Android's PNG or JPEG encoder.</summary>
    /// <param name="format">The requested still-image format.</param>
    /// <param name="pixels">Packed top-down straight RGBA8. JPEG discards alpha.</param>
    /// <param name="size">The input dimensions in pixels.</param>
    /// <param name="destination">Receives no bytes unless the encoder succeeds.</param>
    /// <param name="reason">Receives why encoding could not complete.</param>
    /// <param name="cancellationToken">Cancels before or after native compression.</param>
    /// <returns>Whether the system encoder produced a complete image.</returns>
    internal static bool TryEncode(
        ImageFileFormat format,
        ReadOnlySpan<byte> pixels,
        ImageSize size,
        IBufferWriter<byte> destination,
        out string? reason,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(destination);
        cancellationToken.ThrowIfCancellationRequested();
        if (!OperatingSystem.IsAndroidVersionAtLeast(NativeMethods.MinimumApiLevel))
        {
            reason = NativeMethods.Unavailable;
            return false;
        }

        return AndroidImageEncoder.TryEncode(format, pixels, size, destination, out reason, cancellationToken);
    }

    /// <summary>Keeps the encoded buffer pinned for the lifetime of the system decoder.</summary>
    /// <param name="source">The encoded image bytes.</param>
    /// <param name="destination">The destination for a full decode.</param>
    /// <param name="decode">Whether to decode pixels after reading the header.</param>
    /// <param name="size">Receives the dimensions on success.</param>
    /// <param name="reason">Receives a description of any native failure.</param>
    /// <param name="cancellationToken">Cancels image processing.</param>
    /// <returns>Whether the native operation completed.</returns>
    private static bool TryRead(
        ReadOnlySpan<byte> source,
        Span<byte> destination,
        bool decode,
        out ImageSize size,
        out string? reason,
        CancellationToken cancellationToken)
    {
        size = default;
        cancellationToken.ThrowIfCancellationRequested();
        if (!OperatingSystem.IsAndroidVersionAtLeast(NativeMethods.MinimumApiLevel))
        {
            reason = NativeMethods.Unavailable;
            return false;
        }

        if (source.IsEmpty)
        {
            reason = "The encoded image is empty.";
            return false;
        }

        fixed (byte* encoded = source)
        {
            try
            {
                if (NativeMethods.Open(encoded, (nuint)source.Length, out var decoder) != NativeMethods.Success)
                {
                    reason = "Android could not open the encoded image.";
                    return false;
                }

                try
                {
                    return TryReadImage(decoder, destination, decode, out size, out reason, cancellationToken);
                }
                finally
                {
                    NativeMethods.Close(decoder);
                }
            }
            catch (Exception exception) when (exception is DllNotFoundException or EntryPointNotFoundException)
            {
                size = default;
                reason = NativeMethods.Unavailable;
                return false;
            }
        }
    }

    /// <summary>Validates the logical dimensions before optionally decoding.</summary>
    /// <param name="decoder">The live NDK image decoder.</param>
    /// <param name="destination">The destination when decoding.</param>
    /// <param name="decode">Whether to decode pixels.</param>
    /// <param name="size">Receives the dimensions on success.</param>
    /// <param name="reason">Receives a description of any failure.</param>
    /// <param name="cancellationToken">Cancels image processing.</param>
    /// <returns>Whether the requested operation succeeded.</returns>
    private static bool TryReadImage(
        nint decoder,
        Span<byte> destination,
        bool decode,
        out ImageSize size,
        out string? reason,
        CancellationToken cancellationToken)
    {
        size = default;
        var header = NativeMethods.GetHeader(decoder);
        var candidate = new ImageSize(NativeMethods.GetWidth(header), NativeMethods.GetHeight(header));
        const int MaximumPixels = int.MaxValue / AndroidBitmapInfo.PixelBytes;
        if (candidate.Width <= 0 || candidate.Height <= 0 || candidate.Width > MaximumPixels / candidate.Height)
        {
            reason = "The Android image dimensions do not fit in a packed RGBA buffer.";
            return false;
        }

        cancellationToken.ThrowIfCancellationRequested();
        if (decode && !TryDecodePixels(decoder, candidate, destination, out reason, cancellationToken))
        {
            return false;
        }

        size = candidate;
        reason = null;
        return true;
    }

    /// <summary>Configures <c>AImageDecoder_decodeImage</c> for straight RGBA and bounds writes to the first image.</summary>
    /// <param name="decoder">The live NDK image decoder.</param>
    /// <param name="size">Its checked dimensions.</param>
    /// <param name="destination">The caller's pixel buffer.</param>
    /// <param name="reason">Receives why Android could not complete the decode.</param>
    /// <param name="cancellationToken">Cancels before or after the indivisible NDK call.</param>
    /// <returns>Whether the complete first image was written.</returns>
    private static bool TryDecodePixels(
        nint decoder,
        ImageSize size,
        Span<byte> destination,
        out string? reason,
        CancellationToken cancellationToken)
    {
        var length = size.RedGreenBlueAlphaByteCount;
        ArgumentOutOfRangeException.ThrowIfLessThan(destination.Length, length, nameof(destination));
        if (NativeMethods.SetFormat(decoder, AndroidBitmapInfo.Rgba8888) != NativeMethods.Success
            || NativeMethods.SetStraightAlpha(decoder, required: true) != NativeMethods.Success)
        {
            reason = "Android cannot provide straight RGBA8 for this image.";
            return false;
        }

        var stride = size.Width * AndroidBitmapInfo.PixelBytes;
        cancellationToken.ThrowIfCancellationRequested();
        fixed (byte* decoded = destination)
        {
            var result = NativeMethods.Decode(decoder, decoded, (nuint)stride, (nuint)length);
            cancellationToken.ThrowIfCancellationRequested();
            if (result != NativeMethods.Success)
            {
                reason = "Android could not decode the complete image.";
                return false;
            }
        }

        reason = null;
        return true;
    }
}
