// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Diagnostics.CodeAnalysis;

namespace HyperCodecs;

/// <summary>Reads a value that a test or benchmark needs, and fails clearly when it is missing.</summary>
internal static class Required
{
    /// <summary>The message of the failure.</summary>
    private const string Missing = "A value the test needs is missing.";

    /// <summary>Gets an object that must be there.</summary>
    /// <typeparam name="T">The type of the object.</typeparam>
    /// <param name="value">The object, which the compiler treats as present after the call.</param>
    /// <returns>The object.</returns>
    /// <exception cref="InvalidOperationException">The object is <see langword="null"/>.</exception>
    internal static T Value<T>([NotNull] T? value)
        where T : class => value ?? throw new InvalidOperationException(Missing);

    /// <summary>Gets the value inside a nullable value type that must hold one.</summary>
    /// <typeparam name="T">The value type.</typeparam>
    /// <param name="value">The nullable value, which the compiler treats as holding a value after the call.</param>
    /// <returns>The value it holds.</returns>
    /// <exception cref="InvalidOperationException">The nullable value is empty.</exception>
    internal static T Value<T>([NotNull] T? value)
        where T : struct
    {
        if (value is not { } present)
        {
            throw new InvalidOperationException(Missing);
        }

        return present;
    }
}
