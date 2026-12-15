// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System.Runtime.CompilerServices;

// Declared in source rather than in the project file: Debug builds skip generated assembly info,
// so a project-file declaration would be missing from the assembly the tests compile against.
[assembly: InternalsVisibleTo("osu.Game.Rulesets.BMS.Tests")]
[assembly: InternalsVisibleTo("osu.Game.Benchmarks")]
