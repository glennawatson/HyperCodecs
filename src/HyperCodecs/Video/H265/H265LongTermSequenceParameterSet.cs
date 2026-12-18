// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Diagnostics;

namespace HyperCodecs.H265;

/// <summary>The long-term reference pictures a sequence parameter set lists for slices to pick from.</summary>
/// <param name="Present">Whether slices may use long-term reference pictures.</param>
/// <param name="PictureOrderCountLeastSignificantBits">The low bits of the picture order count of each candidate.</param>
/// <param name="Used">Whether the current picture refers to each candidate.</param>
[DebuggerDisplay("H265LongTermSequenceParameterSet: {Present}, {PictureOrderCountLeastSignificantBits}")]
public sealed record H265LongTermSequenceParameterSet(bool Present, int[] PictureOrderCountLeastSignificantBits, bool[] Used);
