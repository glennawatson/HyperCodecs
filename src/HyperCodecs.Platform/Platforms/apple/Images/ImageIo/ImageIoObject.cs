// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using VideoToolboxNativeMethods = HyperCodecs.Platform.Video.VideoToolbox.NativeMethods;

namespace HyperCodecs.Platform.Images.ImageIo;

/// <summary>Owns a Core Foundation or Core Graphics Create/Copy reference for one operation.</summary>
/// <param name="handle">The native reference, or zero if creation failed.</param>
internal readonly ref struct ImageIoObject(nint handle)
{
    /// <summary>Gets the native object reference.</summary>
    internal nint Handle { get; } = handle;

    /// <summary>Releases the reference when nonzero.</summary>
    internal unsafe void Dispose()
    {
        if (Handle != 0)
        {
            VideoToolboxNativeMethods.CoreFoundationRelease((void*)Handle);
        }
    }
}
