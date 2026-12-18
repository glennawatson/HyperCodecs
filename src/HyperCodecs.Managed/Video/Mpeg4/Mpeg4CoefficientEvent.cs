// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Video.Mpeg4;

/// <summary>One coefficient of a block as the bitstream codes it.</summary>
/// <param name="Run">The number of zero coefficients in scan order before this one.</param>
/// <param name="Level">The scaled signed level.</param>
/// <param name="Last">Whether no coefficient follows.</param>
internal readonly record struct Mpeg4CoefficientEvent(int Run, int Level, bool Last);
