// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Diagnostics;
using Microsoft.Win32.SafeHandles;

namespace HyperCodecs.Platform.Video.VideoToolbox;

/// <summary>Owns one reference to a CoreFoundation object (a format description, a buffer, a dictionary) and lets go of it when disposed, or when the handle is finalized if it never was.</summary>
[DebuggerDisplay("CoreFoundationHandle: {handle}")]
internal sealed unsafe class CoreFoundationHandle : SafeHandleZeroOrMinusOneIsInvalid
{
    /// <summary>Initializes a new instance of the <see cref="CoreFoundationHandle"/> class that owns nothing.</summary>
    internal CoreFoundationHandle()
        : base(true)
    {
    }

    /// <summary>Initializes a new instance of the <see cref="CoreFoundationHandle"/> class that owns a reference.</summary>
    /// <param name="instance">The object, whose reference the handle takes over.</param>
    internal CoreFoundationHandle(void* instance)
        : base(true) => SetHandle((nint)instance);

    /// <summary>Gets the object.</summary>
    internal void* Pointer => (void*)handle;

    /// <inheritdoc/>
    protected override bool ReleaseHandle()
    {
        NativeMethods.CoreFoundationRelease((void*)handle);
        return true;
    }
}
