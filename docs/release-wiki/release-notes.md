# Ez2Lazer 发布说明（发行版 / 游戏内）

本地 Cursor 仍可使用账号同步 skill **发布说明**；**云端只读本文件**。

## 真源

| 渠道 | 作用 | 维护位置 |
|------|------|----------|
| **Wiki `changelog-releases.json`** | **游戏内**更新日志 | [Ez2Lazer Wiki](https://github.com/SK-la/Ez2Lazer/wiki) |
| GitHub Release **Description** | 下载页读者（与 Wiki 对齐） | Releases |
| 本目录 `changelog-format.md` | manifest 格式 | 主仓库 |
| Wiki [发布说明规范（中文）](https://github.com/SK-la/Ez2Lazer/wiki/%E5%8F%91%E5%B8%83%E8%AF%B4%E6%98%8E%E8%A7%84%E8%8C%83-%E4%B8%AD%E6%96%87) | 用语习惯 | Wiki |

客户端展示 **Wiki JSON 的 `body`**。只改 Release、不改 Wiki → 游戏内不变。

Raw：`https://raw.githubusercontent.com/wiki/SK-la/Ez2Lazer/changelog-releases.json`

## 自动化维护（tag 发版）

经 [automation-contract.md](./automation-contract.md) 的 **Automation A** 在 tag push 时写入 Wiki manifest（及按需改功能页）；**Automation B** 在发版 CI 成功后把同一 `body` 写入 Release Description。二者之外不要在 `auto-release` job 里用 shell 生成 changelog。

## 禁止

- 不要把「只改 GitHub Release Description」当作游戏内已更新。
- 不要用 `api.github.com/.../releases` 作为游戏内数据源（旧客户端除外）。
- **不要**写「合并的 PR / Merged PRs」等单独汇总段。

## Wiki 清单结构

根对象含 `releases` 数组。每条至少：

- `tag_name`：如 `2026.1122.0-ez2lazer`
- `body`：Markdown，**必须**含 `## zh` 与 `## en`（小写、单独一行）
- `published_at`：ISO 8601 UTC
- 建议：`prerelease`、`html_url`

示例：[changelog-releases.example.json](./changelog-releases.example.json)。JSON 内 `body` 用 `\n` 转义；保存前校验 JSON。

新发版在 `releases` 中**新增一条**（或更新同 tag）；客户端按 `published_at` 排序。

## 条目与 PR / 作者（必守）

- **禁止**单独开「合并的 PR」「Merged PRs」等**汇总段**；已在正文写过的 PR **不要**再列一遍。
- 每条功能 / 修复在**该条目**上标明 PR 与作者。
- **推荐（中文）**：`- 描述文字（#312 @贡献者）`；多 PR：`- 描述（#311 @a、#312 @b）`。
- **推荐（英文）**：`- Description (#312 @contributor)`。
- 有 PR 则**只出现一次**。

## 推荐发版流程

1. 打 tag → 发版 CI 出包。
2. **Automation A**（或人工）在 Wiki 更新 `changelog-releases.json` 与功能页。
3. **Automation B**（或人工）将 manifest `body` 写入 GitHub Release。
4. 核对 raw URL；游戏内打开更新日志应见新 tag。

## Agent 输出约定

- 可贴入 JSON 的 `body`（zh/en + 转义提醒）。
- 每条列表项带 `#PR @作者`；不要「合并的 PR」附录。
- 给出 `tag_name`、`published_at`、`html_url`。
- 明确 Wiki manifest 为游戏内真源。

## 旧客户端

未含 Wiki manifest 的版本仍可能用 Releases API；新流程以 Wiki 为准长期维护即可。