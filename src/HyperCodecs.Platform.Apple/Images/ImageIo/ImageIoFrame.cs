// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Diagnostics;

namespace HyperCodecs.Platform.Images.ImageIo;

/// <summary>What Image I/O says of a frame.</summary>
/// <param name="Status">The CGImageSourceStatus of the frame.</param>
/// <param name="Width">The width in pixels.</param>
/// <param name="Height">The height in pixels.</param>
[DebuggerDisplay("ImageIoFrame: {Status} {Width}x{Height}")]
internal readonly record struct ImageIoFrame(int Status, ulong Width, ulong Height);
