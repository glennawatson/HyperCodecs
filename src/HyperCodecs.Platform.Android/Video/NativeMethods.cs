// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Runtime.InteropServices;

namespace HyperCodecs.Platform.Video.AndroidMedia;

/// <summary>Android NDK entry points exported by <c>libmediandk.so</c>.</summary>
internal static partial class NativeMethods
{
    /// <summary>System library supplied by Android.</summary>
    private const string Library = "libmediandk.so";

    /// <summary>Creates a media format.</summary>
    /// <returns>Owned format handle.</returns>
    [LibraryImport(Library, EntryPoint = "AMediaFormat_new")]
    [DefaultDllImportSearchPaths(DllImportSearchPath.SafeDirectories)]
    internal static partial nint NewFormat();

    /// <summary>Releases a media format.</summary>
    /// <param name="format">Media format.</param>
    /// <returns>Zero on success.</returns>
    [LibraryImport(Library, EntryPoint = "AMediaFormat_delete")]
    [DefaultDllImportSearchPaths(DllImportSearchPath.SafeDirectories)]
    internal static partial int DeleteFormat(nint format);

    /// <summary>Sets a UTF-8 format entry.</summary>
    /// <param name="format">Media format.</param>
    /// <param name="key">Null-terminated format key.</param>
    /// <param name="value">Format entry value.</param>
    [LibraryImport(Library, EntryPoint = "AMediaFormat_setString")]
    [DefaultDllImportSearchPaths(DllImportSearchPath.SafeDirectories)]
    internal static partial void SetString(nint format, ReadOnlySpan<byte> key, ReadOnlySpan<byte> value);

    /// <summary>Sets an integer format entry.</summary>
    /// <param name="format">Media format.</param>
    /// <param name="key">Null-terminated format key.</param>
    /// <param name="value">Format entry value.</param>
    [LibraryImport(Library, EntryPoint = "AMediaFormat_setInt32")]
    [DefaultDllImportSearchPaths(DllImportSearchPath.SafeDirectories)]
    internal static partial void SetInt(nint format, ReadOnlySpan<byte> key, int value);

    /// <summary>Reads an integer format entry.</summary>
    /// <param name="format">Media format.</param>
    /// <param name="key">Null-terminated format key.</param>
    /// <param name="value">Format entry value.</param>
    /// <returns>Nonzero if present.</returns>
    [LibraryImport(Library, EntryPoint = "AMediaFormat_getInt32")]
    [DefaultDllImportSearchPaths(DllImportSearchPath.SafeDirectories)]
    internal static partial byte GetInt(nint format, ReadOnlySpan<byte> key, out int value);

    /// <summary>Copies codec configuration bytes.</summary>
    /// <param name="format">Media format.</param>
    /// <param name="key">Null-terminated format key.</param>
    /// <param name="buffer">Pinned data.</param>
    /// <param name="size">Byte count.</param>
    [LibraryImport(Library, EntryPoint = "AMediaFormat_setBuffer")]
    [DefaultDllImportSearchPaths(DllImportSearchPath.SafeDirectories)]
    internal static partial void SetBuffer(nint format, ReadOnlySpan<byte> key, ReadOnlySpan<byte> buffer, nuint size);

    /// <summary>Selects the default decoder.</summary>
    /// <param name="mime">Null-terminated media type.</param>
    /// <returns>Owned decoder handle or zero.</returns>
    [LibraryImport(Library, EntryPoint = "AMediaCodec_createDecoderByType")]
    [DefaultDllImportSearchPaths(DllImportSearchPath.SafeDirectories)]
    internal static partial nint Create(ReadOnlySpan<byte> mime);

    /// <summary>Gets the selected component name.</summary>
    /// <param name="codec">Decoder handle.</param>
    /// <param name="name">Codec name.</param>
    /// <returns>Zero on success.</returns>
    [LibraryImport(Library, EntryPoint = "AMediaCodec_getName")]
    [DefaultDllImportSearchPaths(DllImportSearchPath.SafeDirectories)]
    internal static partial int GetName(nint codec, out nint name);

    /// <summary>Frees the component name.</summary>
    /// <param name="codec">Decoder handle.</param>
    /// <param name="name">Codec name.</param>
    [LibraryImport(Library, EntryPoint = "AMediaCodec_releaseName")]
    [DefaultDllImportSearchPaths(DllImportSearchPath.SafeDirectories)]
    internal static partial void ReleaseName(nint codec, nint name);

    /// <summary>Configures a decoder.</summary>
    /// <param name="codec">Decoder handle.</param>
    /// <param name="format">Media format.</param>
    /// <param name="window">Optional output surface.</param>
    /// <param name="crypto">Optional decryption session.</param>
    /// <param name="flags">Buffer flags.</param>
    /// <returns>Zero on success.</returns>
    [LibraryImport(Library, EntryPoint = "AMediaCodec_configure")]
    [DefaultDllImportSearchPaths(DllImportSearchPath.SafeDirectories)]
    internal static partial int Configure(nint codec, nint format, nint window, nint crypto, uint flags);

    /// <summary>Starts decoding.</summary>
    /// <param name="codec">Decoder handle.</param>
    /// <returns>Zero on success.</returns>
    [LibraryImport(Library, EntryPoint = "AMediaCodec_start")]
    [DefaultDllImportSearchPaths(DllImportSearchPath.SafeDirectories)]
    internal static partial int Start(nint codec);

    /// <summary>Stops decoding.</summary>
    /// <param name="codec">Decoder handle.</param>
    /// <returns>Zero on success.</returns>
    [LibraryImport(Library, EntryPoint = "AMediaCodec_stop")]
    [DefaultDllImportSearchPaths(DllImportSearchPath.SafeDirectories)]
    internal static partial int Stop(nint codec);

    /// <summary>Releases the decoder.</summary>
    /// <param name="codec">Decoder handle.</param>
    /// <returns>Zero on success.</returns>
    [LibraryImport(Library, EntryPoint = "AMediaCodec_delete")]
    [DefaultDllImportSearchPaths(DllImportSearchPath.SafeDirectories)]
    internal static partial int Delete(nint codec);

    /// <summary>Resets queued packets.</summary>
    /// <param name="codec">Decoder handle.</param>
    /// <returns>Zero on success.</returns>
    [LibraryImport(Library, EntryPoint = "AMediaCodec_flush")]
    [DefaultDllImportSearchPaths(DllImportSearchPath.SafeDirectories)]
    internal static partial int Flush(MediaCodecHandle codec);

    /// <summary>Waits for an input buffer.</summary>
    /// <param name="codec">Decoder handle.</param>
    /// <param name="timeout">Maximum wait in microseconds.</param>
    /// <returns>Buffer index or negative status.</returns>
    [LibraryImport(Library, EntryPoint = "AMediaCodec_dequeueInputBuffer")]
    [DefaultDllImportSearchPaths(DllImportSearchPath.SafeDirectories)]
    internal static partial nint DequeueInput(MediaCodecHandle codec, long timeout);

    /// <summary>Maps a writable buffer.</summary>
    /// <param name="codec">Decoder handle.</param>
    /// <param name="index">Buffer index.</param>
    /// <param name="size">Byte count.</param>
    /// <returns>Borrowed input bytes.</returns>
    [LibraryImport(Library, EntryPoint = "AMediaCodec_getInputBuffer")]
    [DefaultDllImportSearchPaths(DllImportSearchPath.SafeDirectories)]
    internal static partial nint Input(MediaCodecHandle codec, nuint index, out nuint size);

    /// <summary>Submits a packet.</summary>
    /// <param name="codec">Decoder handle.</param>
    /// <param name="index">Buffer index.</param>
    /// <param name="offset">Starting byte.</param>
    /// <param name="size">Byte count.</param>
    /// <param name="time">Presentation timestamp in microseconds.</param>
    /// <param name="flags">Buffer flags.</param>
    /// <returns>Zero on success.</returns>
    [LibraryImport(Library, EntryPoint = "AMediaCodec_queueInputBuffer")]
    [DefaultDllImportSearchPaths(DllImportSearchPath.SafeDirectories)]
    internal static partial int Queue(MediaCodecHandle codec, nuint index, nint offset, nuint size, ulong time, uint flags);

    /// <summary>Waits for a decoded picture.</summary>
    /// <param name="codec">Decoder handle.</param>
    /// <param name="info">Output buffer metadata.</param>
    /// <param name="timeout">Maximum wait in microseconds.</param>
    /// <returns>Buffer index or negative status.</returns>
    [LibraryImport(Library, EntryPoint = "AMediaCodec_dequeueOutputBuffer")]
    [DefaultDllImportSearchPaths(DllImportSearchPath.SafeDirectories)]
    internal static partial nint DequeueOutput(MediaCodecHandle codec, out CodecBufferInfo info, long timeout);

    /// <summary>Maps a decoded picture.</summary>
    /// <param name="codec">Decoder handle.</param>
    /// <param name="index">Buffer index.</param>
    /// <param name="size">Byte count.</param>
    /// <returns>Borrowed picture bytes.</returns>
    [LibraryImport(Library, EntryPoint = "AMediaCodec_getOutputBuffer")]
    [DefaultDllImportSearchPaths(DllImportSearchPath.SafeDirectories)]
    internal static partial nint Output(MediaCodecHandle codec, nuint index, out nuint size);

    /// <summary>Returns a picture to the codec.</summary>
    /// <param name="codec">Decoder handle.</param>
    /// <param name="index">Buffer index.</param>
    /// <param name="render">Whether to render to the surface.</param>
    /// <returns>Zero on success.</returns>
    [LibraryImport(Library, EntryPoint = "AMediaCodec_releaseOutputBuffer")]
    [DefaultDllImportSearchPaths(DllImportSearchPath.SafeDirectories)]
    internal static partial int Release(MediaCodecHandle codec, nuint index, byte render);

    /// <summary>Reads the current decoder format.</summary>
    /// <param name="codec">Decoder handle.</param>
    /// <returns>Owned format handle.</returns>
    [LibraryImport(Library, EntryPoint = "AMediaCodec_getOutputFormat")]
    [DefaultDllImportSearchPaths(DllImportSearchPath.SafeDirectories)]
    internal static partial nint OutputFormat(MediaCodecHandle codec);
}
