# 字体 API 与使用约定

本文记录当前字体系统的可用入口和迁移边界。字体调用**尚未全项目统一**：普通 UI 大多通过 `OsuFont`，判定、Combo 和归类后的局内纯文字使用
`EzGameplayFont`；皮肤字形、Argon 位图字形和少量独立字体仍使用各自的 lookup store。新代码按本文选择入口，不要为了统一而把专用字形系统改成普通文本字体。

当前仍保留 `Typeface` 到已注册字体 family 的映射。玩家在字体面板修改的配置写入设置，并在**下次启动时**由字体 bootstrap
注册和应用；目前没有进程内全局字体热重载。

## 快速选择

| 用途                                   | 推荐入口                                                                  |
|----------------------------------------|---------------------------------------------------------------------------|
| 普通 UI 文本                           | `OsuFont.Default`、`OsuFont.Style.Body`、`OsuFont.Style.Caption1`         |
| 标题或显式字重                         | `OsuFont.GetFont(typeface: ..., size: ..., weight: ...)`                  |
| 从已有字体调整大小、字重或宽度         | `font.With(size: ..., weight: ..., fixedWidth: ...)`                      |
| 判定、默认 Combo、指定的局内纯文本 HUD | `EzGameplayFont.GetFont(size: ..., fixedWidth: ...)`                      |
| 皮肤可调字体组件                       | 继续使用其 `Typeface` / `FontWeight` 设置，由组件调用 `OsuFont.GetFont()` |
| 皮肤逐字贴图、Argon 图集字形           | 保留专用 `LegacySpriteText` / glyph store，不改成 `OsuFont`               |

```csharp
label.Font = OsuFont.Default.With(size: 18, weight: FontWeight.SemiBold);
heading.Font = OsuFont.GetFont(typeface: Typeface.TitleAlternate, size: 24, weight: FontWeight.Bold);
gameplayLabel.Font = EzGameplayFont.GetFont(size: 18);
```

`OsuFont` 定义见 [OsuFont](../osu.Game/Graphics/OsuFont.cs)，局内装饰入口见
[EzGameplayFont](../osu.Game/EzOsuGame/Fonts/EzGameplayFont.cs)。

## 标准文本

`OsuFont.GetFont()` 是标准文本的主要构造 API。它接收语义 `Typeface`、字号、`FontWeight`、斜体和等宽选项，并应用启动时配置的
family/style override。未显式指定字重时使用 `Regular`，需要 `Medium` 等字重时显式传入。`OsuFont.Style.*` 和
`OsuFont.Default` 是常用预设；`.With()` 用于在保留原字体 family 的前提下派生变化。

### 内置默认字重（消歧义）

容易混成一件事的三层：

| 层 | 含义 | 内置随包时 |
|----|------|------------|
| **请求字重** | `GetFont(..., weight: …)` / `OsuFont.Default` 未写 weight → `FontWeight.Regular` | 同上，API 默认仍是 Regular |
| **Lookup 名** | `FontUsage` 的 family 根 + 字重字符串 | 注册 `-Light` … `-Black` 及 `-BoldItalic` 等 VF 变体 |
| **渲染轮廓** | FreeType 栅格字面 | 随包 Harmony 与设置槽相同：VF 用 `wght`/`ital` 轴（`CreateVariation`） |

因此：「内置默认是 Regular」指 **API 未写 weight 时**；`OsuFont.Style.Tab` 等预设才固定 Medium。
玩家在设置里选了本机字体后，family 根变为 `EzSys-UiDefault` 等，**请求字重与字面**才通常一致（见 `EzSystemFontVariantRegistry`）。

新装配置里 `UiFont*Bold` 等默认 `false`，那是**设置项默认**，不是 `GetFont` 的 `weight` 参数。

```csharp
Font = OsuFont.Style.Body;
Font = OsuFont.UiDefault.With(size: 14, weight: FontWeight.Bold);
Font = OsuFont.GetFont(typeface: Typeface.UiDefault, size: 16, italics: true);
```

`OsuFontExtensions.With()` 会识别 `OsuFont` 管理的 family 并重新经由 `GetFont()`，因此现有 `OsuFont` 字体可以安全调整。未知
family 则保留原 `FontUsage` family，只应用请求的字段。

避免用裸 `new FontUsage("EzSys-…", …)`（业务层）、上游族名或系统字体名称代替 `OsuFont.GetFont()`
：裸构造不会自动映射到用户配置的主字体。只有在代码明确管理注册 family、fallback ID 或自有 glyph store 时，才直接构造
`FontUsage`。

低层 `FontUsage` 接收 `family`、`size`、字符串 `weight`、`italics` 和 `fixedWidth`。Framework 会据此生成完整 `FontName`；若
alias 注册为 `EzSys-Gameplay-BoldItalic`，应使用根 family `EzSys-Gameplay`、`weight: "Bold"` 和 `italics: true`，不能把完整别名再当作
family 重复添加后缀。

```csharp
var usage = new FontUsage(
    EzUiFontIds.GAMEPLAY,
    size: 16,
    weight: FontWeight.Bold.ToString(),
    italics: true);
```

这是低层示例，不是一般业务文本的推荐入口；业务调用优先使用 `EzGameplayFont.GetFont()`。

## 字体角色

[`EzUiFontBootstrap`](../osu.Game/EzOsuGame/Fonts/EzUiFontBootstrap.cs) 在启动时将现有设置映射到稳定 lookup ID；内置 family 根为 `EzUiFontIds`。

| 角色             | `Typeface` / API                                      | 注册或回退说明                                                       |
|------------------|-------------------------------------------------------|----------------------------------------------------------------------|
| 默认 UI          | `Typeface.UiDefault` / `OsuFont.Default` / `UiDefault` | 内置 family 根 `EzUiFontIds.BUNDLED_UI_DEFAULT`；设置非空时 override 为 `UI_DEFAULT` |
| 标题 / Alternate | `Typeface.TitleAlternate` / `OsuFont.TitleAlternate`   | 内置 `BUNDLED_TITLE_ALTERNATE`；设置非空时 override 为 `TITLE_ALTERNATE`          |
| 数字             | `Typeface.Numeric` / `OsuFont.Numeric`                 | 内置 `BUNDLED_NUMERIC`；设置非空时 override 为 `NUMERIC`；`Numeric` 固定**请求** Bold |
| 局内装饰纯文本   | `EzGameplayFont.GetFont()`                           | 独立于数字角色，供判定、默认 Combo 和选定的 HUD 文本使用             |
| Emoji            | 无普通文本角色入口                                   | `EzUiFontBootstrap` 将平台/配置字体注册到全局 fallback 链            |

localized ID (`UI_DEFAULT_LOCALIZED`、`TITLE_ALTERNATE_LOCALIZED`) 是缺字 fallback，不是普通 UI 组件应主动选择的主
family。游戏菜单中心自定义文字等确实需要直接选择 localized face 的专用场景，才显式使用这些 ID。

## 字重与斜体

自定义系统字体以完整 lookup name
注册，格式由 [字体字面注册器](../osu.Game/EzOsuGame/Fonts/EzSystemFontVariantRegistry.cs) 生成，例如
`EzSys-UiDefault-Regular`、`EzSys-UiDefault-BoldItalic`。字重或斜体 alias 必须和对应 `FontUsage.FontName` 完全一致。

静态字体会选取可用字面；可变字体会按字体文件中识别到的轴建立 variation。某种样式在选中字体中不可用时，B/I
按钮仍可切换，注册器可能回退到其他可用字面，因此视觉变化不作保证。

当前样式 override 是增强式而非强制替换式：

- Bold override 会把低于 `Bold` 的请求提升到 Bold；已请求 Bold 或 Black 的调用不会再变化。`OsuFont.Numeric` 固定请求
  Bold，所以其加粗开关对这类调用可能没有额外效果。
- Italic 需要当前字体路径有对应 alias 或 fallback 字形；不支持时可能没有视觉变化。
- 不应依赖 `FontWeight` 来表达业务语义，例如得分、Combo、判定文字应首先选择正确的字体角色。

## 低层 `FontUsage` 与专用字形

[`EzUiFontIds`](../osu.Game/EzOsuGame/Fonts/EzUiFontIds.cs) 是字体基础设施的稳定 lookup ID。字体
bootstrap、字体设置面板预览、局内专用角色和少数必须精确选主/本地化 alias 的场景会直接构造 `FontUsage`。普通新 UI 代码不应自行拼接这些
ID。

以下路径有意不统一到 `OsuFont`：

- `LegacySpriteText` 通过皮肤 font prefix 和自己的 glyph store 查找逐字贴图。
- Argon 计数器通过 `argon-counter` 图集和自定义 glyph store 绘制数字。
- `EzSpriteText` 等自定义 HUD 字符串使用自身注册的 family。
- `FontAdjustableSkinComponent` 暴露皮肤可配置 `Typeface` / 字重，仍通过 `OsuFont` 获取普通字形。

这些路径的 family 名和 glyph store 必须互相匹配；不要仅把 `FontUsage.Family` 改成任意 `EzSys-*` 根 id，否则可能失去原有逐字贴图。

## 内置与系统字体注册

运行时链路概览：

```text
OsuGameBase 冷启动
  -> EzFontBootstrap.Initialise()
       1. EzUiFontBootstrap.RegisterLocalizedFallbacks
       2. EzUiFontBootstrap.RegisterSystemEmojiFallback (EzSys-Emoji)
       3. EzBundledFontBootstrap.Register (物化 resources TTF → RegisterFromPath，与设置槽相同)
       4. EzBundledFontBootstrap.RegisterPackagedEmojiFallbacks (outline 探针通过的随包 emoji)
       5. OsuIconStore
  -> EzFontBootstrap.ApplySettings() / EzUiFontBootstrap.Apply
       - 本机 UI 槽 remap + OsuFont family/style override
       - EzGameplayFont 局内槽

FontUsage.FontName -> FontStore -> 空 family fallback 链（顺序同 AddStore）
```

随包 emoji：`SETTINGS_EMOJI_ASSETS` 仅进字体设置列表；`PACKAGED_OUTLINE_FALLBACKS` 才进运行时 fallback（当前为 Noto 单色）。

**随包**（`EzBundledFontPaths` / `EzBundledFontBootstrap`）与**本机**（`EzSystemFontCatalog` + `EzSystemFontInstallPaths`）分开维护：前者只认 resources 清单；后者只扫 OS 安装目录，系统 emoji 经 `EzSystemEmojiFace` 试加载过滤，不再写死 Linux Noto 路径或文件名黑名单。

[`OsuGameBase.InitialiseFonts()`](../osu.Game/OsuGameBase.cs) 通过 `game.Resources` 读取资源包中的 TTF。资源注册逻辑见
[EzBundledFontBootstrap](../osu.Game/EzOsuGame/Fonts/EzBundledFontBootstrap.cs)：从资源 DLL 的 `Fonts/` 根目录注册
内置与外置共用 [`EzSystemFontVariantRegistry.RegisterFromPath`](../osu.Game/EzOsuGame/Fonts/EzSystemFontVariantRegistry.cs)：VF 走 `wght`/`ital` 轴；多文件静态族在 `Register(family)` 中按 catalog 字面选取。

`EzSys-UiDefault-*`（无 `Bundled`）仅在用户设置本机字体后出现，与内置随包键分开命名以免混淆。

## 添加新字体调用

1. 先分类文本角色：普通 UI、标题、数字、局内装饰，或皮肤/atlas 专用字形。
2. 普通 UI 使用 `OsuFont`；已有独立语义角色优先使用该角色 helper。
3. 只有确实需要新角色时，才在 Ez 字体配置、lookup ID、bootstrap 和调用点中增加一套映射；不要复用 `Typeface.Numeric` 让纯文字意外跟随数字设置。
4. 如果直接构造 `FontUsage`，确认对应完整 family/weight/italic alias 已注册，并检查缺字时预期的 fallback。
5. 字体面板目前写入配置并在下次启动应用；不要假设运行中的所有 Drawable 会即时重建字体。

相关实现：

- [EzSystemFontCatalog](../osu.Game/EzOsuGame/Fonts/EzSystemFontCatalog.cs)
- [EzSystemFontFaceInfo](../osu.Game/EzOsuGame/Fonts/EzSystemFontFaceInfo.cs)
- [EzSystemFontVariantRegistry](../osu.Game/EzOsuGame/Fonts/EzSystemFontVariantRegistry.cs)
- [EzFontSettingsOverlay](../osu.Game/EzOsuGame/Overlays/EzFontSettingsOverlay.cs)
