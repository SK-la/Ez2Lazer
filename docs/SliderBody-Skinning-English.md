# osu! Slider Body Textures

osu! slider bodies can use a static horizontal colour strip. The first column is sampled at the slider centre and the last column at the outer edge. If an image is taller than one pixel, its middle row is used. Animated strips are not supported.

## Legacy skins

Place either or both files in the skin root directory:

- `sliderbody.png`, `sliderbody.jpg`, or `sliderbody.jpeg` for the colourable body.
- `sliderbodyoverlay.png`, `sliderbodyoverlay.jpg`, or `sliderbodyoverlay.jpeg` for an uncoloured overlay.

The body strip is multiplied by `SliderTrackOverride`, or by the slider combo colour when no override is set. The tint affects RGB only. Strip alpha controls body opacity. The overlay is not tinted and is composited over the body. When either strip is present, `SliderBorder` is ignored. With no strips, the existing legacy gradient and border are used.

## Ez Pro

In osu! mode, Ez Pro reads these PNG files from `EzResources`:

- `EzResources/Slider/Default/sliderbody.png`
- `EzResources/Slider/Default/sliderbodyoverlay.png`

The same sampling and colouring rules apply. With neither file present, Ez Pro keeps its existing legacy slider body. Saving or applying resources through the skin editor invalidates the resource cache so updated strips can be loaded.
