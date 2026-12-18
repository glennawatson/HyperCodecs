// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using HyperCodecs.Images.Png;

namespace HyperCodecs.Images.WindowsIcons;

/// <summary>Reads the PNG or DIB payload of a Windows icon or cursor frame.</summary>
internal static class WindowsIconImage
{
    /// <summary>Checks the dimensions encoded in the frame payload against its directory entry.</summary>
    /// <param name="payload">The frame's PNG or DIB bytes.</param>
    /// <param name="directorySize">The visible dimensions recorded in the directory.</param>
    /// <param name="cancellationToken">Cancels parsing.</param>
    /// <returns>The validated visible dimensions.</returns>
    /// <exception cref="InvalidDataException">The PNG dimensions do not match the directory.</exception>
    internal static ImageSize GetSize(ReadOnlySpan<byte> payload, ImageSize directorySize, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (!PngImage.Matches(payload))
        {
            return WindowsIconBitmap.GetSize(payload, directorySize, cancellationToken);
        }

        var size = PngImage.GetSize(payload, cancellationToken);
        return size == directorySize ? size : throw new InvalidDataException("The PNG dimensions differ from the Windows image directory.");
    }

    /// <summary>Decodes a frame into packed, top-down, straight-alpha RGBA8 pixels.</summary>
    /// <param name="payload">The frame's PNG or DIB bytes.</param>
    /// <param name="directorySize">The visible dimensions recorded in the directory.</param>
    /// <param name="destination">The caller-owned RGBA8 buffer.</param>
    /// <param name="cancellationToken">Cancels decoding.</param>
    /// <returns>The decoded dimensions.</returns>
    internal static ImageSize Decode(ReadOnlyMemory<byte> payload, ImageSize directorySize, Span<byte> destination, CancellationToken cancellationToken)
    {
        if (!PngImage.Matches(payload.Span))
        {
            return WindowsIconBitmap.Decode(payload.Span, directorySize, destination, cancellationToken);
        }

        _ = GetSize(payload.Span, directorySize, cancellationToken);
        return PngImage.Decode(payload, destination, cancellationToken);
    }
}
