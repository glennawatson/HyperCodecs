// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Diagnostics;
using System.Runtime.InteropServices;
using HyperCodecs.Platform.Video.AndroidMedia;

namespace HyperCodecs.Tests;

/// <summary>Simulates the Android video calls for deterministic failure and lifecycle tests.</summary>
[DebuggerDisplay("MediaCodec: {Width}x{Height}, queued = {Queued}")]
internal sealed class SimulatedMediaCodec : IMediaCodec
{
    /// <summary>Size of the square output picture.</summary>
    internal const int Side = 2;

    /// <summary>One planar picture and space for its input packet.</summary>
    private const int Capacity = 6;

    /// <summary>Storage shared between alternating input and output leases.</summary>
    private GCHandle _buffer;

    /// <summary>Gets or sets the configured width.</summary>
    private int Width { get; set; }

    /// <summary>Gets or sets the configured height.</summary>
    private int Height { get; set; }

    /// <summary>Gets or sets a value indicating whether a packet awaits delivery.</summary>
    private bool Queued { get; set; }

    /// <summary>Gets or sets a value indicating whether a format notification is pending.</summary>
    private bool Changed { get; set; }

    /// <summary>Gets or sets the output metadata for the pending packet.</summary>
    private CodecBufferInfo Picture { get; set; }

    /// <inheritdoc/>
    public static bool Supports(int version) => true;

    /// <inheritdoc/>
    public static nint NewFormat() => GCHandle.ToIntPtr(GCHandle.Alloc(new SimulatedMediaCodec()));

    /// <inheritdoc/>
    public static int DeleteFormat(nint format)
    {
        GCHandle.FromIntPtr(format).Free();
        return 0;
    }

    /// <inheritdoc/>
    public static void SetString(nint format, ReadOnlySpan<byte> key, ReadOnlySpan<byte> value)
    {
        if (!key.SequenceEqual("mime"u8) || !value.StartsWith("video/"u8))
        {
            throw new InvalidDataException("Expected the video MIME type.");
        }
    }

    /// <inheritdoc/>
    public static void SetInt(nint format, ReadOnlySpan<byte> key, int value)
    {
        if (key.SequenceEqual("width"u8))
        {
            State(format).Width = value;
        }
        else if (key.SequenceEqual("height"u8))
        {
            State(format).Height = value;
        }
        else
        {
            ArgumentOutOfRangeException.ThrowIfNotEqual(value, CopyMediaPicture.Planar);
        }
    }

    /// <inheritdoc/>
    public static byte GetInt(nint format, ReadOnlySpan<byte> key, out int value)
    {
        value = key.SequenceEqual("color-format"u8) ? CopyMediaPicture.Planar : 0;
        if (key.SequenceEqual("width"u8) || key.SequenceEqual("height"u8))
        {
            value = Side;
        }

        return value == 0 ? (byte)0 : (byte)1;
    }

    /// <inheritdoc/>
    public static void SetBuffer(nint format, ReadOnlySpan<byte> key, ReadOnlySpan<byte> buffer, nuint size)
    {
        if (!key.SequenceEqual("csd-0"u8) || buffer.IsEmpty || (nuint)buffer.Length != size)
        {
            throw new InvalidDataException("Expected decoder parameter sets.");
        }
    }

    /// <inheritdoc/>
    public static nint Create(ReadOnlySpan<byte> mime) => mime.SequenceEqual("video/avc"u8) ? NewFormat() : 0;

    /// <inheritdoc/>
    public static int GetName(nint codec, out nint name)
    {
        name = Marshal.StringToCoTaskMemUTF8("c2.vendor.avc.decoder");
        return 0;
    }

    /// <inheritdoc/>
    public static void ReleaseName(nint codec, nint name) => Marshal.FreeCoTaskMem(name);

    /// <inheritdoc/>
    public static int Configure(nint codec, nint format, nint window, nint crypto, uint flags) =>
        State(format) is { Width: Side, Height: Side } ? 0 : -1;

    /// <inheritdoc/>
    public static int Start(nint codec)
    {
        var state = State(codec);
        state._buffer = GCHandle.Alloc(new byte[Capacity], GCHandleType.Pinned);
        state.Changed = true;
        return 0;
    }

    /// <inheritdoc/>
    public static int Stop(nint codec)
    {
        State(codec)._buffer.Free();
        return 0;
    }

    /// <inheritdoc/>
    public static int Delete(nint codec) => DeleteFormat(codec);

    /// <inheritdoc/>
    public static int Flush(SafeHandle codec)
    {
        AndroidSession.Get<SimulatedMediaCodec>(codec).Queued = false;
        return 0;
    }

    /// <inheritdoc/>
    public static nint DequeueInput(SafeHandle codec, long timeout) => AndroidSession.Get<SimulatedMediaCodec>(codec).Queued ? -1 : 0;

    /// <inheritdoc/>
    public static nint Input(SafeHandle codec, nuint index, out nuint size)
    {
        size = Capacity;
        return AndroidSession.Get<SimulatedMediaCodec>(codec)._buffer.AddrOfPinnedObject();
    }

    /// <inheritdoc/>
    public static int Queue(SafeHandle codec, nuint index, nint offset, nuint size, ulong time, uint flags)
    {
        var state = AndroidSession.Get<SimulatedMediaCodec>(codec);
        var bytes = (byte[])state._buffer.Target!;
        if (size != 0 && !bytes.AsSpan().StartsWith((ReadOnlySpan<byte>)[0, 0, 0, 1]))
        {
            return -1;
        }

        "abcdUV"u8.CopyTo(bytes);
        state.Queued = true;
        state.Picture = new(0, size == 0 ? 0 : Capacity, (long)time, flags);
        return 0;
    }

    /// <inheritdoc/>
    public static nint DequeueOutput(SafeHandle codec, out CodecBufferInfo info, long timeout)
    {
        const int FormatChanged = -2;
        var state = AndroidSession.Get<SimulatedMediaCodec>(codec);
        info = state.Picture;
        if (state.Changed)
        {
            state.Changed = false;
            return FormatChanged;
        }

        return state.Queued ? 0 : -1;
    }

    /// <inheritdoc/>
    public static nint Output(SafeHandle codec, nuint index, out nuint size) => Input(codec, index, out size);

    /// <inheritdoc/>
    public static int Release(SafeHandle codec, nuint index, byte render) => Flush(codec);

    /// <inheritdoc/>
    public static nint OutputFormat(SafeHandle codec) => NewFormat();

    /// <summary>Resolves one codec or format without sharing state between tests.</summary>
    /// <param name="handle">Codec or format identifier.</param>
    /// <returns>Session state.</returns>
    private static SimulatedMediaCodec State(nint handle) => (SimulatedMediaCodec)GCHandle.FromIntPtr(handle).Target!;
}
