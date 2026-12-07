// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Images.Jbig;

/// <summary>The adaptive pixel change to apply before decoding a line.</summary>
/// <param name="Row">The line number relative to the current stripe.</param>
/// <param name="X">The horizontal offset from the target.</param>
/// <param name="Y">The number of rows above the target.</param>
internal readonly record struct JbigTemplateMove(uint Row, int X, int Y);
