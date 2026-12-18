// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Runtime.InteropServices;

namespace HyperCodecs.Platform.Images;

/// <summary>Imports public Android NDK imaging entry points from API level 30.</summary>
internal static unsafe partial class NativeMethods
{
    /// <summary>The minimum runtime Android API level exposing the imaging entry points.</summary>
    internal const int MinimumApiLevel = 30;

    /// <summary>The Android result code for success.</summary>
    internal const int Success = 0;

    /// <summary>The reason for an unavailable system imaging backend.</summary>
    internal const string Unavailable = "Android system imaging requires API level 30 and libjnigraphics.";

    /// <summary>The system NDK library exporting bitmap and image decoder APIs.</summary>
    private const string GraphicsLibrary = "libjnigraphics.so";

    /// <summary>Opens an encoded buffer without copying it.</summary>
    /// <param name="source">The encoded buffer, pinned until the decoder is deleted.</param>
    /// <param name="length">The encoded length in bytes.</param>
    /// <param name="decoder">Receives the decoder on success.</param>
    /// <returns>The Android result code.</returns>
    [LibraryImport(GraphicsLibrary, EntryPoint = "AImageDecoder_createFromBuffer")]
    [DefaultDllImportSearchPaths(DllImportSearchPath.SafeDirectories)]
    internal static partial int Open(byte* source, nuint length, out nint decoder);

    /// <summary>Releases the decoder before its encoded buffer is unpinned.</summary>
    /// <param name="decoder">Owned decoder handle.</param>
    [LibraryImport(GraphicsLibrary, EntryPoint = "AImageDecoder_delete")]
    [DefaultDllImportSearchPaths(DllImportSearchPath.SafeDirectories)]
    internal static partial void Close(nint decoder);

    /// <summary>Obtains the decoder-owned header info.</summary>
    /// <param name="decoder">Open decoder handle.</param>
    /// <returns>A pointer valid until the decoder is deleted.</returns>
    [LibraryImport(GraphicsLibrary, EntryPoint = "AImageDecoder_getHeaderInfo")]
    [DefaultDllImportSearchPaths(DllImportSearchPath.SafeDirectories)]
    internal static partial nint GetHeader(nint decoder);

    /// <summary>Reads the logical width used for native decoding.</summary>
    /// <param name="header">Decoder-owned header info.</param>
    /// <returns>The width in pixels.</returns>
    [LibraryImport(GraphicsLibrary, EntryPoint = "AImageDecoderHeaderInfo_getWidth")]
    [DefaultDllImportSearchPaths(DllImportSearchPath.SafeDirectories)]
    internal static partial int GetWidth(nint header);

    /// <summary>Reads the logical height used for native decoding.</summary>
    /// <param name="header">Decoder-owned header info.</param>
    /// <returns>The height in pixels.</returns>
    [LibraryImport(GraphicsLibrary, EntryPoint = "AImageDecoderHeaderInfo_getHeight")]
    [DefaultDllImportSearchPaths(DllImportSearchPath.SafeDirectories)]
    internal static partial int GetHeight(nint header);

    /// <summary>Requests a packed output format.</summary>
    /// <param name="decoder">Open decoder handle.</param>
    /// <param name="format">The NDK bitmap format code.</param>
    /// <returns>The Android result code.</returns>
    [LibraryImport(GraphicsLibrary, EntryPoint = "AImageDecoder_setAndroidBitmapFormat")]
    [DefaultDllImportSearchPaths(DllImportSearchPath.SafeDirectories)]
    internal static partial int SetFormat(nint decoder, int format);

    /// <summary>Sets whether decoded colour channels must be independent of alpha.</summary>
    /// <param name="decoder">Open decoder handle.</param>
    /// <param name="required">Whether the decoder must emit straight alpha.</param>
    /// <returns>The Android result code.</returns>
    [LibraryImport(GraphicsLibrary, EntryPoint = "AImageDecoder_setUnpremultipliedRequired")]
    [DefaultDllImportSearchPaths(DllImportSearchPath.SafeDirectories)]
    internal static partial int SetStraightAlpha(nint decoder, [MarshalAs(UnmanagedType.U1)] bool required);

    /// <summary>Decodes the first frame into caller-supplied pixels.</summary>
    /// <param name="decoder">Open decoder handle.</param>
    /// <param name="destination">The pinned writable destination.</param>
    /// <param name="stride">The packed row stride in bytes.</param>
    /// <param name="length">The writable length in bytes.</param>
    /// <returns>The Android result code, including partial decode errors.</returns>
    [LibraryImport(GraphicsLibrary, EntryPoint = "AImageDecoder_decodeImage")]
    [DefaultDllImportSearchPaths(DllImportSearchPath.SafeDirectories)]
    internal static partial int Decode(nint decoder, byte* destination, nuint stride, nuint length);

    /// <summary>Compresses packed bitmap data with the system encoder.</summary>
    /// <param name="info">ABI layout for width, height, stride, pixel format and alpha.</param>
    /// <param name="dataSpace">The NDK colour space tag for the input.</param>
    /// <param name="pixels">The pinned input pixels.</param>
    /// <param name="format">The NDK compression format.</param>
    /// <param name="quality">The quality hint from 0 to 100.</param>
    /// <param name="context">Per-call state passed to the write callback.</param>
    /// <param name="write">Receives encoded data before the call returns.</param>
    /// <returns>The Android result code.</returns>
    [LibraryImport(GraphicsLibrary, EntryPoint = "AndroidBitmap_compress")]
    [DefaultDllImportSearchPaths(DllImportSearchPath.SafeDirectories)]
    internal static partial int Compress(
        in AndroidBitmapInfo info,
        int dataSpace,
        byte* pixels,
        int format,
        int quality,
        void* context,
        delegate* unmanaged[Cdecl]<void*, byte*, nuint, byte> write);
}
