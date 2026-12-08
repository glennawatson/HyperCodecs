// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Runtime.InteropServices;
using System.Runtime.Intrinsics;

namespace HyperCodecs.Platform.Imaging.Windows;

/// <summary>Converts packed straight RGBA scanline bands to the Windows encoders' native byte order.</summary>
internal static class WicPixelRows
{
    /// <summary>The source and destination slot for blue or red when swapping channels.</summary>
    private const int OtherColor = 2;

    /// <summary>The straight alpha byte within a four-byte pixel.</summary>
    private const int Alpha = sizeof(uint) - 1;

    /// <summary>Gets the shuffle that selects BGR and discards alpha.</summary>
    private static ReadOnlySpan<byte> BlueGreenRedLanes =>
        [0x02, 0x01, 0x00, 0x06, 0x05, 0x04, 0x0A, 0x09, 0x08, 0x0E, 0x0D, 0x0C, 0xFF, 0xFF, 0xFF, 0xFF];

    /// <summary>Gets the shuffle that selects BGRA and preserves straight alpha.</summary>
    private static ReadOnlySpan<byte> BlueGreenRedAlphaLanes =>
        [0x02, 0x01, 0x00, 0x03, 0x06, 0x05, 0x04, 0x07, 0x0A, 0x09, 0x08, 0x0B, 0x0E, 0x0D, 0x0C, 0x0F];

    /// <summary>Changes channel order, retaining the opacity byte only for BGRA.</summary>
    /// <param name="source">Complete packed RGBA pixels.</param>
    /// <param name="destination">Enough space for the corresponding native pixels, separate from the source.</param>
    /// <param name="bytesPerPixel">The requested native pixel width, three for BGR or four for BGRA.</param>
    internal static void Copy(ReadOnlySpan<byte> source, Span<byte> destination, int bytesPerPixel)
    {
        var keepAlpha = bytesPerPixel == sizeof(uint);
        if (Vector128.IsHardwareAccelerated)
        {
            var vectorLength = Vector128<byte>.Count;
            var written = (vectorLength / sizeof(uint)) * bytesPerPixel;
            var mask = Vector128.Create(keepAlpha ? BlueGreenRedAlphaLanes : BlueGreenRedLanes);
            while (source.Length >= vectorLength && destination.Length >= vectorLength)
            {
                var value = Vector128.LoadUnsafe(ref MemoryMarshal.GetReference(source));
                Vector128.Shuffle(value, mask).StoreUnsafe(ref MemoryMarshal.GetReference(destination));

                // BGR's four surplus store bytes fit in the destination and the next step overwrites them.
                source = source[vectorLength..];
                destination = destination[written..];
            }
        }

        while (!source.IsEmpty)
        {
            destination[0] = source[OtherColor];
            destination[1] = source[1];
            destination[OtherColor] = source[0];
            if (keepAlpha)
            {
                destination[Alpha] = source[Alpha];
            }

            source = source[sizeof(uint)..];
            destination = destination[bytesPerPixel..];
        }
    }
}
