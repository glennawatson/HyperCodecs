// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;

namespace HyperCodecs.Platform.Audio.Linux;

/// <summary>Source generated entry points of PulseAudio's simple API (libpulse-simple, LGPL, loaded at run time), which PipeWire also provides.</summary>
internal static unsafe partial class NativeMethods
{
    /// <summary>The native library file name.</summary>
    internal const string Library = "libpulse-simple.so.0";

    /// <summary>Determines whether libpulse-simple can be loaded.</summary>
    /// <returns><see langword="true"/> when found.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static bool LibraryLoads() => LibraryLoads(Library);

    /// <summary>Determines whether a native library can be loaded.</summary>
    /// <param name="name">The name of the library.</param>
    /// <returns><see langword="true"/> when found.</returns>
    internal static bool LibraryLoads(string name)
    {
        if (!NativeLibrary.TryLoad(name, out var handle))
        {
            return false;
        }

        NativeLibrary.Free(handle);
        return true;
    }

    /// <summary>Native <c>pa_simple_new</c>.</summary>
    /// <param name="server">The server, or null for the default.</param>
    /// <param name="name">The UTF-8 application name.</param>
    /// <param name="direction">1 for playback.</param>
    /// <param name="device">The device, or null for the default.</param>
    /// <param name="streamName">The UTF-8 stream description.</param>
    /// <param name="specification">The sample format.</param>
    /// <param name="channelMap">The channel map, or null.</param>
    /// <param name="attributes">The buffer attributes, or null for defaults.</param>
    /// <param name="error">Receives the error code.</param>
    /// <returns>The stream.</returns>
    [LibraryImport(Library, EntryPoint = "pa_simple_new")]
    [DefaultDllImportSearchPaths(DllImportSearchPath.SafeDirectories)]
    internal static partial PulseStreamHandle PulseAudioSimpleNew(
        byte* server,
        byte* name,
        int direction,
        byte* device,
        byte* streamName,
        PulseSampleSpecification* specification,
        void* channelMap,
        PulseBufferAttributes* attributes,
        out int error);

    /// <summary>Native <c>pa_simple_write</c>.</summary>
    /// <param name="stream">The stream.</param>
    /// <param name="data">The samples.</param>
    /// <param name="bytes">The byte count.</param>
    /// <param name="error">Receives the error code.</param>
    /// <returns>0 on success.</returns>
    [LibraryImport(Library, EntryPoint = "pa_simple_write")]
    [DefaultDllImportSearchPaths(DllImportSearchPath.SafeDirectories)]
    internal static partial int PulseAudioSimpleWrite(PulseStreamHandle stream, void* data, nuint bytes, out int error);

    /// <summary>Native <c>pa_simple_get_latency</c>.</summary>
    /// <param name="stream">The stream.</param>
    /// <param name="error">Receives the error code.</param>
    /// <returns>The microseconds of audio still to play.</returns>
    [LibraryImport(Library, EntryPoint = "pa_simple_get_latency")]
    [DefaultDllImportSearchPaths(DllImportSearchPath.SafeDirectories)]
    internal static partial ulong PulseAudioSimpleGetLatency(PulseStreamHandle stream, out int error);

    /// <summary>Native <c>pa_simple_flush</c>.</summary>
    /// <param name="stream">The stream.</param>
    /// <param name="error">Receives the error code.</param>
    /// <returns>0 on success.</returns>
    [LibraryImport(Library, EntryPoint = "pa_simple_flush")]
    [DefaultDllImportSearchPaths(DllImportSearchPath.SafeDirectories)]
    internal static partial int PulseAudioSimpleFlush(PulseStreamHandle stream, out int error);

    /// <summary>Native <c>pa_simple_free</c>.</summary>
    /// <param name="stream">The stream.</param>
    [LibraryImport(Library, EntryPoint = "pa_simple_free")]
    [DefaultDllImportSearchPaths(DllImportSearchPath.SafeDirectories)]
    internal static partial void PulseAudioSimpleFree(nint stream);
}
