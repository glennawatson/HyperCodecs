// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Images.Dng;

/// <summary>The packed DNG versions from the root directory.</summary>
/// <param name="Current">The writing version.</param>
/// <param name="Backward">The oldest reading version.</param>
internal readonly record struct DngVersions(uint Current, uint Backward);
