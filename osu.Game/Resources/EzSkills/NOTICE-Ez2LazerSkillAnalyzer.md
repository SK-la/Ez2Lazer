# Ez2LazerSkillAnalyzer

Chart Mina axes, CSI feature and pattern scores, and Sunny SR are calculated by the
`Ez2LazerSkillAnalyzer` NuGet package (native library basename `rust_sr_calculator`).

- Package: `Ez2LazerSkillAnalyzer` on nuget.org.
- Source: https://github.com/SK-la/Ez2LazerSkillAnalyzer
- License: GPL-3.0-only. The package carries `LICENSE` and the MinaCalc notice.
- Runtimes shipped by the package: Windows x64, Linux x64, macOS Intel, macOS Apple Silicon.

Player-goal Mina (an accuracy goal other than the chart baseline) is not part of the
package ABI. That path still uses the vendored `minaclac-74.0.wasm` module described in
`NOTICE.md` in this folder. Official ruleset difficulty and performance stay on the
ruleset calculators: the package result does not include the difficulty attributes those
calculators need for modded perfect-play pp.
