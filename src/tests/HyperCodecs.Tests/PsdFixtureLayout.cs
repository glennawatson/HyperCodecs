// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using HyperCodecs.Images.Psd;

namespace HyperCodecs.Tests;

/// <summary>The file-header values for a Photoshop test fixture.</summary>
/// <param name="Version">PSD is one, PSB is two.</param>
/// <param name="Width">The number of columns.</param>
/// <param name="Height">The number of rows.</param>
/// <param name="Channels">The stored plane count.</param>
/// <param name="Depth">The bits per sample.</param>
/// <param name="Color">The colour mode.</param>
internal readonly record struct PsdFixtureLayout(ushort Version, uint Width, uint Height, ushort Channels, ushort Depth, PsdColor Color);
