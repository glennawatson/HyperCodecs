// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers;
using System.Runtime.CompilerServices;
using HyperCodecs.Images;
using HyperCodecs.Platform.Imaging.Windows;

namespace HyperCodecs.Platform;

/// <summary>Uses only the Windows codecs built into Windows Imaging Component.</summary>
internal static class SystemImageCodecs
{
    /// <summary>Reason returned when COM is unavailable on this host.</summary>
    private const string Unavailable = "Windows Imaging Component requires Windows.";

    /// <summary>Reads the dimensions of the first physical frame without copying its pixels.</summary>
    /// <param name="source">The encoded image.</param>
    /// <param name="size">The first frame size on success.</param>
    /// <param name="reason">The platform or codec failure, if any.</param>
    /// <param name="cancellationToken">Cancels between native calls.</param>
    /// <returns>Whether the first frame size is available.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static bool TryGetSize(ReadOnlySpan<byte> source, out ImageSize size, out string? reason, CancellationToken cancellationToken) =>
        TryRead(source, default, false, out size, out reason, cancellationToken);

    /// <summary>Decodes the first physical frame to packed, top-down, straight RGBA bytes.</summary>
    /// <param name="source">The encoded image.</param>
    /// <param name="destination">The validated disjoint pixel buffer.</param>
    /// <param name="size">The copied frame dimensions on success.</param>
    /// <param name="reason">The platform or codec failure, if any.</param>
    /// <param name="cancellationToken">Cancels between native calls.</param>
    /// <returns>Whether the frame was copied.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static bool TryDecode(ReadOnlySpan<byte> source, Span<byte> destination, out ImageSize size, out string? reason, CancellationToken cancellationToken) =>
        TryRead(source, destination, true, out size, out reason, cancellationToken);

    /// <summary>Encodes PNG, TIFF, or JPEG through a Microsoft WIC encoder before advancing the writer.</summary>
    /// <param name="format">The output file format. JPEG discards alpha.</param>
    /// <param name="pixels">The validated packed, top-down, straight RGBA bytes.</param>
    /// <param name="size">The pixel dimensions.</param>
    /// <param name="destination">The writer that receives the finished image.</param>
    /// <param name="reason">The platform or codec failure, if any.</param>
    /// <param name="cancellationToken">Cancels between native calls and before advancing the writer.</param>
    /// <returns>Whether the complete encoded file was written.</returns>
    internal static bool TryEncode(ImageFileFormat format, ReadOnlySpan<byte> pixels, ImageSize size, IBufferWriter<byte> destination, out string? reason, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (!OperatingSystem.IsWindows())
        {
            reason = Unavailable;
            return false;
        }

        if (!WicFormats.TryGetEncoder(format, out var encoding))
        {
            reason = "The Windows image backend does not write this format.";
            return false;
        }

        var uninitialize = WicCom.Enter();
        try
        {
            return WicEncoder.TryWrite(encoding, pixels, size, destination, out reason, cancellationToken);
        }
        finally
        {
            WicCom.Leave(uninitialize);
        }
    }

    /// <summary>Runs an image read within the calling thread's COM apartment.</summary>
    /// <param name="source">The encoded image.</param>
    /// <param name="destination">The destination when pixel copying is requested.</param>
    /// <param name="copyPixels">Whether to copy the frame pixels.</param>
    /// <param name="size">The first frame size on success.</param>
    /// <param name="reason">The platform or decoder failure, if any.</param>
    /// <param name="cancellationToken">Cancels between native calls.</param>
    /// <returns>Whether the requested read succeeded.</returns>
    private static bool TryRead(ReadOnlySpan<byte> source, Span<byte> destination, bool copyPixels, out ImageSize size, out string? reason, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        size = default;
        if (!OperatingSystem.IsWindows())
        {
            reason = Unavailable;
            return false;
        }

        if (!WicFormats.TryGetDecoder(source, out var decoder))
        {
            reason = "The image has no recognized signature for a built-in Windows decoder.";
            return false;
        }

        var uninitialize = WicCom.Enter();
        try
        {
            return WicDecoder.TryRead(decoder, source, destination, copyPixels, out size, out reason, cancellationToken);
        }
        finally
        {
            WicCom.Leave(uninitialize);
        }
    }
}
