// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using TUnit.Core.Enums;

// These tests exercise the Windows package, so they run on Windows and are skipped elsewhere.
[assembly: RunOn(OS.Windows)]
