// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Reflection;

namespace HyperCodecs.Tests;

/// <summary>Calls a public method with a null argument through reflection, so tests can check argument guards without a null-forgiving operator.</summary>
internal static class Vp6TestNullArgument
{
    /// <summary>Calls a method and gives the exception it threw.</summary>
    /// <param name="declaring">The type that declares the method.</param>
    /// <param name="target">The object to call it on.</param>
    /// <param name="name">The method name.</param>
    /// <param name="parameterTypes">The parameter types, which pick the overload.</param>
    /// <param name="arguments">The arguments, some of them null.</param>
    /// <returns>The exception the method threw, or null when it returned.</returns>
    /// <exception cref="InvalidOperationException">The method does not exist.</exception>
    internal static Exception? Invoke(Type declaring, object target, string name, Type[] parameterTypes, object?[] arguments)
    {
        var method = declaring.GetMethod(name, parameterTypes) ?? throw new InvalidOperationException($"{declaring.Name}.{name} was not found.");
        try
        {
            _ = method.Invoke(target, arguments);
            return null;
        }
        catch (TargetInvocationException exception)
        {
            return exception.InnerException;
        }
    }
}
