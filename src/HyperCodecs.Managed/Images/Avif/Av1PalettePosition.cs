// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Images.Avif;

/// <summary>The next palette index to read or write.</summary>
/// <param name="Row">The row in the padded map.</param>
/// <param name="Column">The column in the padded map.</param>
internal readonly record struct Av1PalettePosition(int Row, int Column);
