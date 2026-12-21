# Playable Beatmap API 规范

本文记录当前仓库里 playable 谱面的入口、所有权边界和上游合并检查项。符号与行为以现有代码为准，不要按旧 PR 描述（例如 `GetMutablePlayableBeatmap`）理解。

总索引：[`README.md`](./README.md)。上游合并总流程见 [`EZ-UPSTREAM-MERGE.md`](./EZ-UPSTREAM-MERGE.md)。

## 快速选择

| 调用方要做什么 | 用哪个入口 | 返回值可否写入 |
|----------------|------------|----------------|
| 编辑器、导出、成绩重算、`Player` 开局、任何会改 HitObject / 绑定判定的路径 | `IWorkingBeatmap.GetPlayableBeatmap` | 可以。每次新转换，调用方独占 |
| 选曲统计、预览循环、分析/技能只读、难度计算 | `IWorkingBeatmap.GetSharedPlayableBeatmap` | 不可以。共享只读 |
| 回放仿真、Race Session、技能维护等需要「同一份已绑定实例」 | `IWorkingBeatmap.GetBoundPlayableBeatmap` | 只允许该 scope 的绑定方在首次入库前写入 |
| 当前全局选曲 `(Beatmap, Ruleset, SelectedMods)` 的只读快照 | `ICurrentBeatmapPlayable.GetReadOnly` | 不可以。内部走共享只读 |
| 旧 Ez 调用点 | `EzPlayableBeatmapCache.GetShared` / `GetBound` | 与上面对应入口相同。它不再持有缓存 |

拿不准时用 `GetPlayableBeatmap`。共享入口省转换，但写错一次会污染同进程里所有只读消费者。

```csharp
// 可写：调用方独占
IBeatmap mutable = working.GetPlayableBeatmap(ruleset, mods);

// 只读：同一 working + ruleset + mods 复用
IBeatmap shared = working.GetSharedPlayableBeatmap(ruleset, mods);

// 按判定档隔离：scope 必须 >= 1，bind 只在首次转换后执行一次
IBeatmap bound = working.GetBoundPlayableBeatmap(ruleset, mods, scope, beatmap => BindJudgements(beatmap));
```

## API 契约

### `GetPlayableBeatmap`

定义在 [`IWorkingBeatmap`](../osu.Game/Beatmaps/IWorkingBeatmap.cs)，实现在 [`WorkingBeatmap`](../osu.Game/Beatmaps/WorkingBeatmap.cs)。

- 这是上游默认契约：每次调用都重新转换，返回调用方独占、可写的实例。
- 无 `CancellationToken` 的重载默认 10 秒超时；调试器附加时不套这个超时。
- 子类可以覆写。缓存路径最终也调用这个虚方法，所以 `ManiaConvertedWorkingBeatmap`、测试替身等覆写仍然生效。
- 当前可写调用方包括：[`Player.loadPlayableBeatmap`](../osu.Game/Screens/Play/Player.cs)、[`Editor`](../osu.Game/Screens/Edit/Editor.cs)、导出（`SelectedBeatmapExporter` / `VisibleBeatmapZipExporter` / `CollectionZipExporter`）、[`EzScoreRecalculationService`](../osu.Game/EzOsuGame/Scoring/EzScoreRecalculationService.cs) 的重算主体、[`BeatmapDifficultyCache.computeDifficulty`](../osu.Game/Beatmaps/BeatmapDifficultyCache.cs) 里交给 `ScoreProcessor.ApplyBeatmap` 的实例、[`BeatmapManager.CopyExistingDifficulty`](../osu.Game/Beatmaps/BeatmapManager.cs)。
- 难度缓存会把这次可写转换交给计算器复用，避免星级和 PP 各转一次。计算器只读这份实例。

### `GetSharedPlayableBeatmap`

实现在 [`WorkingBeatmap.PlayableCache.cs`](../osu.Game/Beatmaps/WorkingBeatmap.PlayableCache.cs)。`IWorkingBeatmap` 上有默认接口方法：非 `WorkingBeatmap` 的替身回退到 `GetPlayableBeatmap`，因此测试替身不必实现缓存。

- 无 token 的重载走上游 `GetPlayableBeatmap` 的默认 10 秒有界等待；显式传入 token 时按该 token 取消。
- 作用域固定为 `WorkingBeatmap.SHARED_PLAYABLE_SCOPE`（`0`）。
- 同一 `WorkingBeatmap` 上，键为谱面 hash、ruleset short name、mod 指纹、有序 mod 列表、scope。
- 返回实例会被 `WorkingBeatmap.IsSharedPlayableInstance` 标记。调用方不得改 HitObject、不得 `ApplyDefaults`、不得绑定判定窗或 classic 语义。
- [`DifficultyCalculator.preProcess`](../osu.Game/Rulesets/Difficulty/DifficultyCalculator.cs) 走这条只读路径。
- [`OsuScoreProcessor.ApplyBeatmap`](../osu.Game.Rulesets.Osu/Scoring/OsuScoreProcessor.cs) 在 `isStableClassic && IsSharedPlayableInstance(beatmap)` 时跳过 `OsuStableClassic.BindSemantics`。这是保护，不是许可：计分路径仍应传入可写或 bound 实例。
- [`ManiaScoreProcessor.ApplyBeatmap`](../osu.Game.Rulesets.Mania/Scoring/ManiaScoreProcessor.cs) 会就地 `ManiaBeatmapBinding.BindJudgements`。共享实例禁止进入这条路径。

### `GetBoundPlayableBeatmap`

- `bindingScope` 必须 `>= 1`。`0` 留给共享只读缓存。
- 同一 working + ruleset + mods + scope 复用同一实例；`bind` 只在该条目首次转换后执行一次。
- bound 实例不会被标成 shared。不同 scope 互不共享。
- 现有 scope 约定：
  - Mania / Osu 回放仿真：`(int)JudgeMode + 1`，见 `ManiaSimulationBeatmapProvider`、`OsuSimulationBeatmapProvider`。
  - Race / TimelineBuilder Session 就绪谱：`EzScoreRacePlayableResolver.SESSION_READY_SCOPE`（`1000`）。
  - 技能维护各自使用自己的 `binding_scope`，不要和上面的号段混用。

### `ICurrentBeatmapPlayable`

定义与默认实现在 [`CurrentBeatmapPlayable.cs`](../osu.Game/EzOsuGame/Beatmaps/CurrentBeatmapPlayable.cs)。

- [`OsuGameBase`](../osu.Game/OsuGameBase.cs) 和 [`OsuTestScene`](../osu.Game/Tests/Visual/OsuTestScene.cs) 把它注册进 DI。
- `Snapshot` 只读当前 `WorkingBeatmap`、`Ruleset`、`Mods`。
- `GetReadOnly` 调用当前 working 的 `GetSharedPlayableBeatmap`。
- 它不写全局 bindable，也不持有音轨。[`MusicController`](../osu.Game/OsuGameBase.cs) 继续只对齐全局 `WorkingBeatmap` 身份和播放，不缓存 playable。

### `CanCachePlayableBeatmap`

`WorkingBeatmap` 上的 `protected virtual bool`，默认 `true`。

返回 `false` 时，`GetSharedPlayableBeatmap` / `GetBoundPlayableBeatmap` 不入库、不打 shared 标记，只调用 `GetPlayableBeatmap`；若是 bound，仍会执行一次 `bind`。

当前必须关闭缓存的适配器：

| 类型 | 原因 |
|------|------|
| `PerformancePointsCounter.GameplayWorkingBeatmap` | `GetPlayableBeatmap` 直接返回局内 live `gameplayState.Beatmap` |
| `ManiaConvertedWorkingBeatmap`（[`BMSRuleset.cs`](../osu.Game.Rulesets.BMS/BMSRuleset.cs)） | 返回固定 mania 显示实例 |
| [`BmsAnalyticsManiaWorkingBeatmap`](../osu.Game.Rulesets.BMS/UI/BmsSongSelect/Analytics/BmsAnalyticsManiaWorkingBeatmap.cs) | 返回预先建好的 mania 实例 |

新增任何「返回固定实例或 live 实例」的 `WorkingBeatmap` 子类，都必须覆写 `CanCachePlayableBeatmap => false`。

### `EzPlayableBeatmapCache`

[`EzPlayableBeatmapCache`](../osu.Game/EzOsuGame/Beatmaps/EzPlayableBeatmapCache.cs) 现在只做无状态转发：

- `GetShared` → `GetSharedPlayableBeatmap`
- `GetBound` → `GetBoundPlayableBeatmap`
- `IsSharedInstance` → `WorkingBeatmap.IsSharedPlayableInstance`
- `Reset()` 是空操作。缓存挂在各个 `WorkingBeatmap` 上；测试要清缓存时调用 `working.InvalidatePlayableCache()`。

新代码直接调 `IWorkingBeatmap` / `WorkingBeatmap` 上的方法。不要再给这个类型加字典、弱引用桶或第二套失效逻辑。

分析计算里仍留有 `EzAnalysisComputation.PlayableCachedWorkingBeatmap`：它只是把调用方已经拿到的谱面交给 `DifficultyCalculator`，自己不再做跨调用缓存。不要把它扩成第二套全局缓存。

若分析谱面是 shared 实例，`computeOfficial` 必须经底层 `WorkingBeatmap.GetPlayableBeatmap` 另转一份可写谱面再 `ApplyBeatmap`。不能走包装器上可能被 seed 住的 `GetPlayableBeatmap`，否则会把同一份 shared 实例交回去。

## 双轨状态与所有权

### 全局只读轨

- 身份真源仍是 `OsuGameBase.Beatmap` / `Ruleset` / `SelectedMods`。
- 只读 playable 从 `ICurrentBeatmapPlayable` 或具体 `WorkingBeatmap.GetSharedPlayableBeatmap` 取。
- 选曲楔形统计、预览循环长度、分析/技能只读路径走共享入口。
- `MusicController` 只跟随当前 `WorkingBeatmap`，不把 playable 放进音乐控制器。

### 局内可写轨

- `Player` 在 lease 之后调用 `GetPlayableBeatmap`，自己持有 mutable playable，交给 `DrawableRuleset` 和 `ScoreProcessor`。
- `PerformancePointsCounter` 用 `GameplayWorkingBeatmap` 包住 `gameplayState.Beatmap`，读的是局内 live 对象，并且该适配器不可缓存。
- 局内对象与全局共享只读实例必须不是同一份 HitObject。

### HitObject 隔离

[`BeatmapConverter.ConvertCompatibleHitObject`](../osu.Game/Beatmaps/BeatmapConverter.cs) 默认返回 `obj.Clone()`。同源 ruleset 转换时，产物必须拥有自己的 HitObject，不能和 `WorkingBeatmap.Beatmap` 共用实例。

`HitObject.Clone()` 会重建 `StartTimeBindable` / `SamplesBindable`，清空嵌套对象、Judgement、HitWindows。子类若还有 bindable、路径或节点采样列表，必须继续覆写 `Clone()`：

| 类型 | 文件 |
|------|------|
| `OsuHitObject`、`Slider` | `osu.Game.Rulesets.Osu/Objects/` |
| `ManiaHitObject`、`HoldNote` | `osu.Game.Rulesets.Mania/Objects/` |
| `TaikoStrongableHitObject`、`Hit`、`BarLine` | `osu.Game.Rulesets.Taiko/Objects/` |
| `CatchHitObject`、`PalpableCatchHitObject`、`JuiceStream` | `osu.Game.Rulesets.Catch/Objects/` |
| BMS | `BMSBeatmapConverter` 在转换后自行 clone |

`Slider.Clone` / `JuiceStream.Clone` 必须给副本独立的 `SliderPath`，并重新挂上构造函数里的事件（例如 `Path.Version`、`SamplesBindable`）。漏挂会导致 Mirror 等后转换 mod 改了路径，嵌套物件位置却不更新。

禁止用 `IBeatmap.Clone()` 做写隔离。`Beatmap<T>.Clone()` 是浅拷贝，`HitObjects` 列表和物件实例仍共享。需要可写副本时，重新走 `GetPlayableBeatmap`，或取独立的 bound 实例。

## 缓存失效与资源边界

缓存挂在单个 `WorkingBeatmap` 实例上，不在进程级静态表里。

| 项 | 值 / 行为 |
|----|-----------|
| 条目上限 | `WorkingBeatmap.MAX_PLAYABLE_ENTRIES` = 4 |
| HitObject 预算 | `WorkingBeatmap.MAX_PLAYABLE_HIT_OBJECTS` = 40_000；刚写入的条目保留，更早的按 LRU 丢掉 |
| 转换闸 | 同一 working 上未命中时串行转换，避免并发重复转换 |
| 实例失效 | `WorkingBeatmap.InvalidatePlayableCache()` |
| 全局失效 | `WorkingBeatmapCache.Invalidate(BeatmapInfo)` 先 `InvalidatePlayableCache()`，再移出 working 缓存 |

谱面文件或元数据变更后，必须走 `WorkingBeatmapCache.Invalidate`。只丢掉 working 实例、不清 playable 条目，会让旧转换继续被同一实例上的后续查询命中——当前实现两者一起做，合并时不要拆开。

## 合并上游 osu!lazer 时的检查清单

先按 [`EZ-UPSTREAM-MERGE.md`](./EZ-UPSTREAM-MERGE.md) 做 tag 合并，再核对本节。冲突时：上游逻辑可以吃进，但下面这些 Ez 契约不能丢。

### `WorkingBeatmap` / `IWorkingBeatmap` / `WorkingBeatmapCache`

- `GetPlayableBeatmap` 必须继续每次返回可写新实例。禁止再把它改成默认走共享缓存。
- 保留 `GetSharedPlayableBeatmap`、`GetBoundPlayableBeatmap` 的默认接口回退，避免测试替身和只实现旧接口的包装器编不过。
- `WorkingBeatmapCache.Invalidate` 必须继续调用 `InvalidatePlayableCache()`。
- 子类若覆写 `GetPlayableBeatmap`，共享/绑定路径会经虚方法走到该覆写。不要把缓存改成绕过虚方法的内部转换。

### HitObject 与 `BeatmapConverter`

- 上游若把 `ConvertCompatibleHitObject` 改回直接返回 `obj`，必须改回 `Clone()`。
- 上游给 HitObject 子类新增 bindable、路径、嵌套列表或构造函数事件时，核对该类型的 `Clone()`。
- 合并后跑所有权测试，确认改副本不会写回源谱面。

### 读写边界

合并这些文件后，按「会不会写返回值」重新判断入口：

| 路径 | 应使用 |
|------|--------|
| `Player`、`Editor`、导出、成绩重算、`CopyExistingDifficulty` | `GetPlayableBeatmap` |
| `DifficultyCalculator`、选曲只读统计、预览只读查询 | `GetSharedPlayableBeatmap` |
| `ScoreProcessor.ApplyBeatmap`（含 osu stable classic、mania 判定绑定） | 可写或 bound 实例，不要 shared |
| `PerformancePointsCounter` | 继续读局内 live beatmap，适配器保持不可缓存 |

上游若新增会改 playable 的调用点，默认接到 `GetPlayableBeatmap`。只有确认只读后，才能改成共享入口。

### 新的固定 / live 适配器

上游或 Ez 若新增 `WorkingBeatmap` 子类，并且 `GetPlayableBeatmap` 返回已有实例、显示副本或局内 live 谱面，必须：

```csharp
protected override bool CanCachePlayableBeatmap => false;
```

漏写会把 live 对象标进共享缓存，局内绑定会泄漏到选曲和分析。

### 合并后最小回归

```bash
dotnet build osu.Desktop/osu.Desktop.csproj -c Debug -warnaserror

dotnet test osu.Game.Tests/osu.Game.Tests.csproj --filter "FullyQualifiedName~EzPlayableBeatmapCacheTest|FullyQualifiedName~WorkingBeatmapPlayableCacheTest|FullyQualifiedName~EzScoreRacePlayableResolverTest|FullyQualifiedName~TestSceneBeatmapDifficultyCache"
dotnet test osu.Game.Rulesets.Osu.Tests/osu.Game.Rulesets.Osu.Tests.csproj --filter "FullyQualifiedName~OsuStableStdScoringParityTest|FullyQualifiedName~EzOsuPlayableBeatmapOwnershipTest|FullyQualifiedName~TestSceneOsuModMirror|FullyQualifiedName~TestSceneOsuModStrictTracking"
dotnet test osu.Game.Rulesets.Mania.Tests/osu.Game.Rulesets.Mania.Tests.csproj --filter "FullyQualifiedName~EzPlayableBeatmapOwnershipTest|FullyQualifiedName~ManiaLiveBeatmapIsolationTest"
```

关注点：

- `GetPlayableBeatmap` 两次调用不是同一实例，且不是 shared。
- 共享查询第二次不再转换。
- `OsuStableStdScoringParityTest` 的 combo 分与 stable 模拟一致。
- Mirror / StrictTracking 能加载滑条，嵌套物件位置正确。
- live 适配器的共享查询不打 `IsSharedPlayableInstance`。
