// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Runtime.CompilerServices;
using HyperCodecs.Platform.Audio.AndroidMedia;

namespace HyperCodecs.Platform.Audio;

/// <summary>Makes the AAudio sound output.</summary>
internal static class SystemAudioOutputs
{
    /// <summary>Makes the output.</summary>
    /// <returns>The output.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static IStreamingAudioOutput? Create() => new AAudioStreamingOutput<NativeMethods>();
}
