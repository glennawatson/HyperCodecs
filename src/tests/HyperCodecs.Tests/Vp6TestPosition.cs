// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Tests;

/// <summary>A macroblock position.</summary>
/// <param name="Row">The macroblock row.</param>
/// <param name="Column">The macroblock column.</param>
internal readonly record struct Vp6TestPosition(int Row, int Column);
