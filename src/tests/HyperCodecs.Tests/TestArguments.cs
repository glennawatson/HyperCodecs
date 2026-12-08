// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Runtime.CompilerServices;

namespace HyperCodecs.Tests;

/// <summary>Makes arguments that break a method's contract, to check that the method refuses them.</summary>
internal static class TestArguments
{
    /// <summary>Gets a null reference typed as a reference that may not be null, for checking a method's argument checks.</summary>
    /// <typeparam name="T">The parameter type.</typeparam>
    /// <returns>A null reference.</returns>
    internal static T Null<T>()
        where T : class
    {
        object? nothing = null;
        return Unsafe.As<object?, T>(ref nothing);
    }
}
