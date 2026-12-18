// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Video.Ffv1;

/// <summary>A decoded run and whether a nonzero level follows it in the current row.</summary>
/// <param name="Length">The number of predicted samples to copy or reconstruct.</param>
/// <param name="HasLevel">Whether the run ends before the row does.</param>
internal readonly record struct Ffv1RiceDecoderRun(int Length, bool HasLevel);
