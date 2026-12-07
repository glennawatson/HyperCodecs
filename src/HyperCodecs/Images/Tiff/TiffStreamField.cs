// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Images.Tiff;

/// <summary>A parsed field and the byte location of its inline value slot.</summary>
/// <param name="Entry">The field description.</param>
/// <param name="InlineOffset">The value slot's position in the directory table.</param>
internal readonly record struct TiffStreamField(TiffDirectoryEntry Entry, int InlineOffset);
