// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Tests;

/// <summary>The position of adjacent samples on a component lattice.</summary>
/// <param name="Horizontal">The horizontal sample spacing.</param>
/// <param name="Vertical">The vertical sample spacing.</param>
internal readonly record struct Jpeg2000SubsampledInputSampling(byte Horizontal, byte Vertical);
