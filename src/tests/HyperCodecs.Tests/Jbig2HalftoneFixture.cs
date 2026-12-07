// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Tests;

/// <summary>The generated embedded page and its optional global dictionary.</summary>
/// <param name="Page">The bare page segments.</param>
/// <param name="Globals">The separate global segments.</param>
internal readonly record struct Jbig2HalftoneFixture(byte[] Page, byte[] Globals);
