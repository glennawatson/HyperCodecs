// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Diagnostics;
using Microsoft.Win32.SafeHandles;

namespace HyperCodecs.Platform.Audio.AndroidMedia;

/// <summary>Lets the interop marshaller keep the stream open throughout an AAudio call.</summary>
/// <typeparam name="TApi">Android system calls.</typeparam>
[DebuggerDisplay("AAudioStreamHandle: {handle}")]
internal sealed class AAudioStreamHandle<TApi> : SafeHandleZeroOrMinusOneIsInvalid
    where TApi : IAAudio
{
    /// <summary>Initializes a new instance of the <see cref="AAudioStreamHandle{TApi}"/> class.</summary>
    /// <param name="stream">The started audio stream.</param>
    internal AAudioStreamHandle(nint stream)
        : base(true) => SetHandle(stream);

    /// <inheritdoc/>
    protected override bool ReleaseHandle() => TApi.Close(handle) == 0;
}
