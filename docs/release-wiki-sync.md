# Release ↔ Wiki 同步（Cursor Automation 契约）

多仓库复用：把本文件复制到目标仓库的 **`docs/release-wiki-sync.md`**（建议路径固定，便于 Automation 引用），只改 **Instance configuration**，再在 Cursor Automations 里**复制**两条自动化并改 Git 仓库范围与触发。

配对自动化（名称可自定义，逻辑固定）：

| ID | 触发 | 做什么 |
|----|------|--------|
| **A** | 发布 **tag push**（与发版 CI 同时，不等待构建） | 更新 Wiki 正文 + manifest |
| **B** | 发版 **CI checks 全部 success** | 将 GitHub Release Description 设为 manifest 中该 tag 的 `body` |

Automation 指令里写死读本文件路径：**`docs/release-wiki-sync.md`**（随仓库切换，不改 prompt 正文）。

---

## Instance configuration（按仓库修改）

```yaml
# 主仓库 owner/name
main_repo: SK-la/Ez2Lazer

# 检出分支（tag 所在历史通常在此分支）
default_branch: master

# GitHub Wiki 独立仓（多数为 <main_repo>.wiki）
wiki_repo: SK-la/Ez2Lazer.wiki

# 触发 Automation A 的 tag 规则（semver 后缀等）
release_tag_pattern: '*.*.*-ez2lazer'

# 计算「上一版」时只在匹配此前缀/模式的 tag 里排序
release_tag_sort_pattern: '*.*.*-ez2lazer'

# 发版 CI workflow 显示名称（Automation B 在编辑器里过滤用）
release_workflow_name: 'Auto Release CL (x64 + arm64, 3 platform manual build + package + release)'

# Wiki 上清单文件名（游戏/产品若不同，只改这里）
changelog_manifest_filename: changelog-releases.json

# 主仓内 manifest 格式说明（可选，不存在则读本文件内链）
changelog_format_doc: docs/EZ_CHANGELOG_RELEASE_FORMAT.md
changelog_manifest_example: docs/changelog-releases.example.json

# 契约文件路径（Automation 读取；换路径时同步改 Automation 一句引用）
contract_doc_path: docs/release-wiki-sync.md

# 差分范围：认定「可能需改 Wiki 功能页」的路径 glob（每行一个）
user_visible_path_globs:
  - osu.Game/EzOsuGame/**

# 功能 Wiki 页地图（path glob 或关键词 → Wiki 页 slug，按需增删）
wiki_page_hints:
  - match: 'Settings|Bindable|EzSettings'
    pages: ['游戏设置-中文', 'Game-Settings-English']
  - match: 'SongSelect|Filter'
    pages: ['选歌界面-中文', 'Song-Select-English']
  - match: 'Skin|EzSkin'
    pages: ['Skin-系统-中文', 'Skin-System-English']
  - match: 'Mod|EzMod'
    pages: ['Mod-系统-中文', 'Mod-System-English']
  - match: 'Hud|HUD|EzHud'
    pages: ['HUD-组件-中文', 'HUD-Widgets-English']
  - match: 'Editor'
    pages: ['编辑器-中文', 'Editor-English']

# Release 页 URL 模板（{tag} 替换为当前 tag）
release_html_url_template: 'https://github.com/SK-la/Ez2Lazer/releases/tag/{tag}'

# manifest raw（Automation B 拉取）
wiki_manifest_raw_url_template: 'https://raw.githubusercontent.com/wiki/SK-la/Ez2Lazer/changelog-releases.json'
```

其他仓库：只改 YAML 块里与产品相关的项；两条 Automation 的**自然语言指令可完全复用**（仅改 `gitConfig.repo` 与触发范围）。

---

## Automation A — Wiki on tag（指令正文）

执行前读取 **`docs/release-wiki-sync.md`**（或配置项 `contract_doc_path`），解析 **Instance configuration** YAML。

1. **解析当前 tag** `T`（来自触发上下文）。若不匹配 `release_tag_pattern` 则静默结束。
2. **上一 tag** `P`：在 `main_repo` 上按版本排序列出匹配 `release_tag_sort_pattern` 的 tag，取 `T` 的前一枚；若无上一 tag，用首个 tag 或仅统计 `T` 单次提交范围（记录假设）。
3. **收集变更**：`git log P..T`、`git diff P..T`；并用 `gh` 列举区间内已合并 PR（标题、body、标签、作者）。
4. **过滤**：仅 `user_visible_path_globs`（及 `wiki_page_hints` 关键词）相关的用户可见变更才改 Wiki 功能页；纯测试、CI、上游同步、无玩家影响的 refactor → 不改功能页。
5. **功能页**：按 `wiki_page_hints` 更新对应 Wiki `.md`（中英分页则都检查）；无匹配则不改功能页。
6. **发布说明 manifest**：在 `wiki_repo` 编辑 `changelog_manifest_filename`：
   - 若已有 `tag_name == T` 则更新该条，否则在 `releases` 数组**头部**新增；
   - 字段：`tag_name`、`body`（必含 `## zh` / `## en` 独立一行）、`published_at`（UTC ISO 8601）、`prerelease`（按需）、`html_url`（`release_html_url_template` 替换 `{tag}`）；
   - 正文格式优先读 `changelog_format_doc` / `changelog_manifest_example`；
   - 每条列表项标注 `(#PR @author)`，**禁止**单独「合并的 PR / Merged PRs」汇总段。
7. **推送**：commit 并 push 到 `wiki_repo`（需 Wiki 写权限凭据）。
8. **汇报**：变更的 Wiki 页、manifest 状态、manifest raw URL；失败时说明凭据或 JSON 错误。

不要等待发版 CI；与打 tag 并行。

---

## Automation B — Release body after CI（指令正文）

同样读取 **`docs/release-wiki-sync.md`** 的 Instance configuration。

1. 从 checks completed 上下文得到 tag `T`。无法解析则失败并说明。
2. 确认 `release_workflow_name` 对应该 commit 且 conclusion 为 **success**。
3. 拉取 `wiki_manifest_raw_url_template`，在 `releases[]` 找 `tag_name == T`。
4. 找不到：有限次重试；仍无则失败（「Wiki manifest 未就绪」），**禁止**另写 Release 文案。
5. 确认 `gh release view T` 在 `main_repo` 已存在。
6. 将 manifest `body` **原样**写入 Release Description；与 Wiki 一致。
7. 汇报 Release URL 与对齐状态。

**真源**：Wiki manifest；Release 仅镜像。

---

## 凭据与编辑器内配置

| 用途 | 建议 |
|------|------|
| Wiki push | PAT / App，`contents: write` on `wiki_repo` |
| Release edit | Cursor GitHub 集成或同一 PAT |
| Automation A | Git **tag push**，`main_repo` + tag 过滤 |
| Automation B | Git **checks completed**，过滤 `release_workflow_name` + success |

---

## 复制到新仓库

- [ ] 复制 `docs/release-wiki-sync.md` 并改 Instance YAML
- [ ] 在 Automations 中复制两条 automation，改 `gitConfig.repo` 与触发
- [ ] 配置 Wiki 密钥
- [ ] 合并本文件到默认分支后再启用（Automation 只读已提交契约）