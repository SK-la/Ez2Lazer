# Course / Dan 系统 C1 设计对齐与原型移植基线

本文档对应 Issue #407（Course C1 — 设计对齐与 PR #353 原型移植基线），以规范 [docs/dan-course-system-spec.md](./dan-course-system-spec.md) 为基础，结合最新存储约束（**零 Realm schema 升级，纯 SQLite 关联**），对早期原型 PR #353（`Course-Test`，head `38bdf6cd94`）进行逐项审查，明确差异结论、公共层切口边界、入口门控策略以及 C2–C7 各阶段 PR 的拆分方案。

## 1. 审计基线

- **规范文档**：`docs/dan-course-system-spec.md`
- **原型参考**：PR #353（`Course-Test`，commit `38bdf6cd948c007346a381e3175a4d67942abef8`，merge-base `5b101dd64d`，共变更 79 个文件）
- **当前主干基线**：`origin/master`（`4ebd991be4`）
  - 主 Realm schema：`schema_version = 53`，`EZ_REALM_SCHEMA_VERSION = 12`（`53012`）—— **保持零改动，不升级 Realm 版本，不向 `ScoreInfo` 增加持久化字段**
  - Local Profile SQLite（`ez-local-profile.sqlite`）：`EzLocalProfileStore.SCHEMA_VERSION` 由 `4` 升级至 `5`，承载 Course / Dan 全部五张关系表与成绩关联索引
- **协作约定**：
  - 优先合并紧密相关的设计文档与底座代码（C1 + C2 合入同一 PR 落地实质底座，后续阶段按 issue 拆分推进）；
  - **完全落地前，Course 入口一律使用 `#if DEBUG` 门控**，Release 构建中不得出现任何 Course 入口；正式入口由维护者后续独立实现。

---

## 2. PR #353 与规范的差异清单及对齐结论

| 主题 | 规范与存储约束 | PR #353 现状 | 对齐结论与落点 |
|---|---|---|---|
| **存储底座**（§7.2） | 关系数据与玩家考级状态存入现有 `ez-local-profile.sqlite`，**不新增专用数据库文件**；逻辑表为 `dan_definitions`、`dan_runs`、`dan_run_tracks`、`player_dan_progress`、`dan_badges`，不复制完整 `ScoreInfo`、HitEvents 或回放。 | 同时存在两套 SQLite 存储：独立的 `EzCourses/courses.sqlite`（`CourseDatabase` / `CourseSqliteStore`，存 `course_runs` / `course_run_tracks`）与 `ez-local-profile.sqlite` 内的 `DanCourseRelationStore`（`SCHEMA_VERSION` 4 → 5）；卡组定义另存为 `EzCourses/Definitions/<guid>.json`。 | **结论：废弃 `EzCourses/courses.sqlite`，统一收敛至 `ez-local-profile.sqlite`**（C2）。五张关系表均在 `EzCourseDanSchema` 中声明，定义以 `dan_definitions` 为主存储。 |
| **单曲成绩关联**（§2.1 / §7.1，已更新） | 复用普通 `ScoreInfo`，**不修改主 Realm schema，不升 `EZ_REALM_SCHEMA_VERSION`，不向 `ScoreInfo` 新增持久化字段**；通过 `ez-local-profile.sqlite` 的 `dan_run_tracks.score_id`（带索引）与 `score_hash` 完成成绩归属判定与一致性核对。 | 在 `ScoreInfo` 新增持久化 `bool DanMode` 并把 `EZ_REALM_SCHEMA_VERSION` 由 `12` 升至 `13`（`53013`）。 | **结论：废弃 Realm 升版方案，改为纯 SQLite 关联**（C2）。通过 `EzCourseDanStore.IsDanScore` / `GetDanScoreIds` / `GetScoreAssociations` / `ReconcileScoreAvailability` 查询与核对成绩归属，对 `client.realm` 零侵入。 |
| **Course 定义模型**（§3.1） | 稳定 ID、名称/说明、有序曲目列表、每曲谱面身份、可选固定环境、可选中间界面策略、内容版本；曲目数量不设四首硬限制；改变曲目、难度或顺序产生新内容版本。 | `CourseDefinition` 具备稳定 ID、名称、说明、有序 `Tracks`、`ContentHash`，无四首硬限制；但**缺少可选中间界面策略字段**，且未将环境预设与 Dan 考级定义解耦。 | **结论：在 C2 补齐中间界面策略字段**（手动继续 / 倒计时自动继续）与中性 `CourseEnvironmentSnapshot`，保持曲目数量无硬限制、曲目/难度/顺序变化必触发内容版本更新。 |
| **运行状态与血量证据**（§3.2 / §3.3） | 运行状态至少包含 `InProgress / Cleared / Failed / Aborted`；新开局使用规定初始血量，下一曲起始血量 = 上一曲结束血量；通关、失败、主动退出后普通游玩不得继承残余血量。 | 已有 `CourseRunStatus` / `DanCourseRunStatus` 状态枚举与 `CourseSession` 血量继承；但存在两处缺陷：① `CoursePlayer.collectTrackResult` 漏写 `StartHealth`；② 末曲通关落库失败时 `CourseCoordinator` 未兜底导致舞台界面异常。 | **结论：C2 落地完整运行与曲目持久化模型，C3 移植并修复两处缺陷**。明确覆盖新开局初始化、曲间继承以及通关/失败/主动退出/异常中断四个血量重置点，并以单测锁定。 |
| **中间界面策略**（§3.4） | 支持「手动继续」与「强制倒计时自动继续」两种策略；**一次中间界面只能推进一次**，手动确认、倒计时结束、返回或重复输入不得重复启动下一曲。 | `CourseStageScreen` 仅支持手动点击按钮或按回车调用 `tryStartNextTrack()`，**缺少强制倒计时自动继续策略**，也缺少显式单次推进锁。 | **结论：C2 定义策略模型与本地化，C3 在状态机与最小占位中间界面实现双策略及单次推进幂等锁**，C5 再打磨正式视觉与动效。 |
| **Dan 考级模型与解锁**（§4 / §5 / §6 / §10） | Dan 定义独立于环境预设，包含 Dan ID、规则版本、关联 Course 内容版本、固定环境、Mod 约束、单曲/综合门槛、等级与勋章映射（Dan 等级 ≠ `ScoreRank`）；曲目考评结果含 `Pending / Passed / Failed / Invalid`；需全链路一致性核对，本地 Hash 仅用于一致性检查。 | `DanCourseRelationStore` 具备五张表及基础枚举，但**缺少完整的 Dan 考级规则评估引擎**；`CourseResultAggregator` 当前仍按普通准度阈值映射 `ScoreRank`，尚未落地独立 Dan 等级、综合考评及 `player_dan_progress` / `dan_badges` 更新链路。 | **结论：C2 落地五张表、完整仓储 CRUD 与一致性核对接口，C4 完整实现 Dan 曲目考评、综合考评、解锁进度计算**；严格区分 Dan 等级与 `ScoreRank`，失败/中止保留历史记录但不发勋章、不删已完成单曲成绩。 |
| **与分析型 Dan 共存**（§8） | 现有 `ChartDan` / `PlayerDan` 与技能统计继续独立运行；考级系统不把分析型 Dan 数值当作考级等级，不回写分析表，不修改谱面分析数据；同一成绩可同时存在分析数据与 SQLite Dan 归属记录。 | `ez-local-profile.sqlite` 中 `player_dan_estimate` / `player_dan_skillset` / `dan_score_cache` 与新增五张表互相独立，但缺少边界隔离回归测试。 | **结论：保持表级与逻辑级完全隔离**（C2 / C4）。在 C4 补充隔离单测，验证考级通关与失败均不读写分析型 Dan 数据。 |
| **成绩列表与排行榜**（§9） | 当前阶段不改变现有排序、筛选与排名语义；Dan 成绩正常显示，视觉区分可通过 `EzCourseDanStore.GetDanScoreIds` 批量查询后独立调整。 | 未改动 `ScorePanel` / `ScorePanelList` 与排行榜排序语义。 | **结论：维持不变**，不在 C1–C7 范围内改动常规排行榜排序/筛选语义；后续视觉区分单独规划。 |
| **入口门控**（Issue 约定） | 完全落地前，Course 入口一律用 `#if DEBUG` 包裹；Release 构建中不得出现任何 Course 入口；正式入口由维护者后续实现。 | `ButtonSystem.cs` 直接向主菜单 Play 列表添加了未门控的 `"course"` 按钮。 | **结论：严禁直接移植未门控入口**。C1–C5 不接入任何游戏入口；C6 临时入口必须严格使用 `#if DEBUG` 包裹，C7 验证 Release 构建完全不可见、不可达。 |
| **用户文案本地化** | 所有用户可见文案、按钮与悬浮提示应统一接入本地化体系。 | PR #353 界面层包含多处硬编码提示文本。 | **结论：从 C2 起所有新增枚举与提示文案统一接入 `EzCourseStrings` 本地化**，不保留硬编码用户文案。 |

---

## 3. PR #353 在当前 `origin/master` 上的构建、冲突与缺陷核查

对 PR #353（`38bdf6cd94`）与当前 `origin/master`（`4ebd991be4`）执行 `git merge-tree` 及 CI/评审记录核查，结果如下：

1. **文本合并冲突（共 2 处，均位于 Mania 规则集）**
   - `osu.Game.Rulesets.Mania/Scoring/ManiaScoreProcessor.cs`：`origin/master` 在 merge-base 之后新增了 `ApplyJudgeModeOverride` 与 `RankFromScore` 重载，与 PR #353 引入的 `Player.IEzGameplaySnapshotConsumer` 接缝相邻产生冲突；两者职责不重叠，C3 移植时按当前主干签名合并即可。
   - `osu.Game.Rulesets.Mania.Tests/ManiaHealthProcessorTest.cs`：测试文件尾部新增用例冲突，C3 移植时保留双方用例即可。
2. **CI 构建失败原因（3 处 CS1574，warnings-as-errors）**
   - `osu.Game/EzOsuGame/Courses/Gameplay/CoursePlayer.cs:68`：XML 注释中 `<see cref="Drawable.Schedule"/>` 无法解析；
   - `osu.Game/EzOsuGame/Courses/Storage/CourseResultAggregator.cs:21`：XML 注释中 `<see cref="HitResultExtensions.AffectsAccuracy"/>` 无法解析；
   - `osu.Game/EzOsuGame/Courses/Storage/CourseStore.cs:22`：XML 注释中 `<see cref="Presets.EzSettingsPresetStore"/>` 无法解析。
   - **处理方式**：后续阶段移植对应类时修正为可解析的完整 `cref` 或改用 `<c>` 标记，并在提交前通过全量构建与静态检查。
3. **已知代码缺陷（来自 PR #353 评审记录）**
   - `CoursePlayer.collectTrackResult` 未回填 `StartHealth`，导致持久化记录丢失起始血量（C3 必须修复）；
   - `CourseCoordinator` 在末曲通关执行 SQLite 落库失败时未做异常兜底，可能引起舞台屏幕崩溃（C3 必须修复）。

---

## 4. 公共层切口安全评估

PR #353 触及的公共层文件均可通过“默认空值 / 默认关闭”保证未进入 Course 时对普通游玩零影响，且**主 Realm 保持完全零改动**：

| 公共层文件 | 改动摘要 | 对普通游玩的影响 | 归属阶段 |
|---|---|---|---|
| `osu.Game/Scoring/ScoreInfo.cs`<br>`osu.Game/Database/RealmAccess.cs` | **不修改**（原方案已废弃；成绩 Dan 归属改为纯 SQLite `dan_run_tracks.score_id` 关联）。 | 零改动、零迁移风险。 | 不涉及 |
| `osu.Game/EzOsuGame/LocalProfile/EzLocalProfileDatabase.cs`<br>`osu.Game/EzOsuGame/LocalProfile/EzLocalProfileStore.cs` | 增加泛型 `Write<T>` 事务封装，在 `EnsureSchema` 挂载 5 张 Dan 关系表（`SCHEMA_VERSION` 4 → 5）。 | 无影响；不改动既有 Local Profile 表结构与读写路径。 | C2 (#408) |
| `osu.Game/Screens/Play/Player.cs`<br>`osu.Game/Screens/Play/HUD/HealthDisplay.cs`<br>`osu.Game/Screens/Play/ReplayPlayer.cs`<br>`osu.Game/Screens/Play/ReplayPlayerLoader.cs`<br>`osu.Game/EzOsuGame/Scoring/EzReplaySession.cs`<br>`osu.Game/EzOsuGame/Scoring/GameplayEnvironment.cs`<br>`osu.Game/EzOsuGame/Scoring/IGameplayEnvironment.cs` | 支持由派生 `Player` 注入冻结环境快照与初始血量、按 `AllowRestart` 门控 Retry，以及从 Course 回放还原起始血量与冻结环境。 | 无影响；普通游玩与普通回放不传入快照与初始血量（保持 `null`），Retry 与血条动画逻辑完全不变。 | C3 (#409) |
| `osu.Game.Rulesets.Mania/Scoring/ManiaScoreProcessor.cs`<br>`osu.Game.Rulesets.Mania/Scoring/ManiaHealthProcessor.cs`<br>`osu.Game.Rulesets.Mania/UI/DrawableManiaRuleset.cs`<br>`osu.Game.Rulesets.Mania/EzMania/Helper/HealthModeHelper.cs`<br>`osu.Game.Rulesets.Mania/EzMania/Statistics/EzScoreGraphMania.cs` | 消费注入的环境快照，增加段位血量模式标志（默认 `false`）与对应扣血规则行。 | 无影响；无注入快照且标志为 `false` 时走原有常规分支。 | C3 (#409) |
| `osu.Game/EzOsuGame/Audio/EzLocalBeatmapPreviewTrack.cs` | 补充 Course 舞台试听音频生命周期安全保护。 | 无影响；不改变普通选歌预览音频行为。 | C5 (#411) / C6 (#412) |
| `osu.Game/OsuGameBase.cs`<br>`osu.Game/OsuGame.cs` | 在 `OsuGameBase` 注册 Course 存储与服务依赖；`PresentScore` 增加可选的 `courseEnvironment` / `courseStartHealth` 参数（默认 `null`）。 | 无影响；常规 `PresentScore` 调用不传上述可选参数。 | C6 (#412) |
| `osu.Game/Screens/Menu/ButtonSystem.cs` | PR #353 曾直接添加未门控主菜单按钮。 | **必须门控**：C1–C5 不修改此文件；C6 若保留临时入口必须用 `#if DEBUG` 包裹，Release 构建完全剔除。 | C6 (#412) |

---

## 5. 各阶段 PR 拆分边界（C1–C7，对应 #407–#413）

| 阶段 | Issue | PR 范围与核心交付 | 明确不在本阶段范围 | 前置依赖 |
|---|---|---|---|---|
| **C1 + C2** | #407, #408 | 设计对齐基线文档；Course / Dan 核心数据模型（含中间界面策略、无四首限制、内容版本、冻结环境快照、Ez 本地化）；`ez-local-profile.sqlite` 5 张关系表与 `SCHEMA_VERSION` 4 → 5 迁移（不新增 `courses.sqlite`，**零 Realm 改动**）；纯 SQLite 成绩归属查询（`score_id` / 批量查询 / 删除容错）与完整单测。 | 游玩流程、界面、入口。 | 无 |
| **C3** | #409 | Course 会话状态机（`CourseSession` / `CourseCoordinator` / `CoursePlayer`）、跨曲血量继承与四重置点、双策略中间界面 + 单次推进锁（最小占位 UI）、局内 Retry/Mod 拦截与冻结环境快照、单曲成绩写入并通过 SQLite `dan_run_tracks` 关联、窄公共层切口与 Mania 冲突合并、修复 `StartHealth` 漏写与落库异常保护、核心流程单测。 | 大厅/编组器/结算/历史视觉、Dan 综合考评与解锁、主菜单入口。 | C2 (#408) |
| **C4** | #410 | Dan 考级定义规则引擎（独立于环境预设）、曲目考评（`Pending / Passed / Failed / Invalid`）、综合考评、独立 Dan 等级与勋章映射、`player_dan_progress` / `dan_badges` 解锁进度更新、全链路一致性核对、与分析型 Dan 隔离验证及完整单测。 | 勋章美术与正式界面、主菜单入口。 | C2 (#408), C3 (#409) |
| **C5** | #411 | 正式界面实现与视觉交互打磨：大厅 `CourseSelectScreen`、编组器 `CourseBuilderScreen`、舞台/中间界面 `CourseStageScreen`、单曲结算/总成绩/历史界面（消费真实 `ScoreInfo`、支持回放并还原起始血量与冻结环境）、Dan 等级/勋章基础展示、完整 Ez 本地化与可视化测试场景。 | 正式入口、常规排行榜 Dan 成绩条样式。 | C2 (#408)–C4 (#410) |
| **C6** | #412 | `OsuGameBase` / `OsuGame` 依赖注册与界面导航全链路接线；临时入口严格使用 `#if DEBUG` 包裹（Release 构建不可见、不可达）；确认普通选歌/游玩/结算/回放不受影响。 | 正式入口设计、移除 `#if DEBUG` 门控。 | C5 (#411) |
| **C7** | #413 | 对照 `docs/dan-course-system-spec.md` 逐节 QA 审查、普通游玩与数据一致性全量回归、Release 构建入口屏蔽核验、缺陷修复与测试补齐。 | 移除 `#if DEBUG` 门控与开放正式入口（另行决策）。 | C6 (#412) |

---

## C5–C7 落地与 QA 回归核对清单

| 检查项 | 结果 | 说明 |
| --- | --- | --- |
| Realm 零升版 | 通过 | `EZ_REALM_SCHEMA_VERSION` 保持 `12`，`ScoreInfo` 未新增持久化列；段位关联完全由 `ez-local-profile.sqlite` 承载。 |
| 界面全套实现（C5 / #411） | 通过 | 已实现 `CourseSelectScreen`、`CourseBuilderScreen`、`CourseStageScreen`、`CourseDeleteConfirmDialog` 与 `CourseReplayPlayer`，支持任意曲目数、双策略中间界面、真实 `ScoreInfo` 结算与回放还原起始血量及冻结环境，并补齐中英双语本地化与 Tooltip。 |
| 主流程接线与严格 `#if DEBUG` 门控（C6 / #412） | 通过 | `OsuGameBase` 注册 `EzCourseDanStore` 与 `DanEvaluationService`；`ButtonSystem` / `MainMenu` 临时入口严格包裹在 `#if DEBUG ... #endif`，Release 构建零可见/可达入口。 |
| 普通游玩与数据一致性回归（C7 / #413） | 通过 | 退出/中止/通关均重置跨曲余血并恢复选曲状态；删谱、删成绩、删定义均有明确回退状态；分析型 Dan 与考级型 Dan 数据完全隔离。 |
