// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Images.Emf;

/// <summary>The bounded source crop and its transformed destination.</summary>
/// <param name="Source">The source X, Y, width and height in rectangle field order.</param>
/// <param name="First">The transformed upper-left destination edge.</param>
/// <param name="Last">The transformed lower-right destination edge.</param>
internal readonly record struct EmfDeviceIndependentBitmapRegion(EmfRectangle Source, EmfPoint First, EmfPoint Last);
