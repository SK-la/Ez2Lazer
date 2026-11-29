# Ez2Lazer Release / 游戏内更新日志格式

游戏内更新日志**数据源**为 [GitHub Wiki](https://github.com/SK-la/Ez2Lazer/wiki) 上的 **`changelog-releases.json`**（`raw.githubusercontent.com/wiki/...`），不依赖 GitHub Releases REST API。

Release 网页 Description 可与 Wiki 对齐（见 [release-notes.md](./release-notes.md)、[automation-contract.md](./automation-contract.md)）。

正文在游戏内按 **Markdown 原样** 显示，不做 `add` / `fix` / `misc` 类型解析。

## Wiki 清单（维护者）

- 在 Wiki 仓编辑 **`changelog-releases.json`**（与 `locale-pages.json` 同级；[raw 示例](https://raw.githubusercontent.com/wiki/SK-la/Ez2Lazer/changelog-releases.json)）。
- 结构见 [changelog-releases.example.json](./changelog-releases.example.json)。
- 每条 `releases[]` 至少：`tag_name`、`body`（含 `## zh` / `## en`）、`published_at`（ISO 8601）。

## 语言切换

- `## zh` / `## en`：两套完整正文，小写、单独一行。
- **zh / zh_hant** → `## zh`；**其余语言** → `## en`。
- `## zh` 之前的段落两种语言界面都会显示。

## 推荐排版

- `#` / `##` / `###`、`-` 列表、emoji、图片链接可用。
- **PR 与作者写在对应条目上**；**不要**「Merged PRs」汇总段。
- 游戏内不解析 `<details>` / HTML，勿依赖折叠块。

## 旧标记

- `<!-- ez-changelog-format: 1 -->` 可删可留；游戏会忽略。

## 网络与缓存

- 客户端优先拉 Wiki raw manifest；成功则缓存到本地 `EzData/github-changelog-releases.json`。
- 拉取失败且有本地缓存时继续展示缓存。

撰写规则详见 [release-notes.md](./release-notes.md)。