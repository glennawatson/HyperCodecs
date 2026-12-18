// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers;
using HyperCodecs.Images.WindowsIcons;

namespace HyperCodecs.Images;

/// <summary>Writes a Windows cursor file with one 32-bit bitmap frame.</summary>
public static class CursorEncoder
{
    /// <summary>Appends a cursor with the given hotspot. Fully transparent pixels are stored as transparent black for legacy readers.</summary>
    /// <param name="pixels">The exact packed, top-down RGBA8 pixels with straight alpha.</param>
    /// <param name="frame">The dimensions, each from 1 through 256 pixels, and a hotspot within the image.</param>
    /// <param name="destination">The writer that receives the cursor file.</param>
    /// <param name="cancellationToken">Cancels encoding. The writer may contain partial output.</param>
    /// <exception cref="ArgumentNullException">The destination is null.</exception>
    /// <exception cref="ArgumentOutOfRangeException">The dimensions, pixel count, or hotspot are out of range.</exception>
    public static void Encode(ReadOnlySpan<byte> pixels, CursorFrame frame, IBufferWriter<byte> destination, CancellationToken cancellationToken)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(frame.HotspotX, nameof(frame));
        ArgumentOutOfRangeException.ThrowIfNegative(frame.HotspotY, nameof(frame));
        ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(frame.HotspotX, frame.Size.Width, nameof(frame));
        ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(frame.HotspotY, frame.Size.Height, nameof(frame));
        WindowsIconWriter.Encode(
            pixels,
            frame.Size,
            destination,
            new(WindowsIconDirectory.CursorType, (ushort)frame.HotspotX, (ushort)frame.HotspotY),
            cancellationToken);
    }
}
