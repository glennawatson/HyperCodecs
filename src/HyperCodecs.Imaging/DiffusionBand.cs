// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Imaging;

/// <summary>A band of rows diffused together.</summary>
/// <param name="Top">The band's first row.</param>
/// <param name="Count">The rows in the band.</param>
/// <param name="Forward">Whether the band runs left to right.</param>
/// <param name="First">The error slot holding the first row's incoming errors.</param>
internal readonly record struct DiffusionBand(int Top, int Count, bool Forward, int First);
