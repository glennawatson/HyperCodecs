// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Runtime.InteropServices;

namespace HyperCodecs.Platform.Images;

/// <summary>The packed RGBA8 layout described by Android's <c>AndroidBitmapInfo</c> ABI.</summary>
/// <param name="Width">The width in pixels.</param>
/// <param name="Height">The height in pixels.</param>
/// <param name="Stride">The row stride in bytes.</param>
/// <param name="Format">The Android NDK bitmap pixel format.</param>
/// <param name="Flags">The Android NDK bitmap alpha flags.</param>
[StructLayout(LayoutKind.Sequential)]
internal readonly record struct AndroidBitmapInfo(uint Width, uint Height, uint Stride, int Format, uint Flags)
{
    /// <summary>The number of bytes in a packed RGBA8 pixel.</summary>
    internal const int PixelBytes = sizeof(uint);

    /// <summary>The <c>ANDROID_BITMAP_FORMAT_RGBA_8888</c> value.</summary>
    internal const int Rgba8888 = 1;

    /// <summary>The <c>ANDROID_BITMAP_FLAGS_ALPHA_UNPREMUL</c> value.</summary>
    internal const uint AlphaUnpremultiplied = 2;
}
