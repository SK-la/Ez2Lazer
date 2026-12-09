# BMS Backbeat 接入计划

## 目标与边界

让 BMS 规则集直接读取 Backbeat 已安装的本地曲库。数据库只读；不接入 Backbeat 网络 API，不修改或迁移 Backbeat schema；游玩时不把谱面解压到临时文件。

曲库入口放在 BMS 专用选曲界面，并与现有本地 BMS 曲库分开切换。本地扫描、同步和索引流程不接管 Backbeat 数据。

## 一、主项目增强

1. 为文件谱面和 Backbeat bundle 建立统一的谱面来源引用与稳定身份，保留各自的资源解析方式。
2. 让 `BMSWorkingBeatmap` 从流解码 Backbeat 谱面；以资源适配器按 bundle 查找音频、背景图等资源，并缓存已解压谱面数据。
3. 在 BMS 专用选曲界面提供 Local / Backbeat 独立切换。Backbeat 来源支持分页、搜索、难度表、packs 和 courses；选择、预览和启动均直接读取本地 store。
4. 启动 Backbeat 谱面时创建无文件、无 BeatmapSet 的 Realm `BeatmapInfo` 锚点，使标准成绩和回放流程可以使用稳定的 Backbeat 身份。
5. 保持文件曲库原有行为，并为 SQLite 映射、资源读取、流解码、身份映射和成绩锚点添加测试。

## 二、系统接入

1. 在 BMS 设置中选择 Backbeat store 目录，并验证其中存在可读取的 `backbeat.db`。
2. 增加只读 SQLite repository，检查必要表结构并读取 revision、bundle、压缩谱面、资源映射、难度表、packs 和 courses。
3. 依据 chart SHA-256 读取 gzip 数据；资源通过 Backbeat 的 asset SHA 路径或数据库内联数据打开。所有查询参数化，不写入 store。
4. 用 Backbeat revision 判断曲库是否需要刷新。Backbeat 记录不送入本地文件扫描器或 `BMSOsuLibrarySynchronizer`。
5. 使用临时 SQLite 数据库测试映射与只读行为，不访问或修改用户实际安装的 Backbeat 库。

## 验收标准

- 可配置本地 store，并在专用选曲界面切换 Local / Backbeat。
- Backbeat 谱面、音频和图像资源可经内存流加载；游玩路径不落盘解压 chart。
- 搜索、分页、难度表、packs、courses、成绩与回放入口保持可用。
- SQLite 始终只读；Backbeat 曲目不被本地 BMS 文件同步清理。
- BMS 项目构建通过，相关存储与流加载测试通过。
