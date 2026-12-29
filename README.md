# DSH SOLIDWORKS 插件

让 DeepSeek Harness（DSH）直接驱动本机的 **SOLIDWORKS 2025**：通过 SOLIDWORKS 原生 COM API 读取文档、创建和修改三维零件、保存原生 `.sldprt`、生成带标准视图的原生工程图 `.slddrw`，并导出 PNG/PDF 供 DSH 查看和交付。

插件包名：`dsh-plugin-solidworks`；DSH 工具名：`solidworks`。

[GitHub 仓库](https://github.com/donkj/dsh-plugin-solidworks) · [v1.0.0 发布页](https://github.com/donkj/dsh-plugin-solidworks/releases/tag/v1.0.0)

![DSH 左侧栏 SolidWorks 制图工作台](docs/sidebar.webp)

## 左侧栏 SolidWorks 制图工作台

安装并启用插件后，DSH 左侧任务栏会出现橙色立方体图标和 **SolidWorks** 入口。点击即可打开原生制图工作台，不需要再记工具命令：

- **中文描述直接开工**：在对话里告诉 DSH 要做什么零件，或用“回到对话，开始制图”跳回对话。
- **真实图纸预览**：内置本机 SOLIDWORKS 2025 实际生成的安装板绘图，点击可放大查看，并可下载示例 PNG。
- **可直接复制的提示词**：四孔安装板、阶梯法兰盘、六角螺母毛坯三段中文提示词，一键复制、一键回对话粘贴。
- **15 个命令速查**：草图轮廓、实体特征、工程图导出和本机文档管理一目了然。
- 页面完全在本机运行，预览图已随插件打包，不依赖外部网络或图床。

![示例工程图放大预览](docs/example-modal.webp)

![提示词配方与工具速查](docs/prompt-toolkit.webp)

## 前置条件

- Windows x64，已安装并能正常启动 SOLIDWORKS 2025（默认模板 `.prtdot` / `.drwdot` 可用）。
- 当前 DeepSeek Harness 已启用插件工具（`tools` 服务）和 `read_image`（用于查看导出的 PNG）。
- 运行 DSH 的账户与运行 SOLIDWORKS 的账户相同；首次连接时 SOLIDWORKS 可能会请求确认。
- 无需管理员权限、Python 或额外 npm 依赖。仓库内自带预编译桥接程序与 SOLIDWORKS Interop DLL；仅重新编译桥接程序时才需要 Windows 自带的 .NET Framework 4.x。

## 安装

任选一种方式：

1. **DSH 插件市场**：在“插件市场”搜索 **SolidWorks**（或 `dsh-plugin-solidworks`），收录后可直接一键安装。
2. **本地目录 / Release 压缩包**：把本目录（`package.json` 所在目录）作为本地 bundle 安装，或在 DSH 插件管理中选择本地插件目录。安装源标识：`dsh-plugin-solidworks`。

安装后如侧栏入口没有出现，在 DSH 插件管理中把本插件关闭再启用，刷新插件入口即可。

启用后刷新 DSH 会话，模型侧会出现 `solidworks` 工具。首次调用可先让 DSH 执行：

```json
{"command":"ping","args":{}}
```

如果 SOLIDWORKS 尚未运行，`ping` 会尝试启动它；也可以手动打开 SOLIDWORKS 2025。

## 模型使用方式

工具参数只有 `command` 和 `args`。所有长度默认 **mm**，可在 `args.units` 指定 `mm`、`cm`、`m`、`in`。所有相对路径（例如 `save_part.path`、`make_drawing.drawing_path`、`target`）都相对于**当前 DSH 会话的工作区目录**解析；也可传入 Windows 绝对路径。建模方法不是一次性生成最终形状，而是像工程师一样逐步组合：

1. `new_part`：新建零件。
2. `add_boss` / `revolve`：建立或叠加基体材料。
3. `add_cut` / `add_fillet` / `add_chamfer` / `shell`：加工细节。
4. `save_part`：保存 `.sldprt`。
5. `make_drawing`：生成 `.slddrw`，导出 PNG 或 PDF；用 `read_image` 查看 PNG 并检查视图。

一个带通孔、圆角和倒角的板件示例（每一步是一次 `solidworks` 调用）：

| 步骤 | `command` | `args` 示例 |
|---|---|---|
| 新建 | `new_part` | `{}` |
| 底板 | `add_boss` | `{"shape":"rectangle","width":100,"height":60,"depth":20}` |
| 通孔 | `add_cut` | `{"shape":"circle","diameter":12,"cx":25,"cy":0,"cut_type":"through","depth":20}` |
| 圆角 | `add_fillet` | `{"radius":3,"edges":[2,3]}` |
| 倒角 | `add_chamfer` | `{"distance":1.5,"edges":[8]}` |
| 保存 | `save_part` | `{"path":"output/bracket.sldprt"}` |
| 出图 | `make_drawing` | `{"paper":"A4","views":["front","top","right","iso"],"export_png":true,"export_pdf":true,"drawing_path":"output/bracket.slddrw"}` |

### 命令速查

| 命令 | 作用 | 常用参数 |
|---|---|---|
| `ping` | 检查连接、版本、活动文档 | `launch`（默认 true） |
| `list_documents` | 列出 DSH 当前可操作的文档 | — |
| `inspect_document` | 检查活动文档的特征、实体和包围盒，或工程图视图 | `target` |
| `new_part` | 新建零件 | `template`（`.prtdot`）、`reuse_active` |
| `add_boss` | 拉伸凸台 | `shape`、尺寸、`depth`、`plane`、`reverse`、`base`、`start_offset` |
| `add_cut` | 切除 | 同上；`cut_type`: `blind`/`through`/`through_both` |
| `revolve` | 旋转凸台/切除 | `shape`、`angle`/`angle_deg`（默认 360°）、`axis`、`plane` |
| `add_fillet` | 圆角 | `radius`、`edges`（1 起始数组或 `"all"`） |
| `add_chamfer` | 倒角 | `distance`、`edges`、可选 `chamfer_type`/`angle`/`other_distance` |
| `shell` | 等壁厚抽壳 | `thickness`、`outward` |
| `save_part` | 保存零件 | `path` 或保存回已有路径 |
| `make_drawing` | 创建工程图并导出 | 见下 |
| `set_view` | 切换视图方向 | `view`：`front`…`iso` |
| `model_view_names` | 列出可用视图名称 | — |
| `close_document` | 关闭当前文档 | `target`；未保存修改可能触发 SOLIDWORKS 提示 |

轮廓 `shape`：`rectangle`（`width`,`height`）、`square`（`side`）、`circle`/`hole`（`diameter` 或 `radius`）、`slot`/`obround`（`length`,`width`）、`polygon`（`sides`,`radius` 或 `across_flats`/`across_corners`）。`plane` 默认 `"Front"`，也可以是 `"Top"`/`"Right"` 或 `{"ref":"Front","offset":20}`；`cx`/`cy` 是轮廓在草图平面内的中心偏移。

`make_drawing` 的详细参数与返回字段：

- `target`：要出图的已保存零件标题/完整路径；省略时取活动零件或最近保存的零件。
- `drawing_path` / `output`：`.slddrw` 保存路径。
- `template`：可选 `.drwdot` 模板；否则按图纸规格自动匹配本机模板。
- `paper`：`A0`–`A4`（可带 `P` 表示竖版，默认 `A4`）；`orientation`：`landscape`（默认）/`portrait`。
- `views`：默认 `["front","top","right","iso"]`，可用 `back`、`bottom`、`left`、`trimetric`、`dimetric`，最多 6 个。
- `include_dimensions`：布尔值，默认 false。
- `export_png` 默认 true，`png_path` 可自定义，`png_width`/`png_height` 默认 1600×1100。
- `export_pdf` 默认 false，`pdf_path` 可自定义。
- 返回 `drawing_path`、`exports.png_path`、`exports.pdf_path`、已放置的 `views` 和 `warnings`。导出 PNG 可直接交给 `read_image` 做视觉验收。

工具描述中固定写入完整参数说明，模型实际调用时只需传一次 `{"command":"…","args":{…}}`，不需要手工运行桥接程序。

## 直接调用桥接程序（排障/自动化）

`bridge/DshSolidWorksBridge.exe` 可以独立运行：stdin 读入一行 JSON（`command` 与参数平铺在同一个对象），stdout 输出 JSON 信封。

```powershell
cd dsh-solidworks
'{"command":"ping"}' | .\bridge\DshSolidWorksBridge.exe
'{"command":"new_part"}' | .\bridge\DshSolidWorksBridge.exe
'{"command":"add_boss","shape":"rectangle","width":80,"height":50,"depth":12}' | .\bridge\DshSolidWorksBridge.exe
'{"command":"save_part","path":"test-output\\demo.sldprt"}' | .\bridge\DshSolidWorksBridge.exe
'{"command":"make_drawing","drawing_path":"test-output\\demo.slddrw","export_png":true,"export_pdf":true}' | .\bridge\DshSolidWorksBridge.exe
```

成功返回 `{"ok":true,"command":"…","bridge_version":"1.0.0","result":{…}}`；失败时 `ok:false` 且退出码非零。桥接进程每次调用独立启动、用完即退，但操作的是同一台机器上正在运行的 SOLIDWORKS 实例中的文档。

## 目录结构

| 路径 | 说明 |
|---|---|
| `lib/index.js` | DSH 插件入口：注册原生 `solidworks` 工具、参数校验、子进程协议、超时/取消处理 |
| `client/client.js` | 已构建的 DSH Web 客户端入口：左侧栏 SolidWorks 入口和制图工作台 |
| `client/client.template.js` | 工作台界面源码（React.createElement，无外部运行时依赖）与内嵌工程图 |
| `scripts/build-client.mjs` | 将界面模板和本机示例图重新打包为 `client/client.js` |
| `bridge/Program.cs` | C# 桥接主体：COM 连接、建模、特征编辑、工程图、图像/PDF 导出 |
| `bridge/DshSolidWorksBridge.exe` | 预编译的 x64 桥接，DSH 运行时启动的就是它 |
| `bridge/SolidWorks.Interop.*.dll` | SOLIDWORKS 2025 Interop 类型库（仅供桥接使用） |
| `bridge/build.ps1` | 使用 Windows 自带 x64 C# 编译器无依赖重建 EXE |
| `cordis.patch.yml` | DSH bundle 挂载层 |
| `docs/` | 在当前 DSH + SOLIDWORKS 2025 实际运行的界面截图 |
| `test/smoke.mjs` | 插件注册/校验测试；加 `--live` 会真实 ping SOLIDWORKS |
| `test/client-smoke.cjs` | 无 GUI 的客户端加载/侧栏注册冒烟测试 |

## 重新编译与测试

```powershell
cd dsh-solidworks
powershell -NoProfile -ExecutionPolicy Bypass -File bridge\build.ps1
node test\smoke.mjs
node test\smoke.mjs --live
npm run build:client
node test\client-smoke.cjs
```

仓库的 `test-output/` 是本地测试产物（临时零件、工程图、PNG/PDF、截图），不属于 npm 发布文件清单。

## 注意事项与已知边界

- 所有操作直接作用于 SOLIDWORKS 当前进程中的真实文档，会修改零件；重要文件请先备份。工具串行执行，不支持并发写同一文档。
- 创建前请确保模板可用，且没有阻止 SOLIDWORKS 的启动对话框；`ping` 启动 SOLIDWORKS 或首次访问 COM 可能需要数秒到数十秒。
- 建模轮廓是平面封闭轮廓：矩形/圆/槽口/正多边形。当前不支持任意样条、放样、扫描、装配体或运动仿真。复杂模型可用基础凸台、切除、旋转、圆角、倒角、抽壳组合逼近。
- `edges` 按 SOLIDWORKS 实体边索引执行，索引随特征历史变化；建议每改一次特征先 `inspect_document`，小批量尝试。`"all"` 适用于圆角/倒角并可能因几何不适宜而失败。
- 一次调用失败后 SOLIDWORKS 可能留下未闭合草图；下一条建模命令会尝试自动退出草图，必要时回到 SOLIDWORKS 界面处理。
- 工程图自动布局使用本机模板和视图放置；尺寸默认不自动标注。若视图重叠或出界，调整 `views`/`paper`/`png_width`/`png_height` 后重试，并查看返回的 `warnings`。
- `make_drawing` 遇到同名工程图文件时可能失败，请使用不重复的 `drawing_path`。
- DSH 插件只在本机运行，不向网络上传模型或图纸。
