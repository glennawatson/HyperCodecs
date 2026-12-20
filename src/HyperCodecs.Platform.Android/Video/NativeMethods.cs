// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;

namespace HyperCodecs.Platform.Video.AndroidMedia;

/// <summary>Android NDK entry points exported by <c>libmediandk.so</c>.</summary>
internal sealed partial class NativeMethods : IMediaCodec
{
    /// <summary>System library supplied by Android.</summary>
    private const string Library = "libmediandk.so";

    /// <inheritdoc/>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static bool Supports(int version) => OperatingSystem.IsAndroidVersionAtLeast(version);

    /// <inheritdoc/>
    [LibraryImport(Library, EntryPoint = "AMediaFormat_new")]
    [DefaultDllImportSearchPaths(DllImportSearchPath.SafeDirectories)]
    public static partial nint NewFormat();

    /// <inheritdoc/>
    [LibraryImport(Library, EntryPoint = "AMediaFormat_delete")]
    [DefaultDllImportSearchPaths(DllImportSearchPath.SafeDirectories)]
    public static partial int DeleteFormat(nint format);

    /// <inheritdoc/>
    [LibraryImport(Library, EntryPoint = "AMediaFormat_setString")]
    [DefaultDllImportSearchPaths(DllImportSearchPath.SafeDirectories)]
    public static partial void SetString(nint format, ReadOnlySpan<byte> key, ReadOnlySpan<byte> value);

    /// <inheritdoc/>
    [LibraryImport(Library, EntryPoint = "AMediaFormat_setInt32")]
    [DefaultDllImportSearchPaths(DllImportSearchPath.SafeDirectories)]
    public static partial void SetInt(nint format, ReadOnlySpan<byte> key, int value);

    /// <inheritdoc/>
    [LibraryImport(Library, EntryPoint = "AMediaFormat_getInt32")]
    [DefaultDllImportSearchPaths(DllImportSearchPath.SafeDirectories)]
    public static partial byte GetInt(nint format, ReadOnlySpan<byte> key, out int value);

    /// <inheritdoc/>
    [LibraryImport(Library, EntryPoint = "AMediaFormat_setBuffer")]
    [DefaultDllImportSearchPaths(DllImportSearchPath.SafeDirectories)]
    public static partial void SetBuffer(nint format, ReadOnlySpan<byte> key, ReadOnlySpan<byte> buffer, nuint size);

    /// <inheritdoc/>
    [LibraryImport(Library, EntryPoint = "AMediaCodec_createDecoderByType")]
    [DefaultDllImportSearchPaths(DllImportSearchPath.SafeDirectories)]
    public static partial nint Create(ReadOnlySpan<byte> mime);

    /// <inheritdoc/>
    [LibraryImport(Library, EntryPoint = "AMediaCodec_getName")]
    [DefaultDllImportSearchPaths(DllImportSearchPath.SafeDirectories)]
    public static partial int GetName(nint codec, out nint name);

    /// <inheritdoc/>
    [LibraryImport(Library, EntryPoint = "AMediaCodec_releaseName")]
    [DefaultDllImportSearchPaths(DllImportSearchPath.SafeDirectories)]
    public static partial void ReleaseName(nint codec, nint name);

    /// <inheritdoc/>
    [LibraryImport(Library, EntryPoint = "AMediaCodec_configure")]
    [DefaultDllImportSearchPaths(DllImportSearchPath.SafeDirectories)]
    public static partial int Configure(nint codec, nint format, nint window, nint crypto, uint flags);

    /// <inheritdoc/>
    [LibraryImport(Library, EntryPoint = "AMediaCodec_start")]
    [DefaultDllImportSearchPaths(DllImportSearchPath.SafeDirectories)]
    public static partial int Start(nint codec);

    /// <inheritdoc/>
    [LibraryImport(Library, EntryPoint = "AMediaCodec_stop")]
    [DefaultDllImportSearchPaths(DllImportSearchPath.SafeDirectories)]
    public static partial int Stop(nint codec);

    /// <inheritdoc/>
    [LibraryImport(Library, EntryPoint = "AMediaCodec_delete")]
    [DefaultDllImportSearchPaths(DllImportSearchPath.SafeDirectories)]
    public static partial int Delete(nint codec);

    /// <inheritdoc/>
    [LibraryImport(Library, EntryPoint = "AMediaCodec_flush")]
    [DefaultDllImportSearchPaths(DllImportSearchPath.SafeDirectories)]
    public static partial int Flush(SafeHandle codec);

    /// <inheritdoc/>
    [LibraryImport(Library, EntryPoint = "AMediaCodec_dequeueInputBuffer")]
    [DefaultDllImportSearchPaths(DllImportSearchPath.SafeDirectories)]
    public static partial nint DequeueInput(SafeHandle codec, long timeout);

    /// <inheritdoc/>
    [LibraryImport(Library, EntryPoint = "AMediaCodec_getInputBuffer")]
    [DefaultDllImportSearchPaths(DllImportSearchPath.SafeDirectories)]
    public static partial nint Input(SafeHandle codec, nuint index, out nuint size);

    /// <inheritdoc/>
    [LibraryImport(Library, EntryPoint = "AMediaCodec_queueInputBuffer")]
    [DefaultDllImportSearchPaths(DllImportSearchPath.SafeDirectories)]
    public static partial int Queue(SafeHandle codec, nuint index, nint offset, nuint size, ulong time, uint flags);

    /// <inheritdoc/>
    [LibraryImport(Library, EntryPoint = "AMediaCodec_dequeueOutputBuffer")]
    [DefaultDllImportSearchPaths(DllImportSearchPath.SafeDirectories)]
    public static partial nint DequeueOutput(SafeHandle codec, out CodecBufferInfo info, long timeout);

    /// <inheritdoc/>
    [LibraryImport(Library, EntryPoint = "AMediaCodec_getOutputBuffer")]
    [DefaultDllImportSearchPaths(DllImportSearchPath.SafeDirectories)]
    public static partial nint Output(SafeHandle codec, nuint index, out nuint size);

    /// <inheritdoc/>
    [LibraryImport(Library, EntryPoint = "AMediaCodec_releaseOutputBuffer")]
    [DefaultDllImportSearchPaths(DllImportSearchPath.SafeDirectories)]
    public static partial int Release(SafeHandle codec, nuint index, byte render);

    /// <inheritdoc/>
    [LibraryImport(Library, EntryPoint = "AMediaCodec_getOutputFormat")]
    [DefaultDllImportSearchPaths(DllImportSearchPath.SafeDirectories)]
    public static partial nint OutputFormat(SafeHandle codec);
}
