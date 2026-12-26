# osu! 滑条面身纹理

osu! 滑条面身支持静态横向色带。第一列对应滑条中心，最后一列对应外缘。图片高度大于 1 像素时读取中间一行。不支持动画色带。

## 传统皮肤

在皮肤根目录放置以下任意一张或两张图片：

- `sliderbody.png`、`sliderbody.jpg` 或 `sliderbody.jpeg` 用作可着色面身。
- `sliderbodyoverlay.png`、`sliderbodyoverlay.jpg` 或 `sliderbodyoverlay.jpeg` 用作不着色叠层。

面身色带乘以 `SliderTrackOverride`，没有覆盖色时使用滑条连击色。着色只作用于 RGB，色带自身控制面身透明度。叠层不着色，并以 source-over 方式叠在面身上。任一条带存在时会忽略 `SliderBorder`。两类文件都不存在时，继续使用原有传统渐变和边框。

## Ez Pro

osu! 模式下，Ez Pro 从 `EzResources` 读取以下 PNG 文件：

- `EzResources/Slider/Default/sliderbody.png`
- `EzResources/Slider/Default/sliderbodyoverlay.png`

采样与着色规则相同。两张图都不存在时，Ez Pro 保留现有传统面身外观。通过皮肤编辑器保存或应用资源后会失效资源缓存，更新后的色带会重新加载。
