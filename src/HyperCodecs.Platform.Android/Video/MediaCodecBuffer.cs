// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Diagnostics;
using System.Runtime.InteropServices;

namespace HyperCodecs.Platform.Video.AndroidMedia;

/// <summary>Uses SafeBuffer for bounds-checked span transfers while MediaCodec owns the storage.</summary>
[DebuggerDisplay("MediaCodecBuffer: {ByteLength} bytes")]
internal sealed class MediaCodecBuffer : SafeBuffer
{
    /// <summary>Initializes a new instance of the <see cref="MediaCodecBuffer"/> class.</summary>
    internal MediaCodecBuffer()
        : base(false)
    {
    }

    /// <summary>Limits transfers to the bytes available until this buffer is queued or released.</summary>
    /// <param name="buffer">The borrowed buffer.</param>
    /// <param name="length">The accessible byte count.</param>
    internal void Bind(nint buffer, int length)
    {
        SetHandle(buffer);
        Initialize((ulong)length);
    }

    /// <inheritdoc/>
    protected override bool ReleaseHandle() => true;
}
