// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

#if WINDOWS
using HyperCodecs.Platform.Video.MediaFoundation;

namespace HyperCodecs.Tests;

/// <summary>Starts Media Foundation for a test, so its media types, samples and buffers can be made, and shuts it down again.</summary>
internal sealed class MediaFoundationScope : IDisposable
{
    /// <summary>The version of Media Foundation the code under test was written for.</summary>
    private const uint Version = 0x0002_0070;

    /// <summary>Initializes a new instance of the <see cref="MediaFoundationScope"/> class.</summary>
    internal MediaFoundationScope() => _ = NativeMethods.MediaFoundationStartup(Version, 0);

    /// <summary>Shuts Media Foundation down.</summary>
    public void Dispose() => _ = NativeMethods.MediaFoundationShutdown();
}
#endif
