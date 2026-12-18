// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Images.Jbig2;

/// <summary>The columns where unchecked template positions would all remain inside their rows.</summary>
/// <param name="First">The first interior column.</param>
/// <param name="Width">The number of interior columns.</param>
/// <param name="Count">The active neighbours for this row.</param>
internal readonly record struct GenericTemplateContextRun(int First, int Width, int Count);
