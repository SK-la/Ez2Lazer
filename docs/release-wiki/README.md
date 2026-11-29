# 发布说明与 Wiki 同步

本目录为 **仓库内真源**，供人阅、供 **云端 Cursor Automation** 与 **GitHub Actions** 读取。

## 默认执行（无需操作 Automations）

| 时机 | GitHub Actions | 作用 |
|------|----------------|------|
| push `*.*.*-ez2lazer` tag | [release-wiki-sync-on-tag.yml](../../.github/workflows/release-wiki-sync-on-tag.yml) | 起草并 push Wiki `changelog-releases.json` |
| `auto-release` 成功 | [release-wiki-sync-after-release.yml](../../.github/workflows/release-wiki-sync-after-release.yml) | Release Description = Wiki manifest |

脚本：`scripts/release-wiki/`。仓库需配置 secret **`WIKI_SYNC_TOKEN`**（对 `SK-la/Ez2Lazer.wiki` 可写；可与发版 PAT 相同）。

**Cursor Automations**（可选）：同契约润色 Wiki 功能页与发布说明正文；prompt 见下方。

## 阅读顺序（Automation / Cloud Agent）

| 顺序 | 文件 | 用途 |
|------|------|------|
| 1 | [automation-contract.md](./automation-contract.md) | Instance YAML、Automation A/B |
| 2 | [release-notes.md](./release-notes.md) | 发布说明规则 |
| 3 | [changelog-format.md](./changelog-format.md) | manifest 与游戏内展示 |
| 4 | [changelog-releases.example.json](./changelog-releases.example.json) | JSON 样例 |

## Automation 一句引用

```text
Read docs/release-wiki/README.md and follow the cloud read order; then execute Automation A or B in automation-contract.md as triggered.
```

复制到新仓库：拷 `docs/release-wiki/` + `scripts/release-wiki/` + 两条 workflow，改 Instance YAML。