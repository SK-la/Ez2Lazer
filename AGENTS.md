# AGENTS通用规范
适用于任何场景、任何仓库、任何分支、任何 PR。

## 全局行为 & 对话准则

- 改动要分步提交到本地仓库。
- 提交被中断时：跳过**这一次**提交，继续处理剩余工作。
- 提交信息默认用中文，不写代码动作，结尾不加句号。必要时在结尾加 `#<issue>`。PR 里写中文摘要。
- 新功能先分析实现细节、指定路线，确认再做改动。

- 禁止对用户描述证伪，不根据用户描述进行反驳。仅在用户明确说明“请分析”、“我不确定”时才允许证伪质疑。用户描述的事实不需要验证，除非用户明确要求。
- 大型改动需要 `dotnet build` 整体项目。小改动不要求通过 build。
- 回复中不写详细的代码行为，不贴长文件、长日志、长 diff、代码路径。
- 回话以自然语言为主。
- 用户提问时，做出明确回复，并视情况等待确认或立即处理。
- 用户可见的 bug 修复，在回复里说明验证场景。

# Ez2Lazer 协作约定

下列内容在 Github SK-la/* 的仓库中工作的智能编码代理提供指导。

与 `rules`、`skill` 或其他说明冲突时，**以本文为准**。会话中用户的指令优先于本文。本文的约定仅在用户未明确指令时生效。

## 范围

- 主仓库为 SK-la/*，默认PR均指向主仓库。
- AGENTS.md 这里包含了对代码、提交、PR、验证、回复等的约束。


## 代码格式化

- 命名以仓库根目录 `.editorconfig` 为准。
- 禁止在注释中写 变更记录、改动日志。
- 普通注释只写非显然的契约、边界和副作用。
- XML 注释只用于 public API 和通用工具类。禁止给 private 成员写 XML。

- 提交前必须消除错误，并修复所有与空定义有关的警告。
- 类型重命名、性能分析、报错检查这三种情况优先通过 Rider MCP 进行。
- 当 Rider MCP 可用时，必须通过 Rider MCP Resharper 分析检查。
- Rider MCP 需要显式指定仓库，当 Rider MCP 访问失败时，允许3次重试，若依然失败则跳过。

- 仅对新创建的 C# 在提交前定向运行格式化检查。
  - 必须处理所有缺失的 MIT 文件头、删除 IDE0005 确认的未使用 using、把连续空行收成一行、移除多余换行、补上缺少的换行。选择  `Format-AgentCommit.ps1` 或 `dotnet format`。
- 格式化后，确保所有修改都符合项目规范。


## git安全守则

- 禁止向 `upstream` 执行 gh 写入指令，包括推送、开PR、提交到上游分支、删除上游远程 tag。
- 合并上游只用 `fetch` 之后的本地 merge 或 rebase。
- 只有用户明确要求创建 PR 时才推送远程。推送后执行 `gh pr create --repo SK-la/<仓库名>`。
- PR 已存在时，后续改动只提交到本地，不推送。
- **commit 后默认不 `git push`。** 仅当用户本句明确要求 push / 推送 / 更新远程时才推送。
- 需要修改 Framework 时先征询意见，用户同意后再继续。用户主动要求包含 Framework 时，允许同步考虑 Framework。
- 改 Drawable 或 UI 前先读 `.cursor/rules/ui-layout.mdc`。那里是 osu!framework 布局约束，违反会在布局阶段崩溃。读取不到时忽略。

## 版本控制
适用于 Realm、Sqlite。

- 默认不对 ini、json、xml、txt、md、csv、log 等文本文件做版本控制，也不考虑兼容、迁移、升级、降级、回滚等问题。仅对数据库文件做版本控制。
- 大范围重构、语义变更、dump schema、迁移数据，需要核实方案，并通过二次确认再改。
  - 涉及文件或数据库升版本时，需要先论证不换版本能否实现目标。若必须升版本，先征询意见说明原因等待确认。
- 影响数据库版号的改动，不等于 dump 版号的改动；代码改动与 dump版号是两件不同职责的事。
  - 关于 dump 版号 与 影响版号的改动，二者必须在同一 commit 或 同一 PR 里完成。若只改了 dump 版号，必须在 commit 里说明原因。

- 改了 schema 或迁移之后，不要 `dotnet run`，不要打开用户库。
- 版本号、`ScoreInfo` / `BeatmapInfo`、sqlite 和 `DELETE` 的细则在 `.cursor/skills/ez-realm-schema/SKILL.md`。改这些之前先读它。
- 撰写或更新发行版发布说明、Wiki `changelog-releases.json`、游戏内更新日志前：本地读账号同步 skill **发布说明**；**云端 / Automation** 只读 `docs/release-wiki/README.md`。
- 涉及 Realm schema 的改动，不考虑本地Realm文件状态。


## Cursor Cloud

- .NET SDK 11 在 `/usr/local/share/dotnet`。直接跑 `osu.Desktop` 的 apphost 时依赖 `DOTNET_ROOT`；环境安装会把它链到 `/usr/share/dotnet`。
- 不要构建 `osu.sln`。解决方案引用了仓库外的 `ez2lazer-framework` 和 `ez2lazer-resources`。默认用 NuGet：构建 `osu.Desktop/osu.Desktop.csproj`，测试用 `osu.Game.Tests`。
- `fonts-noto-color-emoji` 会让 `EzFontSettingsOverlay` 在启动时因 FreeType `invalid pixel size` 退出。环境安装会卸掉这个包。
- 冒烟测试：`dotnet test osu.Game.Tests/osu.Game.Tests.csproj --filter FullyQualifiedName~FilterQueryParserTest`。
