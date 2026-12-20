// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Runtime.InteropServices;

namespace HyperCodecs.Platform.Video.AndroidMedia;

/// <summary>Android video operations used during a session.</summary>
internal interface IMediaCodec
{
    /// <summary>Checks whether the operating system supports the requested Android API.</summary>
    /// <param name="version">Minimum API level.</param>
    /// <returns>Whether the API is supported.</returns>
    static abstract bool Supports(int version);

    /// <summary>Creates a media format.</summary>
    /// <returns>Owned format handle.</returns>
    static abstract nint NewFormat();

    /// <summary>Releases a media format.</summary>
    /// <param name="format">Media format.</param>
    /// <returns>Zero on success.</returns>
    static abstract int DeleteFormat(nint format);

    /// <summary>Sets a UTF-8 format entry.</summary>
    /// <param name="format">Media format.</param>
    /// <param name="key">Null-terminated format key.</param>
    /// <param name="value">Format entry value.</param>
    static abstract void SetString(nint format, ReadOnlySpan<byte> key, ReadOnlySpan<byte> value);

    /// <summary>Sets an integer format entry.</summary>
    /// <param name="format">Media format.</param>
    /// <param name="key">Null-terminated format key.</param>
    /// <param name="value">Format entry value.</param>
    static abstract void SetInt(nint format, ReadOnlySpan<byte> key, int value);

    /// <summary>Reads an integer format entry.</summary>
    /// <param name="format">Media format.</param>
    /// <param name="key">Null-terminated format key.</param>
    /// <param name="value">Format entry value.</param>
    /// <returns>Nonzero if present.</returns>
    static abstract byte GetInt(nint format, ReadOnlySpan<byte> key, out int value);

    /// <summary>Copies codec configuration bytes.</summary>
    /// <param name="format">Media format.</param>
    /// <param name="key">Null-terminated format key.</param>
    /// <param name="buffer">Pinned data.</param>
    /// <param name="size">Byte count.</param>
    static abstract void SetBuffer(nint format, ReadOnlySpan<byte> key, ReadOnlySpan<byte> buffer, nuint size);

    /// <summary>Selects the default decoder.</summary>
    /// <param name="mime">Null-terminated media type.</param>
    /// <returns>Owned decoder handle or zero.</returns>
    static abstract nint Create(ReadOnlySpan<byte> mime);

    /// <summary>Gets the selected component name.</summary>
    /// <param name="codec">Decoder handle.</param>
    /// <param name="name">Codec name.</param>
    /// <returns>Zero on success.</returns>
    static abstract int GetName(nint codec, out nint name);

    /// <summary>Frees the component name.</summary>
    /// <param name="codec">Decoder handle.</param>
    /// <param name="name">Codec name.</param>
    static abstract void ReleaseName(nint codec, nint name);

    /// <summary>Configures a decoder.</summary>
    /// <param name="codec">Decoder handle.</param>
    /// <param name="format">Media format.</param>
    /// <param name="window">Optional output surface.</param>
    /// <param name="crypto">Optional decryption session.</param>
    /// <param name="flags">Buffer flags.</param>
    /// <returns>Zero on success.</returns>
    static abstract int Configure(nint codec, nint format, nint window, nint crypto, uint flags);

    /// <summary>Starts decoding.</summary>
    /// <param name="codec">Decoder handle.</param>
    /// <returns>Zero on success.</returns>
    static abstract int Start(nint codec);

    /// <summary>Stops decoding.</summary>
    /// <param name="codec">Decoder handle.</param>
    /// <returns>Zero on success.</returns>
    static abstract int Stop(nint codec);

    /// <summary>Releases the decoder.</summary>
    /// <param name="codec">Decoder handle.</param>
    /// <returns>Zero on success.</returns>
    static abstract int Delete(nint codec);

    /// <summary>Resets queued packets.</summary>
    /// <param name="codec">Decoder handle.</param>
    /// <returns>Zero on success.</returns>
    static abstract int Flush(SafeHandle codec);

    /// <summary>Waits for an input buffer.</summary>
    /// <param name="codec">Decoder handle.</param>
    /// <param name="timeout">Maximum wait in microseconds.</param>
    /// <returns>Buffer index or negative status.</returns>
    static abstract nint DequeueInput(SafeHandle codec, long timeout);

    /// <summary>Maps a writable buffer.</summary>
    /// <param name="codec">Decoder handle.</param>
    /// <param name="index">Buffer index.</param>
    /// <param name="size">Byte count.</param>
    /// <returns>Borrowed input bytes.</returns>
    static abstract nint Input(SafeHandle codec, nuint index, out nuint size);

    /// <summary>Submits a packet.</summary>
    /// <param name="codec">Decoder handle.</param>
    /// <param name="index">Buffer index.</param>
    /// <param name="offset">Starting byte.</param>
    /// <param name="size">Byte count.</param>
    /// <param name="time">Presentation timestamp in microseconds.</param>
    /// <param name="flags">Buffer flags.</param>
    /// <returns>Zero on success.</returns>
    static abstract int Queue(SafeHandle codec, nuint index, nint offset, nuint size, ulong time, uint flags);

    /// <summary>Waits for a decoded picture.</summary>
    /// <param name="codec">Decoder handle.</param>
    /// <param name="info">Output buffer metadata.</param>
    /// <param name="timeout">Maximum wait in microseconds.</param>
    /// <returns>Buffer index or negative status.</returns>
    static abstract nint DequeueOutput(SafeHandle codec, out CodecBufferInfo info, long timeout);

    /// <summary>Maps a decoded picture.</summary>
    /// <param name="codec">Decoder handle.</param>
    /// <param name="index">Buffer index.</param>
    /// <param name="size">Byte count.</param>
    /// <returns>Borrowed picture bytes.</returns>
    static abstract nint Output(SafeHandle codec, nuint index, out nuint size);

    /// <summary>Returns a picture to the codec.</summary>
    /// <param name="codec">Decoder handle.</param>
    /// <param name="index">Buffer index.</param>
    /// <param name="render">Whether to render to the surface.</param>
    /// <returns>Zero on success.</returns>
    static abstract int Release(SafeHandle codec, nuint index, byte render);

    /// <summary>Reads the current decoder format.</summary>
    /// <param name="codec">Decoder handle.</param>
    /// <returns>Owned format handle.</returns>
    static abstract nint OutputFormat(SafeHandle codec);
}
