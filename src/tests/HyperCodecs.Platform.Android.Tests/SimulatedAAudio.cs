// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Diagnostics;
using System.Runtime.InteropServices;
using HyperCodecs.Platform.Audio.AndroidMedia;

namespace HyperCodecs.Tests;

/// <summary>Simulates the Android audio calls for deterministic failure and lifecycle tests.</summary>
[DebuggerDisplay("AAudio: {Rate} Hz, {Channels} channels, {Frames} frames")]
internal sealed class SimulatedAAudio : IAAudio
{
    /// <summary>Gets or sets the requested channel count.</summary>
    private int Channels { get; set; }

    /// <summary>Gets or sets the requested rate.</summary>
    private int Rate { get; set; }

    /// <summary>Gets or sets the stream capacity.</summary>
    private int Capacity { get; set; }

    /// <summary>Gets or sets the frame count accepted by partial writes.</summary>
    private int Frames { get; set; }

    /// <inheritdoc/>
    public static bool Supports(int version) => true;

    /// <inheritdoc/>
    public static int Create(out nint builder)
    {
        builder = GCHandle.ToIntPtr(GCHandle.Alloc(new SimulatedAAudio()));
        return 0;
    }

    /// <inheritdoc/>
    public static int Delete(nint builder)
    {
        GCHandle.FromIntPtr(builder).Free();
        return 0;
    }

    /// <inheritdoc/>
    public static void SetFormat(nint builder, int encoding)
    {
        const int FloatPcm = 2;
        ArgumentOutOfRangeException.ThrowIfNotEqual(encoding, FloatPcm);
    }

    /// <inheritdoc/>
    public static void SetRate(nint builder, int rate) => State(builder).Rate = rate;

    /// <inheritdoc/>
    public static void SetChannels(nint builder, int channels) => State(builder).Channels = channels;

    /// <inheritdoc/>
    public static void SetCapacity(nint builder, int frames) => State(builder).Capacity = frames;

    /// <inheritdoc/>
    public static int Open(nint builder, out nint stream)
    {
        var state = State(builder);
        stream = state.Capacity > 0 ? GCHandle.ToIntPtr(GCHandle.Alloc(state)) : 0;
        return stream == 0 ? -1 : 0;
    }

    /// <inheritdoc/>
    public static int Start(nint stream)
    {
        const int MinimumRate = 8_000;
        return State(stream).Rate < MinimumRate ? -1 : 0;
    }

    /// <inheritdoc/>
    public static int Close(nint stream) => Delete(stream);

    /// <inheritdoc/>
    public static int Write(SafeHandle stream, ReadOnlySpan<float> buffer, int frames, long nanoseconds)
    {
        var state = AndroidSession.Get<SimulatedAAudio>(stream);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(frames * state.Channels, buffer.Length);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(nanoseconds);
        if (!float.IsFinite(buffer[0]))
        {
            return -1;
        }

        // Force the caller to advance by one complete frame before retrying.
        state.Frames++;
        return 1;
    }

    /// <inheritdoc/>
    public static long ReadFrames(SafeHandle stream) => 0;

    /// <inheritdoc/>
    public static long WrittenFrames(SafeHandle stream) => AndroidSession.Get<SimulatedAAudio>(stream).Frames;

    /// <summary>Resolves the state owned by one builder or stream.</summary>
    /// <param name="handle">Builder or stream identifier.</param>
    /// <returns>The stream state.</returns>
    private static SimulatedAAudio State(nint handle) => (SimulatedAAudio)GCHandle.FromIntPtr(handle).Target!;
}
