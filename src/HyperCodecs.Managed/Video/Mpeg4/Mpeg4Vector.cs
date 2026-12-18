// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Video.Mpeg4;

/// <summary>A motion vector in half or quarter sample units.</summary>
/// <param name="X">The horizontal component.</param>
/// <param name="Y">The vertical component.</param>
internal readonly record struct Mpeg4Vector(int X, int Y);
