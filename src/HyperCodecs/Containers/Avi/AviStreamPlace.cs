// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Containers.Avi;

/// <summary>The track number and clock a stream gets when its format is described.</summary>
/// <param name="Track">The track number the stream gets when it is exposed.</param>
/// <param name="Timing">The stream's clock.</param>
internal readonly record struct AviStreamPlace(int Track, AviTiming Timing);
