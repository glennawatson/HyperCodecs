// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Diagnostics;

namespace HyperCodecs;

/// <summary>Where one NAL unit lies in a packet.</summary>
/// <param name="Offset">The index of the NAL unit's first byte, which is its header.</param>
/// <param name="Length">The length of the NAL unit in bytes, including its header.</param>
[DebuggerDisplay("NalRange: {Offset}, {Length}")]
public readonly record struct NalRange(int Offset, int Length);
