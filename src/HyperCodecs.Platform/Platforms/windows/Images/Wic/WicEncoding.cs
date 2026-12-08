// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Platform.Imaging.Windows;

/// <summary>The WIC encoder class and the native scanline format it requires.</summary>
/// <param name="ClassIdentifier">The Microsoft encoder's class identifier.</param>
/// <param name="PixelFormat">The format requested for the frame.</param>
/// <param name="BytesPerPixel">The number of encoded input bytes per source pixel.</param>
internal readonly record struct WicEncoding(Guid ClassIdentifier, Guid PixelFormat, int BytesPerPixel);
