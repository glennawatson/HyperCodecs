// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.H264;

/// <summary>What kind of edge is filtered and how.</summary>
/// <param name="Chroma">Whether the plane is chroma.</param>
/// <param name="Vertical">Whether the edge is vertical.</param>
/// <param name="Vectors">Whether the hardware accelerates vectors, so edges may be filtered whole.</param>
internal readonly record struct H264EdgeMode(bool Chroma, bool Vertical, bool Vectors);
