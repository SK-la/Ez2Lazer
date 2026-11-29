# 发布说明与 Wiki 同步

本目录供人与 **云端 Cursor Automation** 读取（不可依赖 `.cursor/skills`）。

**执行面**：两条 Automation，规格见 [cursor-automations.md](./cursor-automations.md)。

Cursor **没有**「仅 tag push」触发器；Automation A 绑定 workflow **`wiki-automation-kick.yml`**（仓库内仅在 tag push 时运行）。

## 阅读顺序（Cloud Agent）

| 顺序 | 文件 |
|------|------|
| 1 | [automation-contract.md](./automation-contract.md) |
| 2 | [release-notes.md](./release-notes.md) |
| 3 | [changelog-format.md](./changelog-format.md) |
| 4 | [changelog-releases.example.json](./changelog-releases.example.json) |

## Automation 一句引用

```text
Read docs/release-wiki/README.md and follow the cloud read order; then execute Automation A or B in automation-contract.md as triggered.
```

复制到新仓库：拷整个 `docs/release-wiki/`，按 [cursor-automations.md](./cursor-automations.md) 复制两条 Automation。