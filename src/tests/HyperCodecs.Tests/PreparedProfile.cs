// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Diagnostics;

namespace HyperCodecs.Tests;

/// <summary>A named ICC test profile for the prepared lookup tests.</summary>
/// <param name="Name">The case name shown in failures.</param>
/// <param name="Bytes">The profile.</param>
/// <param name="Absolute">Whether the profile has the media white that absolute colorimetry needs.</param>
[DebuggerDisplay("PreparedProfile {Name}")]
public sealed record PreparedProfile(string Name, byte[] Bytes, bool Absolute)
{
    /// <inheritdoc/>
    public override string ToString() => Name;
}
