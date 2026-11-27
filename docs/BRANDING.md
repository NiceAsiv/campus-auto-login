# Logo

`assets/logo.png` 是使用内置 imagegen 工具生成并精修的应用图标，设计为 Wi-Fi 信号与顺时针重连箭头，蓝绿配色、透明背景，无文字。

`assets/app.ico` 包含 16、20、24、32、40、48、64、128、256 像素尺寸，用于 EXE、窗口、托盘与安装包。通过 `scripts/build-icons.ps1` 从 PNG 转换，无需外部依赖。

## 初始生成提示词

```text
Use case: logo-brand. Create a single finished application icon for a Windows utility called CampusAutoLogin, which reconnects to campus Wi-Fi and automatically authenticates. No existing brand assets. Subject: one bold original emblem combining a Wi-Fi signal and a smooth clockwise reconnect arrow into one coherent rounded silhouette; a small connection dot anchors the design. Simple geometric vector-like flat design, confident rounded strokes, electric blue with a restrained teal accent, friendly professional networking utility. Shape must read at 16px and 32px. Centered square composition, symbol occupies about 80% of canvas, generous even transparent safety margin. True transparent background; no background tile, no checkerboard, no shadows, no gradients, no mockup, no text, no letters, no watermark. One logo only, production-ready clean edges.
```

## 精修提示词

```text
Polish this exact application logo for production. Keep the same Wi-Fi inside clockwise reconnect arrow design, geometry, composition, blue and teal colors and transparent background. Remove ALL stray speckles, flecks, dots, edge debris and texture outside and between the intentional shapes. Use perfectly clean, smooth antialiased geometric edges and uniform solid flat fills. Only intentional shapes should have opacity; all surrounding negative space must have alpha zero. No gradient, noise, shadow, text, or added objects. Preserve the design and improve only cleanliness.
```
