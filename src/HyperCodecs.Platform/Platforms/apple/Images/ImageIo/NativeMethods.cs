// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Runtime.InteropServices;
using CoreFoundation = HyperCodecs.Platform.Video.VideoToolbox.NativeMethods;

namespace HyperCodecs.Platform.Images.ImageIo;

/// <summary>Imports the Apple framework APIs used for image files and bitmap storage.</summary>
internal static unsafe partial class NativeMethods
{
    /// <summary>The system Image I/O framework.</summary>
    internal const string ImageIoFramework = "/System/Library/Frameworks/ImageIO.framework/ImageIO";

    /// <summary>The system Core Graphics framework.</summary>
    internal const string CoreGraphics = "/System/Library/Frameworks/CoreGraphics.framework/CoreGraphics";

    /// <summary>Creates a direct-access provider over memory owned by the caller.</summary>
    /// <param name="info">The opaque callback context.</param>
    /// <param name="data">The start of the data.</param>
    /// <param name="size">The data size in bytes.</param>
    /// <param name="release">Notifies the caller when the provider is released.</param>
    /// <returns>An owned provider, or zero.</returns>
    [LibraryImport(CoreGraphics)]
    [DefaultDllImportSearchPaths(DllImportSearchPath.SafeDirectories)]
    internal static partial nint CGDataProviderCreateWithData(void* info, void* data, nuint size, delegate* unmanaged<void*, void*, nuint, void> release);

    /// <summary>Opens a file from a data provider.</summary>
    /// <param name="provider">The encoded file's data provider.</param>
    /// <param name="options">The source options, or zero.</param>
    /// <returns>An owned image source, or zero.</returns>
    [LibraryImport(ImageIoFramework)]
    [DefaultDllImportSearchPaths(DllImportSearchPath.SafeDirectories)]
    internal static partial nint CGImageSourceCreateWithDataProvider(nint provider, nint options);

    /// <summary>Copies the properties of one frame without asking Image I/O to render it.</summary>
    /// <param name="source">The image source.</param>
    /// <param name="index">The frame's zero-based index.</param>
    /// <param name="options">The property options, or zero.</param>
    /// <returns>An owned properties dictionary, or zero.</returns>
    [LibraryImport(ImageIoFramework)]
    [DefaultDllImportSearchPaths(DllImportSearchPath.SafeDirectories)]
    internal static partial nint CGImageSourceCopyPropertiesAtIndex(nint source, nuint index, nint options);

    /// <summary>Creates a Core Graphics image for the selected frame.</summary>
    /// <param name="source">The image source.</param>
    /// <param name="index">The frame's zero-based index.</param>
    /// <param name="options">The decode options, or zero.</param>
    /// <returns>An owned image, or zero.</returns>
    [LibraryImport(ImageIoFramework)]
    [DefaultDllImportSearchPaths(DllImportSearchPath.SafeDirectories)]
    internal static partial nint CGImageSourceCreateImageAtIndex(nint source, nuint index, nint options);

    /// <summary>Gets the status of the encoded frame.</summary>
    /// <param name="source">The image source.</param>
    /// <param name="index">The frame's zero-based index.</param>
    /// <returns>A CGImageSourceStatus value.</returns>
    [LibraryImport(ImageIoFramework)]
    [DefaultDllImportSearchPaths(DllImportSearchPath.SafeDirectories)]
    internal static partial int CGImageSourceGetStatusAtIndex(nint source, nuint index);

    /// <summary>Reads the stored image width.</summary>
    /// <param name="image">The image to examine.</param>
    /// <returns>The width in pixels.</returns>
    [LibraryImport(CoreGraphics)]
    [DefaultDllImportSearchPaths(DllImportSearchPath.SafeDirectories)]
    internal static partial nuint CGImageGetWidth(nint image);

    /// <summary>Reads the stored image height.</summary>
    /// <param name="image">The image to examine.</param>
    /// <returns>The height in pixels.</returns>
    [LibraryImport(CoreGraphics)]
    [DefaultDllImportSearchPaths(DllImportSearchPath.SafeDirectories)]
    internal static partial nuint CGImageGetHeight(nint image);

    /// <summary>Reads the bitmap component flags.</summary>
    /// <param name="image">The image to examine.</param>
    /// <returns>The alpha, sample and byte-order flags.</returns>
    [LibraryImport(CoreGraphics)]
    [DefaultDllImportSearchPaths(DllImportSearchPath.SafeDirectories)]
    internal static partial uint CGImageGetBitmapInfo(nint image);

    /// <summary>Reads the bit width of each component.</summary>
    /// <param name="image">The image to examine.</param>
    /// <returns>The component size in bits.</returns>
    [LibraryImport(CoreGraphics)]
    [DefaultDllImportSearchPaths(DllImportSearchPath.SafeDirectories)]
    internal static partial nuint CGImageGetBitsPerComponent(nint image);

    /// <summary>Reads the total pixel size.</summary>
    /// <param name="image">The image to examine.</param>
    /// <returns>The number of bits per pixel.</returns>
    [LibraryImport(CoreGraphics)]
    [DefaultDllImportSearchPaths(DllImportSearchPath.SafeDirectories)]
    internal static partial nuint CGImageGetBitsPerPixel(nint image);

    /// <summary>Reads the bitmap row stride.</summary>
    /// <param name="image">The image to examine.</param>
    /// <returns>The number of bytes per row, including padding.</returns>
    [LibraryImport(CoreGraphics)]
    [DefaultDllImportSearchPaths(DllImportSearchPath.SafeDirectories)]
    internal static partial nuint CGImageGetBytesPerRow(nint image);

    /// <summary>Obtains the bitmap's associated provider.</summary>
    /// <param name="image">The image to examine.</param>
    /// <returns>A borrowed provider, or zero.</returns>
    [LibraryImport(CoreGraphics)]
    [DefaultDllImportSearchPaths(DllImportSearchPath.SafeDirectories)]
    internal static partial nint CGImageGetDataProvider(nint image);

    /// <summary>Obtains the source bitmap's color space.</summary>
    /// <param name="image">The image to examine.</param>
    /// <returns>The borrowed color space, or zero.</returns>
    [LibraryImport(CoreGraphics)]
    [DefaultDllImportSearchPaths(DllImportSearchPath.SafeDirectories)]
    internal static partial nint CGImageGetColorSpace(nint image);

    /// <summary>Reads the model of a color space.</summary>
    /// <param name="colorSpace">The image's color space.</param>
    /// <returns>The color space model.</returns>
    [LibraryImport(CoreGraphics)]
    [DefaultDllImportSearchPaths(DllImportSearchPath.SafeDirectories)]
    internal static partial int CGColorSpaceGetModel(nint colorSpace);

    /// <summary>Copies a provider's underlying bitmap bytes.</summary>
    /// <param name="provider">The provider to read.</param>
    /// <returns>An owned data object, or zero.</returns>
    [LibraryImport(CoreGraphics)]
    [DefaultDllImportSearchPaths(DllImportSearchPath.SafeDirectories)]
    internal static partial nint CGDataProviderCopyData(nint provider);

    /// <summary>Creates a color space from a system color-space name.</summary>
    /// <param name="name">The exported Core Graphics name.</param>
    /// <returns>An owned color space, or zero.</returns>
    [LibraryImport(CoreGraphics)]
    [DefaultDllImportSearchPaths(DllImportSearchPath.SafeDirectories)]
    internal static partial nint CGColorSpaceCreateWithName(nint name);

    /// <summary>Creates a bitmap context that writes directly to supplied storage.</summary>
    /// <param name="data">The start of the writable buffer.</param>
    /// <param name="width">The width of the bitmap.</param>
    /// <param name="height">The height of the bitmap.</param>
    /// <param name="bitsPerComponent">The bits per component.</param>
    /// <param name="bytesPerRow">The row stride.</param>
    /// <param name="colorSpace">The output color space.</param>
    /// <param name="bitmapInfo">The pixel layout flags.</param>
    /// <returns>An owned context, or zero.</returns>
    [LibraryImport(CoreGraphics)]
    [DefaultDllImportSearchPaths(DllImportSearchPath.SafeDirectories)]
    internal static partial nint CGBitmapContextCreate(void* data, nuint width, nuint height, nuint bitsPerComponent, nuint bytesPerRow, nint colorSpace, uint bitmapInfo);

    /// <summary>Selects how each source pixel combines with the destination.</summary>
    /// <param name="context">The destination context.</param>
    /// <param name="mode">The Core Graphics blend mode.</param>
    [LibraryImport(CoreGraphics)]
    [DefaultDllImportSearchPaths(DllImportSearchPath.SafeDirectories)]
    internal static partial void CGContextSetBlendMode(nint context, int mode);

    /// <summary>Draws a bitmap into the supplied destination rectangle.</summary>
    /// <param name="context">The bitmap context.</param>
    /// <param name="rectangle">The draw rectangle.</param>
    /// <param name="image">The image to draw.</param>
    [LibraryImport(CoreGraphics)]
    [DefaultDllImportSearchPaths(DllImportSearchPath.SafeDirectories)]
    internal static partial void CGContextDrawImage(nint context, ImageIoGeometry rectangle, nint image);

    /// <summary>Creates an image backed by the caller's packed RGBA8 rows.</summary>
    /// <param name="width">The width in pixels.</param>
    /// <param name="height">The height in pixels.</param>
    /// <param name="bitsPerComponent">The number of bits per channel.</param>
    /// <param name="bitsPerPixel">The total number of bits per pixel.</param>
    /// <param name="bytesPerRow">The number of bytes per row.</param>
    /// <param name="colorSpace">The input color space.</param>
    /// <param name="bitmapInfo">The layout and alpha flags.</param>
    /// <param name="provider">The source pixel provider.</param>
    /// <param name="decode">The component decode ranges, or zero for defaults.</param>
    /// <param name="interpolate">The native C boolean indicating whether drawing may interpolate samples.</param>
    /// <param name="intent">The color rendering intent.</param>
    /// <returns>An owned image, or zero.</returns>
    [LibraryImport(CoreGraphics)]
    [DefaultDllImportSearchPaths(DllImportSearchPath.SafeDirectories)]
    internal static partial nint CGImageCreate(nuint width, nuint height, nuint bitsPerComponent, nuint bitsPerPixel, nuint bytesPerRow, nint colorSpace, uint bitmapInfo, nint provider, nint decode, byte interpolate, int intent);

    /// <summary>Creates an encoder that writes to a mutable Core Foundation data object.</summary>
    /// <param name="data">The mutable output data.</param>
    /// <param name="type">The output container's UTI.</param>
    /// <param name="count">The number of images to write.</param>
    /// <param name="options">The destination options, or zero.</param>
    /// <returns>An owned destination, or zero.</returns>
    [LibraryImport(ImageIoFramework)]
    [DefaultDllImportSearchPaths(DllImportSearchPath.SafeDirectories)]
    internal static partial nint CGImageDestinationCreateWithData(nint data, nint type, nuint count, nint options);

    /// <summary>Adds one image to the output file.</summary>
    /// <param name="destination">The encoder destination.</param>
    /// <param name="image">The image to encode.</param>
    /// <param name="properties">Per-image options, or zero.</param>
    [LibraryImport(ImageIoFramework)]
    [DefaultDllImportSearchPaths(DllImportSearchPath.SafeDirectories)]
    internal static partial void CGImageDestinationAddImage(nint destination, nint image, nint properties);

    /// <summary>Finalizes the file in the output data object.</summary>
    /// <param name="destination">The encoder destination.</param>
    /// <returns>A nonzero native C boolean on success.</returns>
    [LibraryImport(ImageIoFramework)]
    [DefaultDllImportSearchPaths(DllImportSearchPath.SafeDirectories)]
    internal static partial byte CGImageDestinationFinalize(nint destination);

    /// <summary>Creates an empty mutable data object.</summary>
    /// <param name="allocator">The allocator, or zero for the default.</param>
    /// <param name="capacity">Zero for dynamically growing storage.</param>
    /// <returns>An owned data object, or zero.</returns>
    [LibraryImport(CoreFoundation.CoreFoundation)]
    [DefaultDllImportSearchPaths(DllImportSearchPath.SafeDirectories)]
    internal static partial nint CFDataCreateMutable(nint allocator, nint capacity);

    /// <summary>Reads the logical byte count of a data object.</summary>
    /// <param name="data">The data object.</param>
    /// <returns>The number of bytes.</returns>
    [LibraryImport(CoreFoundation.CoreFoundation)]
    [DefaultDllImportSearchPaths(DllImportSearchPath.SafeDirectories)]
    internal static partial nint CFDataGetLength(nint data);

    /// <summary>Gets a read-only pointer valid while the data object is retained and unchanged.</summary>
    /// <param name="data">The data object.</param>
    /// <returns>The start of the bytes.</returns>
    [LibraryImport(CoreFoundation.CoreFoundation)]
    [DefaultDllImportSearchPaths(DllImportSearchPath.SafeDirectories)]
    internal static partial byte* CFDataGetBytePtr(nint data);

    /// <summary>Creates a string from a null-terminated byte sequence.</summary>
    /// <param name="allocator">The allocator, or zero for the default.</param>
    /// <param name="characters">The null-terminated encoded bytes.</param>
    /// <param name="encoding">The Core Foundation encoding identifier.</param>
    /// <returns>An owned string, or zero.</returns>
    [LibraryImport(CoreFoundation.CoreFoundation)]
    [DefaultDllImportSearchPaths(DllImportSearchPath.SafeDirectories)]
    internal static partial nint CFStringCreateWithCString(nint allocator, byte* characters, uint encoding);

    /// <summary>Looks up a borrowed value by its dictionary key.</summary>
    /// <param name="dictionary">The properties dictionary.</param>
    /// <param name="key">The property key.</param>
    /// <returns>The value, or zero when absent.</returns>
    [LibraryImport(CoreFoundation.CoreFoundation)]
    [DefaultDllImportSearchPaths(DllImportSearchPath.SafeDirectories)]
    internal static partial nint CFDictionaryGetValue(nint dictionary, nint key);

    /// <summary>Gets the runtime type identifier of a Core Foundation object.</summary>
    /// <param name="value">The object to examine.</param>
    /// <returns>The native runtime type identifier.</returns>
    [LibraryImport(CoreFoundation.CoreFoundation)]
    [DefaultDllImportSearchPaths(DllImportSearchPath.SafeDirectories)]
    internal static partial nuint CFGetTypeID(nint value);

    /// <summary>Gets the type identifier for numeric Core Foundation values.</summary>
    /// <returns>The number type identifier.</returns>
    [LibraryImport(CoreFoundation.CoreFoundation)]
    [DefaultDllImportSearchPaths(DllImportSearchPath.SafeDirectories)]
    internal static partial nuint CFNumberGetTypeID();

    /// <summary>Converts a CFNumber to a signed 32-bit integer.</summary>
    /// <param name="number">The numerical property.</param>
    /// <param name="type">The Core Foundation conversion type.</param>
    /// <param name="value">Receives the converted integer.</param>
    /// <returns>A nonzero Core Foundation Boolean if conversion was exact.</returns>
    [LibraryImport(CoreFoundation.CoreFoundation)]
    [DefaultDllImportSearchPaths(DllImportSearchPath.SafeDirectories)]
    internal static partial byte CFNumberGetValue(nint number, int type, out int value);
}
