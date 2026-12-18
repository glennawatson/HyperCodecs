// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.H264;

/// <summary>Where the samples of one macroblock lie in a plane of a frame: the sample at column x and row y of the macroblock is at <c>Base + (y * Step) + x</c>.</summary>
/// <param name="Base">The index of the macroblock's upper-left sample.</param>
/// <param name="Step">The distance between two lines of the macroblock, which is twice the line length for a field macroblock.</param>
internal readonly record struct H264FullGeometry(int Base, int Step);
