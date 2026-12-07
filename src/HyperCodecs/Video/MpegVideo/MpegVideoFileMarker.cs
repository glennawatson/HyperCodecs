// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Video.MpegVideo;

/// <summary>The position and meaning of an elementary video start code.</summary>
/// <param name="Offset">The absolute byte position of the prefix.</param>
/// <param name="Identifier">The marker byte following the prefix.</param>
internal readonly record struct MpegVideoFileMarker(long Offset, byte Identifier);
