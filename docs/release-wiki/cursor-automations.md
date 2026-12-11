# Cursor Automations（两条，照抄即可）

**真源执行面是 Cursor Automation**，不是 GitHub Actions。Agent 代配：你只需在 Automations 里 **Save**（各点一次），不必自己写 prompt。

Agent 通过 **Automations 编辑器预填** 打开两条；你只需各 **Save** 一次。

## Save 前仅确认（若编辑器未自动带入）

| 项 | 值 |
|----|-----|
| Cloud Agent | 开 |
| Wiki 写权限（A） | Secrets 里已有 PAT，或绑定与 Bugbot 相同的 GitHub 集成且含 wiki push 范围 |
| 主仓 Release 写权限（B） | 与 Bugbot 相同的 GitHub 集成且含 `contents: write`，或 Automation 密钥里主仓 PAT |
| `master` 上已有 `docs/release-wiki/` | 否则云端读不到契约 |

---

## 共用

**共用一句 prompt（两条里各拼在末尾）**：

```text
Read docs/release-wiki/README.md and follow the cloud read order. Obey release-notes.md and changelog-format.md. Then execute the matching section (A or B) in docs/release-wiki/automation-contract.md on the checked-out repo.
```

---

## Automation 1 — Wiki on tag（A）

| 字段 | 填写 |
|------|------|
| **名称** | `Ez2Lazer · Wiki on tag` |
| **说明** | tag 后与发版并行，更新 Wiki 与 changelog manifest |
| **触发** | Git → **Workflow run completed**（不是 Push to branch）→ `SK-la/Ez2Lazer` → workflow **`wiki-automation-kick.yml`** → Success。该 workflow **仅在 tag** `*.*.*-ez2lazer` push 时运行（见 `.github/workflows/wiki-automation-kick.yml`），与 auto-release 并行。 |
| **工具** | GitHub（必选）；已连 MCP 则加 GitHub MCP |
| **指令** | 共用 prompt +「Execute **Automation A — Wiki on tag** only. Push wiki_repo per Instance configuration in automation-contract.md. Do not run B.» |

---

## Automation 2 — Release body after CI（B）

| 字段 | 填写 |
|------|------|
| **名称** | `Ez2Lazer · Release body after CI` |
| **说明** | auto-release 成功后，Release 说明 = Wiki manifest |
| **触发** | Git → **Workflow run completed** → `SK-la/Ez2Lazer` → workflow **`auto-release.yml`** → **Success only**（与 A 相同，用 **文件名** 过滤；YAML 里的 `name:` 显示名不可靠） |
| **工具** | GitHub |
| **指令** | 共用 prompt +「Execute **Automation B — Release body after CI** only. Mirror manifest body; do not invent release notes.» |

---

## 复制到其他仓库

1. 复制 `docs/release-wiki/`
2. Duplicate 两条 Automation，改仓库与 Instance YAML
3. 触发过滤改为该仓库 tag / workflow 名

## 排错（A 有跑、B 不动）

| 现象 | 优先查 |
|------|--------|
| B 在 Automations 历史里**完全没有**新 run | 触发 workflow 是否仍为 YAML **`name:` 长标题**；改成 **`auto-release.yml`** 后 Save |
| B 有 run 但失败 | run 日志是否 manifest 缺 tag（少见，A 通常更早结束）、或 `gh release edit` 403（主仓写权限） |
| Release 页空、Wiki manifest 已有 body | 多半是 B 未触发；手动跑一次 B 或改触发后重跑最近一次 `auto-release` success |

## 维护

规则变更只改 `docs/release-wiki/` 内 md/json；**Automation prompt 保持共用那句不变**。