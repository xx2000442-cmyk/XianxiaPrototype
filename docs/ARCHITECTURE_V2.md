# 修仙游戏核心立项与技术架构方案（v2.0 工程定稿版）

> 本文基于初稿 `code_artifact.md` 完成深度工程评审与隐患修复，已对齐 **Unity 6.7 (`6000.7.1f1`) + URP `17.7.0`** 实测环境。

## 1. 项目定位与技术栈锁定

- **开发团队**：独立开发者（1 人）+ AI 深度协作
- **核心卖点**：高辨识度的“现代光影复古像素低模（HD-2D 像素箱庭）”美学 + 全无缝御剑飞行开放世界 + 室内剖切工整微操 + 高自由度内外一体建造（立体灵气电路）
- **引擎与管线锁定**：
  - Unity **6.7 (`6000.7.1f1`)** + **URP `17.7.0`**（Render Graph API）
  - **Cinemachine `3.1.8`**（可选接入，当前 M0 采用纯 `XianxiaCameraRig` 以精确控制 Dolly-Zoom 与浮动原点平移）
  - **New Input System (`6.7.0`)**、**Addressables**（M3 区块流式阶段接入）、Unity 原生 **`Awaitable`**
- **UI 双栈分工**：
  - 游戏内高频像素微操面板（丹炉控火、灵压表、背包、阵盘）：**uGUI**（严格像素对齐、易叠加自定义 Shader 与粒子）
  - 开发者 / AI 数据工具（丹方、草药、阵法、数值平衡调试器）：**UI Toolkit**
- **单一数据源与存档原则**：
  - 静态配置表（丹方 / 草药 / 建材 / 词条 / 境界）统一以 **JSON / CSV 为源头**，便于 AI 批量生成、Git Diff 审核与纯 C# 单元测试
  - 存档采用带 `SaveVersion` 的纯 C# 结构体序列化，严禁直接序列化 `UnityEngine.Object`

---

## 2. 全无缝 3D 一体化空间与室内剖切架构

彻底放弃“推门黑屏切 2D 室内场景”，但同时规避初稿中 **FOV 过窄、透视↔正交插值错乱、关 Renderer 导致光影穿帮、Bayer 与 SSAO 冲突、单射线抖动** 五大工程陷阱。

### 2.1 四态纯透视相机规范（禁止透视↔正交矩阵插值）

URP 内部依赖 `unity_OrthoParams.w` 做 0/1 离散分支，连续插值透视与正交会导致 SSAO、深度重建及射线拾取在过渡帧错乱。因此全程保持**透视相机**，使用 Dolly-Zoom 公式联动推拉距离：

$$d = \frac{H}{2 \cdot \tan(\text{FOV}/2)}$$

| 相机模式 | 目标用途 | FOV | 俯仰角 Pitch | 视锥高度 $H$ | Near Clip | 偏航与交互策略 |
| :--- | :--- | :---: | :---: | :---: | :---: | :--- |
| **Outdoor 3P（室外第三人称）** | 院落探索、山河漫步 | `55°` | `35°` (`14°~68°`) | `11.0m` (`5~18m`) | `0.3m` | 360° 自由旋转（Q/E 或右键拖动），滚轮缩放 |
| **Outdoor 1P（室外第一人称）** | 沉浸式院落观察、低空穿竹 | `68°` | `-75°~80°` | —（眼高 `1.48m`） | `0.08m` | `V` 键或滚轮推进切换；左键锁定视角 / `Esc` 解锁；自动隐藏纸片人保留 `ShadowsOnly` 替身阴影 |
| **Flight（御剑飞行）** | 高空寻脉、穿越云海 | `62°` | `26°` (`5°~65°`) | `19.0m` (`8~28m`) | `0.5m` | 自由旋转，支持 `V` 键切换第一人称御剑 |
| **Indoor（室内微操）** | 丹房/藏经阁/坊市 | `16°` | `58°` (`52°~64°`) | `8.4m` (`5.5~12m`) | `8.0m` | **固定正对 `Yaw = 0°`（《动物迷城》2.5D 工整构图）**；滚轮缩放 + 右键平移；南上半墙与屋顶 `ShadowsOnly`，北/东/西墙保留围合，**墙外保留真实院落/竹林/远山（温和压暗 + 轻度虚化）** |
| **BenchFocus（工作台）** | 炼丹控火、刻阵聚焦 | `16°` | `55°` (`50°~62°`) | `4.2m` (`3.0~6.5m`) | `6.0m` | 固定正对 `Yaw = 0°` 聚焦工作台锚点，支持滚轮微调 |

### 2.2 剖切与透视剔除分工（ShadowsOnly + Bayer Dither）

1. **建筑遮挡层 → 默认圆形视窗剔除 `CircularAperture`（圆内见室内，圆外见建筑本身）**：
   - 严禁使用 `SetActive(false)` 或禁用 `Renderer`，否则太阳方向光会直射进屋毁掉光影与体积神光。
   - 建筑墙体建模时拆分为 **踢脚矮墙 `BaseWall`（`0~0.5m`）** + **上半墙 `UpperWall`（`0.5m~3.3m`）**。
   - 默认模式下全部屋顶/楼板/外墙保持 `ShadowCastingMode.On`，仅对遮挡层（屋顶、高于玩家楼层、朝向相机上半墙）通过 `MaterialPropertyBlock` 置 `_BuildingCutMask = 1`；着色器以主角为中心做**透视投影圆形剔除**（零 UV Y 翻转与拉伸畸变），配合 2×2 Bayer 羽化切边与轻微暗色切口描边，圆内清晰看到室内与人物，圆外保留完整真实建筑外观。进出平滑开合动画，Play 模式下支持 **`[` / `]` 实时调节圆窗半径**。
   - 同时保留旧版 `FullDiorama`（整层 `ShadowsOnly`）枚举供切换对比。
2. **竹林、树冠、山石等不规则遮挡 → Bayer 4×4 Dither 抖动透视**：
   - 仅针对位于“相机 → 主角”视线锥体内的非规则物体启用 Bayer 抖动，网点锁定至 **2×2 物理像素块**防止高分屏发灰与严重 SSAO 噪点。
   - **铁律**：`ShadowCaster` Pass **不执行** Bayer `clip()`，保证遮挡物依然投出完整阴影。
3. **室内外状态判定（防门框抖动）**：
   - 自建房采用网格体素闭合度查询（O(1)），手工地标采用 `IndoorZoneTrigger` 触发盒。
   - 统一接入纯 C# `SpatialModeController`，内置 **`0.25s` 迟滞确认计时器（Hysteresis）**，彻底消除站在门槛处反复切镜头的晕眩感。

---

## 3. 美术规范、PPU=32 与 URP 17.7 渲染标准

### 3.1 贴图采样与压缩分层（解决 Point 与 Sharp Bilinear 冲突）

| 资产类型 | Filter Mode | Mip Maps | 压缩格式 | Shader 采样方式 |
| :--- | :--- | :--- | :--- | :--- |
| **3D 建筑/地形/道具贴图** | `Bilinear` | 开启（`Box`，`Mip Bias = -0.5`） | PC 端 `BC7` | **Sharp Bilinear**（近景锐利如像素，高空无闪烁莫尔纹） |
| **2D 角色精灵与像素 UI** | `Point` | 关闭 | `None` | 原生点采样 + `SpriteAtlas` 合图 |

> **关键原因**：若 3D 贴图设为 `Point`，GPU 会直接返回单像素，导致依赖 `fwidth(uv)` 做亚像素过渡的 Sharp Bilinear 失效退化，且高空御剑俯瞰必然出现远景闪烁。

### 3.2 2D 纸片人角色受光与立体阴影

- **面向方案**：采用 **Y 轴圆柱公告牌（Cylindrical Billboard）**，按角色朝向与相机夹角切换 4/8 向像素帧；后仰角收窄至 **`8°~12°`**（避免贴北墙穿模）。
- **阴影防细线**：纸片人自身设为 `ShadowCastingMode.Off`，子物体挂载极简低模胶囊替身并设为 **`ShadowCastingMode.ShadowsOnly`**，保证任意光照角度和高空飞行都能投出完整立体影子。
- **受光方案**：Shader 输出固定斜上方偏移法线 `normalize(lerp(-camForwardXZ, (0,1,0), 0.72))`，无需为每帧像素画单独绘制法线贴图。

### 3.3 URP 17.7 渲染管线基线、三态 VolumeProfile 与描边

- **PC 现代光栅化渲染管线（URP 17.7 / Forward+ / Render Graph）**：
  - `HDR = true` + **`64-bit HDR` 缓冲 (`R16G16B16A16F`)** + **`HighDynamicRange` 调色 LUT**（消除天空与白盒渐变色带）
  - **`4× MSAA` + `SMAA High`** + 相机 `dithering = true` + `stopNaN = true`（锐利边缘且无 TAA 拖影）
  - **主光阴影 `4096`** + `75m` 四级联 (`0.10 / 0.26 / 0.55`) + `SoftShadowQuality = High`（`DepthBias 0.04 / NormalBias 0.25`）+ **附加光阴影图集 `4096`**（避免多点光源同帧降分辨率）+ **`ScreenSpaceShadows`** 全分辨率屏幕空间定向阴影
  - **关闭 `OpaqueTexture`**（零全屏无用颜色拷贝）+ 开启 **`Auto Depth Priming`** + **`NativeRenderPass`**（消除 Forward+ 不透明过绘）
  - **Compute 时域 `GTAO`（`High` + `DepthPyramid` Hi-Z + 双边空间滤波）**，取代传统 Alchemy SSAO
  - **层级计算 `SSR`（`Half` + 双边上采样 + `GaussianBlur` 粗糙度反射 + 接触硬化 + 时域稳定）**，自定义着色器 `DepthNormals` 打包 `_Smoothness` 至 Alpha 通道
  - **自定义着色器完整光栅化对齐**：`SharpBilinearCutawayLit` 与 `BillboardPixelSpriteLit` 支持 `_REFLECTION_PROBE_BLENDING / BOX_PROJECTION / ATLAS`、`_SCREEN_SPACE_REFLECTION`、`_LIGHT_LAYERS`、`ddx/ddy` **几何高光抗锯齿（Specular AA）**；新增剖切一致的 **`MotionVectors` Pass**（消除时域 GTAO/SSR 鬼影）与 **`Meta` Pass**
  - **多区域 HDR 盒投影反射探针（`256px`、`OnAwake`）**：1F 丹房 + 2F 书房 + 庭院三探针按重要性混合；配合 **54 点 `LightProbeGroup`** 为动态角色提供空间漫反射 GI
  - **体积光与体积雾（`XianxiaVolumetricFogFeature` / URP 17.7 Render Graph）**：半分辨率 3D Raymarch 接入 4 级联主光阴影（Henyey-Greenstein 丁达尔神光）、指数高度谷雾与漂移雾絮、可见点/聚光灯体积光晕（实时读取 `UniversalLightData.visibleLights`）；经可分离深度感知双边模糊与最近深度双边上采样，以 `Blend One SrcAlpha` 原生合成至 4× MSAA HDR `activeColorTexture`（零全屏颜色拷贝、零全局纹理泄漏）。
  - **高质量 Bloom（`highQualityFiltering`）+ 克制 `ScreenSpaceLensFlare`** + SRP Batcher 兼容
- **色调与色散**：室外与室内均采用 **`Neutral` + `SplitToning`（暗部冷灰、亮部暖琥珀）** 保留明亮清澈中午阳光与白盒层次。`ChromaticAberration` 常态压低至 **`0.00`**。
- **三态独立 VolumeProfile 与室内外视觉区隔（M0 白盒阶段 → 正式资产阶段）**：
  - *M0 白盒纪律*：在玩法与光影验证期统一使用柔和素雅的建筑白盒材质（无程序噪点贴图），待核心手感与光影通过后再替换为正式 32-PPU 精致像素资产。
  - *室外（Outdoor）*：3D 现代光影 + 动态 **`Bokeh` 移轴景深**（实时对焦主角距离）+ 庭院斜射伪体积光束 + `SSAO Intensity 0.72`。
  - *飞行（Flight）*：关闭 DoF，拉远大气雾与云海距离。
  - *室内（Indoor）*：**墙外保留真实院落、竹林、天空盒与远山**，通过 `_IndoorExteriorDim`（轻度压暗至 `~56%`）+ 室内后置 `Gaussian DoF`（仅轻度虚化室外背景，室内完全清晰）突出室内焦点，同时完整保留 **360° 自由旋转**。
- **描边规范**：常态使用贴图手绘深色内描边；仅对可交互目标（丹炉 / 灵草 / 建造选中件）通过 URP 17.7 Render Graph `ScriptableRendererFeature` 绘制外轮廓高亮。

### 3.4 植物生态与拨草交互

- 低模骨架（6~8 边形）+ 透明镂空像素叶簇（`Alpha Clipping`）+ Blender 球面法线转移（草丛法线朝 `+Y`）。
- 批处理规避 SRP Batcher 与 GPU Instancing 冲突：大面积草木统一使用 **`Graphics.RenderMeshInstanced` / `DrawMeshInstancedIndirect`**，建筑与道具走 SRP Batcher。
- 拨草交互预留 `Vector4[8]`（同步响应主角、飞剑与剑气）或跟随主角的 `64×64` 世界空间交互 RenderTexture。

---

## 4. 无缝御剑开放世界架构（M3 阶段接入）

- **双级区块流式加载**：
  - **宏观层（HLOD / 远景宗门轮廓 / 地形）**：`256m × 256m`。
  - **近景箱庭层（精细物件 / 草药 / NPC / 碰撞）**：`64m × 64m`。
- **高空穿云门禁**：飞行高度 `> 40m` 时暂停近景层实例化；降落穿云采用 **2ms/帧预算分帧加载** + C# Job System `Physics.BakeMesh` 异步烘焙碰撞体。
- **Floating Origin 五点防崩清单**：
  1. 纯 C# 逻辑层全程使用双精度 `WorldCoord (double3)`，存档与 NPC 推演与渲染原点完全解耦；
  2. 全局 Shader 变量 `_WorldOriginOffset` 同步累加，风场/云海/三平面采样全部使用 `positionWS + _WorldOriginOffset`；
  3. 原点平移同帧通知相机（`XianxiaCameraRig.OnFloatingOriginShift` / `CinemachineCamera.OnTargetObjectWarped`）防止阻尼甩飞；
  4. `TrailRenderer` 与 World-Space `ParticleSystem` 同步偏移历史顶点；
  5. 大世界动态区块物件严禁勾选 `Batching Static`。
- **PCG 驱动**：采用 **灵脉 Voronoi 拓扑 + 五行热力图** 驱动地形与生态生成，使“御剑寻龙点穴找风水宝地”成为核心玩法。

---

## 5. 内外一体修仙建造与“立体灵气电路”（M2 阶段）

- **统一建筑材质 + `Texture2DArray`**：所有建材贴图统一打包至单张 `Texture2DArray`（通过 UV2/顶点色索引切片），整座宗门静态建材仅需 **1 个 Building Material**。
- **分桶网格合并（Bucketed Mesh Combining）**：
  - 按 `(MicroCell, FloorLevel, Bucket: Floor / Roof / WallN / WallS / WallE / WallW)` 分桶合并静态网格。
  - 进屋剖切时直接对目标桶切换 `ShadowsOnly`（零网格重建）；拆除单块砖仅异步重合并对应小桶（`< 0.2ms`）。
- **自由家具绑定楼层**：丹炉、药柜、灯笼通过向下承重射线自动绑定 `OwnerBuildingId + FloorLevel`，确保一楼剖切时二楼家具同步隐去。
- **房间温灵场与阵法识别**：
  - 参考《环世界》局部增量 Flood-Fill 维护 `Room` 缓存（只在放/拆墙门顶时局部重算）；寒玉砖、火铜砖向所属 `Room` 累加温度/灵气传导系数，丹炉运行时 O(1) 读取。
  - 大阵识别采用 **主阵眼锚点模板匹配（Anchor-Driven Pattern Matching）**，按五行八卦方位校验阵旗与灵脉连线，支持建造态实时光路预览。

---

## 6. 工程目录与 M0–M3 里程碑门禁

### 6.1 工程目录与程序集边界

```text
XianxiaPrototype/
├── docs/ARCHITECTURE_V2.md
└── Assets/_Project/
    ├── Art/{Materials,Textures,Shaders}/
    ├── Scenes/CliffAlchemyYard.unity
    ├── Settings/Volumes/{Vol_Outdoor,Vol_Indoor,Vol_Flight}.asset
    └── Scripts/
        ├── Core/      (Xianxia.Core.asmdef, noEngineReferences: true)
        ├── Runtime/   (Xianxia.Runtime.asmdef, references Core + URP + InputSystem)
        └── Editor/    (Xianxia.Editor.asmdef, Editor-only, scene builder)
```

### 6.2 严格串联验证门（禁止并行失控）

| 里程碑 | 范围 | 验收门禁 |
| :--- | :--- | :--- |
| **M0（当前）** | 「悬崖炼丹小院」最小视效、地形与景观骨架 | `256m × 256m` Unity `Terrain`（`513` 高度图 + `512` 4 层白盒 Splatmap + `Terrain/Lit` 逐像素实例化法线 + 随地形起伏御剑飞行）；SSR 灵泉水池（`SpiritWaterLit`）、深度软化双层云海（`CloudSeaMist`）、西南悬崖石阶观景台、东侧木栈道与观云亭、`T` 键正午/黄昏/星夜切换；URP 17.7 现代光栅化与 `ShadowsOnly` 剖切全部 0 报错 |
| **M1（当前）** | 室内炼丹垂直切片（纯 C# 五行/温度/灵压模拟） | `Resources/Data/alchemy_config.json` + 零引擎依赖 `Xianxia.Core`（`PlayerInventory / AlchemySession`）；12 株五行灵草 + URP Render Graph `XianxiaInteractOutlineFeature` 交互高亮描边；`AlchemyFurnaceStation` 联动丹炉光影与爆发；`InputSystemUIInputModule` 中文 uGUI 灵囊/提示/控火面板 |
| **M2** | 内外一体建造与 Room 温灵场耦合 | 把丹房墙换成寒玉砖后降温曲线真实变化；新建二楼进门自动分层剖切 |
| **M3** | 双级区块无缝御剑大世界与 NPC 演化 | `256m` HLOD + `64m` 近景分帧加载 + Floating Origin 五点校验 + 灵脉 PCG |
