# Release ↔ Wiki 同步（Cursor Automation 契约）

多仓库复用：复制 **`docs/release-wiki/`**，改 **Instance configuration**，按 [cursor-automations.md](./cursor-automations.md) 复制两条 Cursor Automations（非 GitHub Actions）。

配对自动化：

| ID | 触发 | 做什么 |
|----|------|--------|
| **A** | tag push → **`wiki-automation-kick.yml` 成功**（与 auto-release 并行） | Wiki 功能页 + `changelog-releases.json` |
| **B** | 发版 **workflow run success** | Release Description = manifest 中该 tag 的 `body` |

## 执行前必读（云端）

按 [README.md](./README.md) 阅读顺序先读 **release-notes.md**、**changelog-format.md**，再执行本节 A 或 B。

Automation 固定引用：

```text
Read docs/release-wiki/README.md and follow the cloud read order; then execute Automation A or B below.
```

---

## Instance configuration（按仓库修改）

```yaml
main_repo: SK-la/Ez2Lazer
default_branch: master
wiki_repo: SK-la/Ez2Lazer.wiki
release_tag_pattern: '*.*.*-ez2lazer'
release_tag_sort_pattern: '*.*.*-ez2lazer'
release_workflow_name: 'Auto Release CL (x64 + arm64, 3 platform manual build + package + release)'
changelog_manifest_filename: changelog-releases.json
docs_root: docs/release-wiki
changelog_format_doc: docs/release-wiki/changelog-format.md
release_notes_doc: docs/release-wiki/release-notes.md
changelog_manifest_example: docs/release-wiki/changelog-releases.example.json
contract_doc_path: docs/release-wiki/automation-contract.md
user_visible_path_globs:
  - osu.Game/EzOsuGame/**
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
release_html_url_template: 'https://github.com/SK-la/Ez2Lazer/releases/tag/{tag}'
wiki_manifest_raw_url_template: 'https://raw.githubusercontent.com/wiki/SK-la/Ez2Lazer/changelog-releases.json'
```

---

## Automation A — Wiki on tag

解析 **Instance configuration**，并遵守 **release-notes.md** / **changelog-format.md**。

1. 当前 tag `T`；不匹配 `release_tag_pattern` 则结束。
2. 上一 tag `P`（`release_tag_sort_pattern` 排序后的前一枚）。
3. `git log` / `git diff` `P..T` + 已合并 PR。
4. 仅 `user_visible_path_globs` / `wiki_page_hints` 相关则改 Wiki 功能页。
5. 编辑 `wiki_repo` 的 `changelog_manifest_filename`：新增或更新 `tag_name == T` 的条目；`body` 含 `## zh` / `## en`；格式见 changelog-format / example。
6. Push `wiki_repo`；汇报变更与 raw URL。

不等待发版 CI。

---

## Automation B — Release body after CI

同上先读 release-notes / changelog-format。

1. 从 **workflow run completed** 得 tag `T`。
2. `release_workflow_name` 对该 run **success**。
3. 拉 `wiki_manifest_raw_url_template`，找 `tag_name == T`；无则有限重试后失败（禁止另写文案）。
4. `gh release view T` 已存在后，将 manifest `body` 原样写入 Release Description。

**真源**：Wiki manifest；Release 镜像。

---

## 凭据与编辑器

| 用途 | 建议 |
|------|------|
| Wiki push | PAT，`contents: write` on `wiki_repo` |
| Release edit | GitHub 集成或 PAT |
| A | workflow run `wiki-automation-kick.yml` success（仅 tag 会跑该 workflow） |
| B | workflow run **`auto-release.yml`** success（Cursor 触发器用文件名；契约里 `release_workflow_name` 供 Agent 核对 run） |

## 复制到新仓库

- [ ] 复制 `docs/release-wiki/`
- [ ] 改 Instance YAML
- [ ] Duplicate 两条 Automations
- [ ] Wiki 密钥
- [ ] 默认分支已包含本目录后再启用