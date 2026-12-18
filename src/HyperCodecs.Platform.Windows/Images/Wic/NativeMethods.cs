// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Runtime.InteropServices;

namespace HyperCodecs.Platform.Imaging.Windows;

/// <summary>Imports the Windows imaging backend's native stream entry point.</summary>
internal static unsafe partial class NativeMethods
{
    /// <summary>Creates an IStream that owns and frees its expandable HGLOBAL memory.</summary>
    /// <param name="memory">The optional initial HGLOBAL, or zero for allocation on demand.</param>
    /// <param name="deleteOnRelease">Nonzero to transfer ownership of the memory to the stream.</param>
    /// <param name="stream">Receives the IStream reference.</param>
    /// <returns>The COM status.</returns>
    [LibraryImport("ole32.dll", EntryPoint = "CreateStreamOnHGlobal")]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    internal static partial int CreateStreamOnGlobalMemoryHandle(nint memory, int deleteOnRelease, void** stream);
}
