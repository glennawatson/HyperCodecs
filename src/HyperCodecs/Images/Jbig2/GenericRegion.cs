// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Images.Jbig2;

/// <summary>The location, dimensions and encoding flags of an immediate generic region.</summary>
/// <param name="Size">The dimensions of the decoded bitmap.</param>
/// <param name="X">The horizontal location on the page.</param>
/// <param name="Y">The vertical location on the page.</param>
/// <param name="Operation">The page composition operator.</param>
/// <param name="Flags">The generic region encoding flags.</param>
internal readonly record struct GenericRegion(ImageSize Size, uint X, uint Y, byte Operation, byte Flags);
