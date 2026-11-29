# 发布说明与 Wiki 同步

本目录为 **仓库内真源**，供人阅、供 **云端 Cursor Automation** 检出后读取。

云端无法访问 `.cursor/skills`、账号同步 skill（`~/.cursor/skills/发布说明/`）或本地 exclude 下的 `.cursor/**`；Automation 与发版 Agent **只读本文件夹**。

## 阅读顺序（Automation / Cloud Agent）

| 顺序 | 文件 | 用途 |
|------|------|------|
| 1 | [automation-contract.md](./automation-contract.md) | Instance YAML、Automation A/B 步骤 |
| 2 | [release-notes.md](./release-notes.md) | 发布说明撰写、真源、禁止项 |
| 3 | [changelog-format.md](./changelog-format.md) | Wiki manifest、游戏内语言与排版 |
| 4 | [changelog-releases.example.json](./changelog-releases.example.json) | JSON 结构样例 |

复制到新仓库时：整目录 `docs/release-wiki/` 拷走，改 `automation-contract.md` 内 **Instance configuration** 即可。

## Automation 一句引用（可复制）

```text
Read docs/release-wiki/README.md and follow the cloud read order; then execute Automation A or B in automation-contract.md as triggered.
```