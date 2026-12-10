// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Tests;

/// <summary>The Porter-Duff weights of the layer and the backdrop.</summary>
/// <param name="Source">The layer's weight.</param>
/// <param name="Backdrop">The backdrop's weight.</param>
internal readonly record struct ReferenceFactors(double Source, double Backdrop);
