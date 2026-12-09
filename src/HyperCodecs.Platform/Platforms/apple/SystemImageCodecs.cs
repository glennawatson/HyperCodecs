// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers;
using HyperCodecs.Images;
using HyperCodecs.Platform.Images.ImageIo;

namespace HyperCodecs.Platform;

/// <summary>Uses Apple Image I/O when it can honor the packed RGBA contract.</summary>
internal static class SystemImageCodecs
{
    /// <summary>The failure reported when the system frameworks cannot be loaded.</summary>
    private const string Unavailable = "Apple Image I/O is unavailable.";

    /// <summary>Reads the stored dimensions of the first frame without applying orientation metadata.</summary>
    /// <param name="source">The entire encoded file.</param>
    /// <param name="size">Receives the dimensions in pixels.</param>
    /// <param name="reason">Receives why the native operation failed.</param>
    /// <param name="cancellationToken">Cancels the operation before entering Image I/O.</param>
    /// <returns>Whether Image I/O found usable dimensions.</returns>
    internal static bool TryGetSize(ReadOnlySpan<byte> source, out ImageSize size, out string? reason, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (IsApple())
        {
            try
            {
                return ImageIoRead.TryGetSize(source, out size, out reason, cancellationToken);
            }
            catch (Exception exception) when (exception is DllNotFoundException or EntryPointNotFoundException)
            {
                // The caller can use the managed decoder.
            }
        }

        size = default;
        reason = Unavailable;
        return false;
    }

    /// <summary>Decodes the first frame into top-down straight RGBA8.</summary>
    /// <param name="source">The encoded file.</param>
    /// <param name="destination">The output buffer, separate from the input.</param>
    /// <param name="size">Receives the stored dimensions.</param>
    /// <param name="reason">Receives why Image I/O could not decode the image.</param>
    /// <param name="cancellationToken">Cancels before or after a native operation.</param>
    /// <returns>Whether the destination contains a complete image.</returns>
    /// <exception cref="ArgumentException">The output buffer overlaps the encoded file.</exception>
    internal static bool TryDecode(ReadOnlySpan<byte> source, Span<byte> destination, out ImageSize size, out string? reason, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (source.Overlaps(destination))
        {
            throw new ArgumentException("The output buffer overlaps the encoded image.", nameof(destination));
        }

        if (IsApple())
        {
            try
            {
                return ImageIoRead.TryDecode(source, destination, out size, out reason, cancellationToken);
            }
            catch (Exception exception) when (exception is DllNotFoundException or EntryPointNotFoundException)
            {
                // The caller can use the managed decoder.
            }
        }

        size = default;
        reason = Unavailable;
        return false;
    }

    /// <summary>Appends a completed image from an available native encoder.</summary>
    /// <param name="format">The output file format.</param>
    /// <param name="pixels">The top-down straight RGBA8 pixel buffer.</param>
    /// <param name="size">The pixel dimensions.</param>
    /// <param name="destination">The writer to receive the file.</param>
    /// <param name="reason">Receives why the native encoder could not write the file.</param>
    /// <param name="cancellationToken">Cancels before writing to the caller's buffer.</param>
    /// <returns>Whether a complete file was appended.</returns>
    internal static bool TryEncode(ImageFileFormat format, ReadOnlySpan<byte> pixels, ImageSize size, IBufferWriter<byte> destination, out string? reason, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        ArgumentNullException.ThrowIfNull(destination);
        ArgumentOutOfRangeException.ThrowIfNotEqual(pixels.Length, size.RedGreenBlueAlphaByteCount, nameof(pixels));
        if (IsApple())
        {
            try
            {
                return ImageIoWrite.TryEncode(format, pixels, size, destination, out reason, cancellationToken);
            }
            catch (Exception exception) when (exception is DllNotFoundException or EntryPointNotFoundException)
            {
                // The caller can use a managed encoder without discarding output.
            }
        }

        reason = Unavailable;
        return false;
    }

    /// <summary>Recognizes the Apple systems targeted by this assembly.</summary>
    /// <returns>Whether native imports may be called.</returns>
    private static bool IsApple() =>
        OperatingSystem.IsMacOS() || OperatingSystem.IsIOS() || OperatingSystem.IsTvOS() || OperatingSystem.IsMacCatalyst();
}
