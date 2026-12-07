// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Diagnostics;

namespace HyperCodecs.Images.Jpeg2000;

/// <summary>Identifies where a logical channel gets its samples.</summary>
/// <param name="Component">The zero-based codestream component index.</param>
/// <param name="Column">The zero-based palette column, or -1 for direct samples.</param>
[DebuggerDisplay("Component {Component}, palette column {Column}")]
public readonly record struct Jpeg2000ChannelMapping(int Component, int Column)
{
    /// <summary>Gets whether the component samples are used without a palette lookup.</summary>
    public bool IsDirect => Column < 0;
}
