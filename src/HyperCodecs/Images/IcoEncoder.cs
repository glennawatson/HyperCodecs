// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers;
using System.Runtime.CompilerServices;
using HyperCodecs.Images.WindowsIcons;

namespace HyperCodecs.Images;

/// <summary>Writes a single 32-bit image as a Windows ICO file.</summary>
internal static class IcoEncoder
{
    /// <summary>Appends an icon with straight alpha plus a legacy opacity mask.</summary>
    /// <param name="pixels">The packed top-down RGBA8 pixels. Fully transparent pixels are written as transparent black.</param>
    /// <param name="size">The image dimensions, each from 1 to 256 pixels.</param>
    /// <param name="destination">The writer that receives the encoded icon.</param>
    /// <param name="cancellationToken">Cancels between scanlines. The writer may contain partial output.</param>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static void Encode(ReadOnlySpan<byte> pixels, ImageSize size, IBufferWriter<byte> destination, CancellationToken cancellationToken) =>
        WindowsIconWriter.Encode(pixels, size, destination, new(WindowsIconDirectory.IconType, 1, WindowsIconBitmapHeader.BlueGreenRedAlphaDepth), cancellationToken);
}
