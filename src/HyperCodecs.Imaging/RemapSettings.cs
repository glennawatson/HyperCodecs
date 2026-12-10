// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Imaging;

/// <summary>How rows are mapped to a palette.</summary>
/// <param name="HasClear">Whether pixels less than half opaque become clear.</param>
/// <param name="Spread">The ordered pattern's range in channel values, zero for no dither.</param>
internal readonly record struct RemapSettings(bool HasClear, float Spread);
