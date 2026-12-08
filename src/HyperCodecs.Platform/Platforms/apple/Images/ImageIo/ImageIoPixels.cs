// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Runtime.InteropServices;
using HyperCodecs.Images;

namespace HyperCodecs.Platform.Images.ImageIo;

/// <summary>Defines Core Graphics bitmap flags and validates native geometry before exposing a span.</summary>
internal static unsafe class ImageIoPixels
{
    /// <summary>The bit count of one eight-bit component.</summary>
    internal const int ComponentBits = 8;

    /// <summary>The byte count of a packed pixel.</summary>
    internal const int BytesPerPixel = sizeof(uint);

    /// <summary>The bit count of a packed pixel.</summary>
    internal const int BitsPerPixel = BytesPerPixel * ComponentBits;

    /// <summary>The RGB model from CGColorSpace.h.</summary>
    internal const int RedGreenBlueModel = 1;

    /// <summary>The byte order for bytes in R, G, B, A order.</summary>
    internal const uint ByteOrderBig = 0x4000;

    /// <summary>The Core Graphics alpha flags stored in the bitmap information word.</summary>
    internal const uint AlphaMask = 0x1F;

    /// <summary>The byte order flags stored in the bitmap information word.</summary>
    internal const uint ByteOrderMask = 0x7000;

    /// <summary>The flag for floating-point components rather than unsigned integers.</summary>
    internal const uint FloatComponents = 0x100;

    /// <summary>The alpha mode for R, G, B, premultiplied A.</summary>
    internal const uint PremultipliedLast = 1;

    /// <summary>The alpha mode for straight R, G, B, A.</summary>
    internal const uint StraightLast = 3;

    /// <summary>The alpha mode with no stored alpha component.</summary>
    internal const uint NoAlpha = 0;

    /// <summary>The alpha mode for R, G, B, padding.</summary>
    internal const uint SkipLast = 5;

    /// <summary>The alpha mode for padding, R, G, B.</summary>
    internal const uint SkipFirst = 6;

    /// <summary>Rejects dimensions that cannot be addressed in one RGBA8 span.</summary>
    /// <param name="width">The native width in pixels.</param>
    /// <param name="height">The native height in pixels.</param>
    /// <param name="size">Receives the validated dimensions.</param>
    /// <returns>Whether both dimensions and the total output length fit.</returns>
    internal static bool TryGetSize(nuint width, nuint height, out ImageSize size)
    {
        size = default;
        if (width == 0 || height == 0 || width > (nuint)(int.MaxValue / BytesPerPixel) / height)
        {
            return false;
        }

        size = new((int)width, (int)height);
        return true;
    }

    /// <summary>Wraps pinned source bytes without transferring their ownership.</summary>
    /// <param name="data">The pinned first byte.</param>
    /// <param name="length">The byte count.</param>
    /// <returns>An owned data provider that must be released before the pointer is unpinned.</returns>
    internal static ImageIoObject WrapPinned(void* data, int length) =>
        new(NativeMethods.CoreGraphicsDataProviderCreateWithData(null, data, (nuint)length, &ReleasePinned));

    /// <summary>Creates an sRGB color space for the public pixel contract.</summary>
    /// <returns>An owned color space, or zero.</returns>
    internal static ImageIoObject CreateSrgb()
    {
        if (!NativeLibrary.TryLoad(NativeMethods.CoreGraphics, out var framework))
        {
            return default;
        }

        try
        {
            return NativeLibrary.TryGetExport(framework, "kCGColorSpaceSRGB", out var symbol)
                ? new(NativeMethods.CoreGraphicsColorSpaceCreateWithName(*(nint*)symbol))
                : default;
        }
        finally
        {
            NativeLibrary.Free(framework);
        }
    }

    /// <summary>Supplies the release callback for bytes whose lifetime is managed by a fixed statement.</summary>
    /// <param name="info">Unused callback context.</param>
    /// <param name="data">The borrowed data pointer.</param>
    /// <param name="length">The borrowed byte count.</param>
    [UnmanagedCallersOnly]
    private static void ReleasePinned(void* info, void* data, nuint length)
    {
        // The provider has finished with the bytes. The fixed statement owns the pin.
    }
}
