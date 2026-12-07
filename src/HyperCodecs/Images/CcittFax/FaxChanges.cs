// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Images;

/// <summary>The start and end of the selected reference run.</summary>
/// <param name="First">The first reference change to the opposite color.</param>
/// <param name="Second">The following reference change.</param>
internal readonly record struct FaxChanges(int First, int Second);
