// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Runtime.InteropServices;

namespace HyperCodecs.Platform.Audio.AndroidMedia;

/// <summary>Android NDK entry points exported by <c>libaaudio.so</c>.</summary>
internal static partial class NativeMethods
{
    /// <summary>System library supplied by Android.</summary>
    private const string Library = "libaaudio.so";

    /// <summary>Creates a playback builder.</summary>
    /// <param name="builder">Stream builder.</param>
    /// <returns>Zero on success.</returns>
    [LibraryImport(Library, EntryPoint = "AAudio_createStreamBuilder")]
    [DefaultDllImportSearchPaths(DllImportSearchPath.SafeDirectories)]
    internal static partial int Create(out nint builder);

    /// <summary>Releases the builder.</summary>
    /// <param name="builder">Stream builder.</param>
    /// <returns>Zero on success.</returns>
    [LibraryImport(Library, EntryPoint = "AAudioStreamBuilder_delete")]
    [DefaultDllImportSearchPaths(DllImportSearchPath.SafeDirectories)]
    internal static partial int Delete(nint builder);

    /// <summary>Selects the PCM format.</summary>
    /// <param name="builder">Stream builder.</param>
    /// <param name="encoding">PCM representation.</param>
    [LibraryImport(Library, EntryPoint = "AAudioStreamBuilder_setFormat")]
    [DefaultDllImportSearchPaths(DllImportSearchPath.SafeDirectories)]
    internal static partial void SetFormat(nint builder, int encoding);

    /// <summary>Sets the requested rate.</summary>
    /// <param name="builder">Stream builder.</param>
    /// <param name="rate">Samples per second.</param>
    [LibraryImport(Library, EntryPoint = "AAudioStreamBuilder_setSampleRate")]
    [DefaultDllImportSearchPaths(DllImportSearchPath.SafeDirectories)]
    internal static partial void SetRate(nint builder, int rate);

    /// <summary>Selects the channel count.</summary>
    /// <param name="builder">Stream builder.</param>
    /// <param name="channels">Channels per frame.</param>
    [LibraryImport(Library, EntryPoint = "AAudioStreamBuilder_setChannelCount")]
    [DefaultDllImportSearchPaths(DllImportSearchPath.SafeDirectories)]
    internal static partial void SetChannels(nint builder, int channels);

    /// <summary>Requests a buffer capacity.</summary>
    /// <param name="builder">Stream builder.</param>
    /// <param name="frames">Number of audio frames.</param>
    [LibraryImport(Library, EntryPoint = "AAudioStreamBuilder_setBufferCapacityInFrames")]
    [DefaultDllImportSearchPaths(DllImportSearchPath.SafeDirectories)]
    internal static partial void SetCapacity(nint builder, int frames);

    /// <summary>Opens an output stream.</summary>
    /// <param name="builder">Stream builder.</param>
    /// <param name="stream">Audio stream.</param>
    /// <returns>Zero on success.</returns>
    [LibraryImport(Library, EntryPoint = "AAudioStreamBuilder_openStream")]
    [DefaultDllImportSearchPaths(DllImportSearchPath.SafeDirectories)]
    internal static partial int Open(nint builder, out nint stream);

    /// <summary>Schedules playback.</summary>
    /// <param name="stream">Audio stream.</param>
    /// <returns>Zero on success.</returns>
    [LibraryImport(Library, EntryPoint = "AAudioStream_requestStart")]
    [DefaultDllImportSearchPaths(DllImportSearchPath.SafeDirectories)]
    internal static partial int Start(nint stream);

    /// <summary>Closes the stream.</summary>
    /// <param name="stream">Audio stream.</param>
    /// <returns>Zero on success.</returns>
    [LibraryImport(Library, EntryPoint = "AAudioStream_close")]
    [DefaultDllImportSearchPaths(DllImportSearchPath.SafeDirectories)]
    internal static partial int Close(nint stream);

    /// <summary>Writes interleaved float samples.</summary>
    /// <param name="stream">Audio stream.</param>
    /// <param name="buffer">Pinned data.</param>
    /// <param name="frames">Number of audio frames.</param>
    /// <param name="nanoseconds">Maximum wait in nanoseconds.</param>
    /// <returns>Frames written or a negative error.</returns>
    [LibraryImport(Library, EntryPoint = "AAudioStream_write")]
    [DefaultDllImportSearchPaths(DllImportSearchPath.SafeDirectories)]
    internal static partial int Write(AAudioStreamHandle stream, ReadOnlySpan<float> buffer, int frames, long nanoseconds);

    /// <summary>Reads the playback position.</summary>
    /// <param name="stream">Audio stream.</param>
    /// <returns>Consumed frames.</returns>
    [LibraryImport(Library, EntryPoint = "AAudioStream_getFramesRead")]
    [DefaultDllImportSearchPaths(DllImportSearchPath.SafeDirectories)]
    internal static partial long ReadFrames(AAudioStreamHandle stream);

    /// <summary>Reads the submission position.</summary>
    /// <param name="stream">Audio stream.</param>
    /// <returns>Submitted frames.</returns>
    [LibraryImport(Library, EntryPoint = "AAudioStream_getFramesWritten")]
    [DefaultDllImportSearchPaths(DllImportSearchPath.SafeDirectories)]
    internal static partial long WrittenFrames(AAudioStreamHandle stream);
}
