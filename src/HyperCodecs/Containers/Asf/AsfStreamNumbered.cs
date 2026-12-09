// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Containers.Asf;

/// <summary>A stream with the number its payloads name it by.</summary>
/// <param name="Number">The stream number, 1 to 127.</param>
/// <param name="Track">The track the stream is exposed as.</param>
/// <param name="Stream">The stream.</param>
internal readonly record struct AsfStreamNumbered(int Number, MediaTrack Track, AsfStream Stream);
