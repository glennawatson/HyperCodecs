// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Diagnostics;
using Microsoft.Win32.SafeHandles;

namespace HyperCodecs.Platform.Video.AndroidMedia;

/// <summary>Lets the interop marshaller keep the started decoder alive during native calls.</summary>
/// <typeparam name="TApi">Android system calls.</typeparam>
[DebuggerDisplay("MediaCodecHandle: {handle}")]
internal sealed class MediaCodecHandle<TApi> : SafeHandleZeroOrMinusOneIsInvalid
    where TApi : IMediaCodec
{
    /// <summary>Initializes a new instance of the <see cref="MediaCodecHandle{TApi}"/> class.</summary>
    /// <param name="codec">The started decoder.</param>
    internal MediaCodecHandle(nint codec)
        : base(true) => SetHandle(codec);

    /// <inheritdoc/>
    protected override bool ReleaseHandle()
    {
        _ = TApi.Stop(handle);
        return TApi.Delete(handle) == 0;
    }
}
