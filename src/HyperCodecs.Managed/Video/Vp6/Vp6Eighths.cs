// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Video.Vp6;

/// <summary>The fractional part of a vector, in eighths of a sample.</summary>
/// <param name="X">The horizontal fraction, from 0 to 7.</param>
/// <param name="Y">The vertical fraction, from 0 to 7.</param>
internal readonly record struct Vp6Eighths(int X, int Y);
