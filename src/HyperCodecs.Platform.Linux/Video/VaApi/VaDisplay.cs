// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Diagnostics;
using System.Runtime.CompilerServices;
using Microsoft.Win32.SafeHandles;

namespace HyperCodecs.Platform.Video.VaApi;

/// <summary>Owns a VA-API display opened on a DRM render node, and the render node's file, and closes both when disposed.</summary>
[DebuggerDisplay("VaDisplay: {handle}")]
internal sealed class VaDisplay : SafeHandleZeroOrMinusOneIsInvalid
{
    /// <summary>The folder of the DRM device files.</summary>
    internal const string DeviceFolder = "/dev/dri";

    /// <summary>The failure when libva or libva-drm cannot be loaded.</summary>
    internal const string LibraryMissing = "libva and libva-drm are not installed";

    /// <summary>The start of the names of render nodes.</summary>
    private const string RenderNodePrefix = "renderD";

    /// <summary>The render node file, kept open for as long as the display is used.</summary>
    private readonly DrmDevice _device;

    /// <summary>Initializes a new instance of the <see cref="VaDisplay"/> class that owns nothing yet, apart from the render node file.</summary>
    /// <param name="device">The render node file, which is closed after the display ends.</param>
    private VaDisplay(DrmDevice device)
        : base(true) => _device = device;

    /// <summary>Gets the display.</summary>
    internal nint Display => handle;

    /// <summary>Opens the first render node whose driver starts.</summary>
    /// <param name="failure">Receives why no display was opened, when none was.</param>
    /// <returns>The display, or <see langword="null"/> when there is no render node or no driver started.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static VaDisplay? TryOpen(out DecoderFailure failure) => TryOpen(DeviceFolder, out failure);

    /// <summary>Opens the first render node in a folder whose driver starts.</summary>
    /// <param name="folder">The folder of the render node files.</param>
    /// <param name="failure">Receives why no display was opened, when none was.</param>
    /// <returns>The display, or <see langword="null"/> when there is no render node or no driver started.</returns>
    internal static unsafe VaDisplay? TryOpen(string folder, out DecoderFailure failure)
    {
        failure = new("There is no DRM render node", 0);
        if (!Directory.Exists(folder))
        {
            return null;
        }

        foreach (var path in Directory.EnumerateFileSystemEntries(folder, $"{RenderNodePrefix}*").Order(StringComparer.Ordinal))
        {
            var device = DrmDevice.TryOpen(path);
            if (device is null)
            {
                failure = new($"{path} could not be opened", 0);
                continue;
            }

            // Checked here rather than first so a machine without render nodes still reports that; a missing library would throw on the first call.
            if (!Audio.Linux.NativeMethods.LibraryLoads(NativeMethods.DrmLibrary) || !Audio.Linux.NativeMethods.LibraryLoads(NativeMethods.Library))
            {
                device.Dispose();
                failure = new(LibraryMissing, 0);
                return null;
            }

            var display = NativeMethods.GetDisplay(device.Descriptor);
            int major;
            int minor;
            var status = display == 0 ? -1 : NativeMethods.Initialize(display, &major, &minor);
            if (status == 0)
            {
                var opened = new VaDisplay(device);
                opened.SetHandle(display);
                return opened;
            }

            device.Dispose();
            failure = new($"The driver for {path} did not start", status);
        }

        return null;
    }

    /// <inheritdoc/>
    protected override bool ReleaseHandle()
    {
        var ended = NativeMethods.Terminate(handle) == 0;

        // The render node stays open until the display has ended; disposing it here, rather than in Dispose, also closes it when the display is finalized.
        _device.Dispose();
        return ended;
    }
}
