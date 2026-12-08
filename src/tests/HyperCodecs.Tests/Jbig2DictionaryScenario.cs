// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Tests;

/// <summary>Selects how a test symbol dictionary is malformed.</summary>
public enum Jbig2DictionaryScenario
{
    /// <summary>A height class that ends before it defines a symbol.</summary>
    EmptyClass = 0,

    /// <summary>An aggregate symbol that declares no instances.</summary>
    EmptyAggregate = 1,

    /// <summary>Export runs that cover fewer symbols than the dictionary declares.</summary>
    ExportsShort = 2,

    /// <summary>An export run that is longer than the symbols that remain.</summary>
    RunBeyondSymbols = 3,

    /// <summary>An export run that is longer than the space for exports.</summary>
    RunBeyondExports = 4,

    /// <summary>Two empty runs in a row.</summary>
    NoProgress = 5,

    /// <summary>A well-formed dictionary of one symbol.</summary>
    Valid = 6,

    /// <summary>An empty aggregate in a dictionary that uses the full refinement template.</summary>
    EmptyAggregateFullTemplate = 7,
}
