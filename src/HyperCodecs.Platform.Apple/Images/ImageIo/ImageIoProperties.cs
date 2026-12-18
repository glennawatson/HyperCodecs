// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using HyperCodecs.Images;

namespace HyperCodecs.Platform.Images.ImageIo;

/// <summary>Reads stored pixel dimensions from Image I/O metadata.</summary>
internal static class ImageIoProperties
{
    /// <summary>The CFNumberType value for a signed 32-bit integer.</summary>
    private const int Signed32 = 3;

    /// <summary>Reads verified numeric width and height from the first frame's properties.</summary>
    /// <param name="source">The image source, still retaining its encoded bytes, or zero.</param>
    /// <param name="size">Receives the dimensions in pixels.</param>
    /// <returns>Whether the properties describe a usable raster.</returns>
    internal static bool TryGetSize(nint source, out ImageSize size)
    {
        size = default;
        using var properties = new ImageIoObject(source == 0 ? 0 : NativeMethods.CoreGraphicsImageSourceCopyPropertiesAtIndex(source, 0, 0));
        if (properties.Handle == 0)
        {
            return false;
        }

        var width = ReadPositive(NativeMethods.CoreFoundationDictionaryGetValue(properties.Handle, AppleSymbols.Value(NativeMethods.ImageIoFramework, "kCGImagePropertyPixelWidth")));
        var height = ReadPositive(NativeMethods.CoreFoundationDictionaryGetValue(properties.Handle, AppleSymbols.Value(NativeMethods.ImageIoFramework, "kCGImagePropertyPixelHeight")));

        // A missing dimension is zero, which no size accepts.
        return ImageIoPixels.TryGetSize((nuint)width, (nuint)height, out size);
    }

    /// <summary>Reads a positive signed integer from a property value.</summary>
    /// <param name="number">The value, or zero when the property is absent.</param>
    /// <returns>The integer, or zero when the value is absent, not a number, too big or not positive.</returns>
    internal static int ReadPositive(nint number)
    {
        var value = 0;
        var exact = number != 0
            && NativeMethods.CoreFoundationGetTypeIdentifier(number) == NativeMethods.CoreFoundationNumberGetTypeIdentifier()
            && NativeMethods.CoreFoundationNumberGetValue(number, Signed32, out value) != 0;
        return exact ? Math.Max(0, value) : 0;
    }
}
