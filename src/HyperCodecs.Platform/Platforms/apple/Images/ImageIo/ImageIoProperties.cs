// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Runtime.InteropServices;
using HyperCodecs.Images;

namespace HyperCodecs.Platform.Images.ImageIo;

/// <summary>Reads stored pixel dimensions from Image I/O metadata.</summary>
internal static unsafe class ImageIoProperties
{
    /// <summary>The CFNumberType value for a signed 32-bit integer.</summary>
    private const int Signed32 = 3;

    /// <summary>Reads verified numeric width and height from the first frame's properties.</summary>
    /// <param name="source">The image source, still retaining its encoded bytes.</param>
    /// <param name="size">Receives the dimensions in pixels.</param>
    /// <returns>Whether the properties describe a usable raster.</returns>
    internal static bool TryGetSize(nint source, out ImageSize size)
    {
        size = default;
        using var properties = new ImageIoObject(NativeMethods.CoreGraphicsImageSourceCopyPropertiesAtIndex(source, 0, 0));
        if (properties.Handle == 0 || !NativeLibrary.TryLoad(NativeMethods.ImageIoFramework, out var framework))
        {
            return false;
        }

        try
        {
            return TryGetPositiveNumber(framework, properties.Handle, "kCGImagePropertyPixelWidth", out var width)
                && TryGetPositiveNumber(framework, properties.Handle, "kCGImagePropertyPixelHeight", out var height)
                && ImageIoPixels.TryGetSize((nuint)width, (nuint)height, out size);
        }
        finally
        {
            NativeLibrary.Free(framework);
        }
    }

    /// <summary>Reads a positive signed integer using a public Image I/O property constant.</summary>
    /// <param name="framework">A retained Image I/O framework handle.</param>
    /// <param name="dictionary">The frame properties dictionary.</param>
    /// <param name="export">The exported CFStringRef variable name.</param>
    /// <param name="value">Receives the positive dimension.</param>
    /// <returns>Whether the property is present, numeric and positive.</returns>
    private static bool TryGetPositiveNumber(nint framework, nint dictionary, string export, out int value)
    {
        value = 0;
        if (!NativeLibrary.TryGetExport(framework, export, out var address))
        {
            return false;
        }

        var number = NativeMethods.CoreFoundationDictionaryGetValue(dictionary, *(nint*)address);
        return number != 0 && NativeMethods.CoreFoundationGetTypeIdentifier(number) == NativeMethods.CoreFoundationNumberGetTypeIdentifier()
            && NativeMethods.CoreFoundationNumberGetValue(number, Signed32, out value) != 0 && value > 0;
    }
}
