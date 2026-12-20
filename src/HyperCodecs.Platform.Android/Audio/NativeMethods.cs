// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;

namespace HyperCodecs.Platform.Audio.AndroidMedia;

/// <summary>Android NDK entry points exported by <c>libaaudio.so</c>.</summary>
internal sealed partial class NativeMethods : IAAudio
{
    /// <summary>System library supplied by Android.</summary>
    private const string Library = "libaaudio.so";

    /// <inheritdoc/>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static bool Supports(int version) => OperatingSystem.IsAndroidVersionAtLeast(version);

    /// <inheritdoc/>
    [LibraryImport(Library, EntryPoint = "AAudio_createStreamBuilder")]
    [DefaultDllImportSearchPaths(DllImportSearchPath.SafeDirectories)]
    public static partial int Create(out nint builder);

    /// <inheritdoc/>
    [LibraryImport(Library, EntryPoint = "AAudioStreamBuilder_delete")]
    [DefaultDllImportSearchPaths(DllImportSearchPath.SafeDirectories)]
    public static partial int Delete(nint builder);

    /// <inheritdoc/>
    [LibraryImport(Library, EntryPoint = "AAudioStreamBuilder_setFormat")]
    [DefaultDllImportSearchPaths(DllImportSearchPath.SafeDirectories)]
    public static partial void SetFormat(nint builder, int encoding);

    /// <inheritdoc/>
    [LibraryImport(Library, EntryPoint = "AAudioStreamBuilder_setSampleRate")]
    [DefaultDllImportSearchPaths(DllImportSearchPath.SafeDirectories)]
    public static partial void SetRate(nint builder, int rate);

    /// <inheritdoc/>
    [LibraryImport(Library, EntryPoint = "AAudioStreamBuilder_setChannelCount")]
    [DefaultDllImportSearchPaths(DllImportSearchPath.SafeDirectories)]
    public static partial void SetChannels(nint builder, int channels);

    /// <inheritdoc/>
    [LibraryImport(Library, EntryPoint = "AAudioStreamBuilder_setBufferCapacityInFrames")]
    [DefaultDllImportSearchPaths(DllImportSearchPath.SafeDirectories)]
    public static partial void SetCapacity(nint builder, int frames);

    /// <inheritdoc/>
    [LibraryImport(Library, EntryPoint = "AAudioStreamBuilder_openStream")]
    [DefaultDllImportSearchPaths(DllImportSearchPath.SafeDirectories)]
    public static partial int Open(nint builder, out nint stream);

    /// <inheritdoc/>
    [LibraryImport(Library, EntryPoint = "AAudioStream_requestStart")]
    [DefaultDllImportSearchPaths(DllImportSearchPath.SafeDirectories)]
    public static partial int Start(nint stream);

    /// <inheritdoc/>
    [LibraryImport(Library, EntryPoint = "AAudioStream_close")]
    [DefaultDllImportSearchPaths(DllImportSearchPath.SafeDirectories)]
    public static partial int Close(nint stream);

    /// <inheritdoc/>
    [LibraryImport(Library, EntryPoint = "AAudioStream_write")]
    [DefaultDllImportSearchPaths(DllImportSearchPath.SafeDirectories)]
    public static partial int Write(SafeHandle stream, ReadOnlySpan<float> buffer, int frames, long nanoseconds);

    /// <inheritdoc/>
    [LibraryImport(Library, EntryPoint = "AAudioStream_getFramesRead")]
    [DefaultDllImportSearchPaths(DllImportSearchPath.SafeDirectories)]
    public static partial long ReadFrames(SafeHandle stream);

    /// <inheritdoc/>
    [LibraryImport(Library, EntryPoint = "AAudioStream_getFramesWritten")]
    [DefaultDllImportSearchPaths(DllImportSearchPath.SafeDirectories)]
    public static partial long WrittenFrames(SafeHandle stream);
}
