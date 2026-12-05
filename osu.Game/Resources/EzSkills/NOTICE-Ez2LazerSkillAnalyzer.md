# Ez2LazerSkillAnalyzer

Chart Mina / SSR / KeyPattern / PPP packs (skill axes, skill tags, optional SR+PP) and CSI
are calculated by the `Ez2LazerSkillAnalyzer` NuGet package (native library basename
`rust_sr_calculator`), currently `0.1.0-preview.2`.

- Package: `Ez2LazerSkillAnalyzer` on nuget.org.
- Source: https://github.com/SK-la/Ez2LazerSkillAnalyzer
- License: GPL-3.0-only. The package carries `LICENSE` and the MinaCalc notice.
- Runtimes shipped by the package: Windows x64, Linux x64, macOS Intel, macOS Apple Silicon.

CSI is Mina Maniacal chart-structure analysis, not skill tags. Skill tags come from each
chart-system pack. Player-goal Mina (an accuracy goal other than the chart baseline) is
not part of the package ABI and still uses the vendored `minaclac-74.0.wasm` module in
`NOTICE.md`. Official ruleset difficulty and performance stay on the ruleset calculators.
