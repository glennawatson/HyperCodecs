// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.H264;

/// <summary>A motion vector in quarter luma sample units.</summary>
/// <param name="X">The horizontal component.</param>
/// <param name="Y">The vertical component.</param>
internal readonly record struct H264FullVector(int X, int Y);
