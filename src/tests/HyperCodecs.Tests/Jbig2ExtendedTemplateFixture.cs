// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Tests;

/// <summary>The generated bitstream and expected output in PDF bit polarity.</summary>
/// <param name="Source">The complete standalone JBIG2 file.</param>
/// <param name="Expected">The tightly packed byte-aligned rows.</param>
internal readonly record struct Jbig2ExtendedTemplateFixture(byte[] Source, byte[] Expected);
