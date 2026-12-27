# 日新（DayNew）全量字体、UI 与卡片美化规范方案

> 本阶段为设计规划与 HTML 原型样板阶段，**不修改 Windows / Android 客户端业务代码，不删除任何已有文件**。
> 配套可交互原型：
> - 方案 A（精炼 Nord Frost）：[ui-prototype-nord-frost.html](ui-prototype-nord-frost.html)
> - 方案 B（现代工具 · Linear 感）：[ui-prototype-linear-modern.html](ui-prototype-linear-modern.html)

---

## 一、现状诊断与改版原则

基于当前 Windows 端（[Styles.xaml](../src/DayNew.App/Themes/Styles.xaml)、[Light.xaml](../src/DayNew.App/Themes/Light.xaml)、[Dark.xaml](../src/DayNew.App/Themes/Dark.xaml)、[MainWindow.xaml](../src/DayNew.App/Views/MainWindow.xaml)）与 Android 端（[NordFrostTheme.kt](../android/app/src/main/kotlin/com/daynew/app/ui/theme/NordFrostTheme.kt)、[Type.kt](../android/app/src/main/kotlin/com/daynew/app/ui/theme/Type.kt)、[ScheduleCard.kt](../android/app/src/main/kotlin/com/daynew/app/ui/components/ScheduleCard.kt)）的实际排查，核心问题与对应改版策略如下：

| 痛点 | 现有表现 | 改版策略 |
|---|---|---|
| **字重整体偏粗** | Windows 端只打包了 `HarmonyOS Sans SC` Medium/Bold（缺 Regular），正文、标签、标题都偏厚重；Android 端 `Type.kt` 未建立完整字阶 | 改用**纯系统原生字体栈**（零体积增量），正文与元信息降回 **400 Regular**，标题用 **600 SemiBold**，拉开字重与色阶反差 |
| **卡片拥挤、噪音多** | 概览卡片里目标胶囊容易占两行，拖拽手柄常驻右上角；时间轴窄列强拆左右两栏导致标题与标签同时被 `...` 截断 | **舒展通透 + 渐进显露**：加大留白、元信息收敛为单行、拖拽手柄与快捷操作悬停才现；时间轴日程块改为**纵向三层自适应排布** |
| **表面层级偏平** | 侧栏、顶栏、看板列与表单分组的明度级差较弱，浅色边界略散，深色卡片发闷 | 明确 **5 级表面层级**（`surface-0..4` + `surface-lane`），双方案分别用「北欧冷蓝轻清透」和「瓷白/曜石石墨微高光」建立清晰纵深 |
| **双端风格不统一** | Windows 为 8px 圆角 + 圆形勾选 + 灰字元信息；Android 为 14dp 圆角 + 圆角方框勾选 + 彩色胶囊流 | 统一为**轻圆润现代风**：桌面 `10px` / 安卓 `12dp` 卡片圆角，双端统一**圆形勾选框**与语义字阶 |

**性能底线（与 `nord-frost-ui` 保持一致）**：不使用实时模糊（`BlurEffect` / `backdrop-filter` / `RenderEffect`），不使用大面积彩色发光阴影，动效统一 `90ms / 150ms / 225ms` 无过冲曲线。

---

## 二、纯原生字体体系与 9 级语义字阶

### 2.1 字体栈

| 平台 | 字体栈 | 说明 |
|---|---|---|
| Windows / Web 原型（桌面） | `'Segoe UI Variable Text', 'Segoe UI', 'Microsoft YaHei UI', -apple-system, 'PingFang SC', sans-serif` | 优先使用 Win11 可变字体与雅黑 UI，零安装包增量 |
| Android（Compose） | `Roboto, 'Noto Sans CJK SC', system-ui, sans-serif` | 遵循系统默认无衬线与中文 Noto，支持字重 400/500/600/700 |

**数字对齐铁律**：所有时间、日期、计数、进度比例、倒计时、时间轴刻度统一启用等宽数字：
- CSS：`font-variant-numeric: tabular-nums; font-feature-settings: "tnum" 1;`
- WPF：`Typography.NumeralAlignment="Tabular"`
- Compose：`fontFeatureSettings = "tnum"`

### 2.2 9 级语义字阶映射

| 语义层级 | 桌面（px） | 安卓（sp） | 字重（Weight） | 行高 | 字距 | 适用场景 |
|---|---:|---:|---:|---:|---:|---|
| `DisplayTimer` | `36px` | `44sp` | `600` | `1.08` | `-0.03em` | 专注页主倒计时（强制 `tnum`） |
| `PageTitle` | `20px` | `22sp` | `600` | `1.30` | `-0.02em` | 各页面标题、弹窗标题 |
| `SectionTitle` | `15px` | `16sp` | `600` | `1.35` | `-0.01em` | 分组标题、设置卡片组头、象限标题 |
| `CardTitle` | `13.5px` | `14.5sp` | `600` | `1.45` | `0` | 任务卡片、目标卡片、分类卡片标题 |
| `Body` | `13px` | `14sp` | `400` | `1.55` | `0` | 备注、正文说明、空状态提示 |
| `UIControl` | `12.5px` | `13.5sp` | `500` | `1.30` | `0` | 按钮、导航项、输入框文字、分段控件 |
| `Eyebrow` | `12px` | `12sp` | `600` | `1.35` | `0.02em` | 档位列头、表头、表单左侧标签 |
| `Meta` | `11.5px` | `12sp` | `400` | `1.40` | `0` | 起止时间、日期、人物/地点、计数（强制 `tnum`） |
| `MicroBadge` | `10.5px` | `11sp` | `500` | `1.20` | `0` | 紧急/重要/逾期/失败微标、红点角标、快捷键 `Kbd` |

---

## 三、双方案视觉 Token 对照

两套方案共享完全一致的布局骨架、字阶、圆角和交互逻辑，核心区别在于**色彩温度、导航选中态、主按钮策略与深色微高光层次**。

### 3.1 核心差异速览

| 维度 | 方案 A：精炼 Nord Frost | 方案 B：现代工具 · Linear 感 |
|---|---|---|
| 气质 | 北欧冷雪与极夜的清透克制，温和耐看 | 瓷白与曜石石墨的建筑级精密感，锐利干练 |
| 浅色画布 | `#EEF2F7`（微冷蓝灰） | `#F7F8F9`（中性瓷白） |
| 深色画布 | `#161921`（Polar Night 极夜蓝黑） | `#0D0E11`（Obsidian Graphite 曜石黑） |
| 侧栏选中态 | 柔和蓝色药丸底 `selection-pill` | 克制中性灰底 + 左侧 `2.5px` 靛蓝指示条 |
| 浅色主按钮 | 矢车菊蓝 `#4A77E5` | 高对比墨黑 `#181A1F`（深色切换为靛蓝 `#5E6AD2`） |
| 深色卡片质感 | 纯净扁平 + 细描边 | 细描边 + 顶部 `1px` 内高光（`inset 0 1px 0 rgba(255,255,255,0.045)`） |

### 3.2 方案 A Token（精炼 Nord Frost）

| Token | 浅色（Snow Storm Refined） | 深色（Polar Night Refined） |
|---|---|---|
| `surface-0` | `#EEF2F7` | `#161921` |
| `surface-1` | `#E6ECF3` | `#11141B` |
| `surface-lane` | `rgba(255, 255, 255, 0.46)` | `rgba(30, 35, 46, 0.48)` |
| `surface-2` | `#FFFFFF` | `#1E232E` |
| `surface-3` | `#F3F6FA` | `#262C39` |
| `surface-4` | `#FFFFFF` | `#2A3140` |
| `border-subtle` | `#DCE3EE` | `#2A3140` |
| `border-strong` | `#C3CEDF` | `#3B4457` |
| `text-primary` | `#1E2633` | `#EEF2F7` |
| `text-secondary` | `#525F75` | `#A3AFC4` |
| `text-tertiary` | `#738096` | `#7C889E` |
| `text-disabled` | `#9AA6B8` | `#566073` |
| `accent` / `hover` | `#4A77E5` / `#3B66D4` | `#749EF2` / `#8BB0F7` |
| `accent-tint` | `rgba(74, 119, 229, 0.11)` | `rgba(116, 158, 242, 0.15)` |
| `on-accent` | `#FFFFFF` | `#0E131C` |
| `selection-pill` | `#D9E5FA` | `#243452` |
| `primary-btn-bg` | `#4A77E5` | `#749EF2` |
| `success` | `#4E9460`（tint `0.12`） | `#93BA82`（tint `0.14`） |
| `warning` | `#C58335`（tint `0.13`） | `#E5C07B`（tint `0.14`） |
| `danger` | `#C75863`（tint `0.12`） | `#DF6E79`（tint `0.14`） |
| `shadow-card` | `0 1px 2px rgba(30,38,51,0.035)` | `0 1px 2px rgba(0,0,0,0.22)` |
| `shadow-hover` | `0 4px 12px rgba(30,38,51,0.065)` | `0 6px 16px rgba(0,0,0,0.30)` |
| `shadow-float` | `0 14px 36px rgba(30,38,51,0.12), 0 2px 8px rgba(30,38,51,0.05)` | `0 16px 40px rgba(0,0,0,0.48)` |

### 3.3 方案 B Token（现代工具 · Linear 感）

| Token | 浅色（Ceramic Monochrome） | 深色（Obsidian Graphite） |
|---|---|---|
| `surface-0` | `#F7F8F9` | `#0D0E11` |
| `surface-1` | `#F1F2F4` | `#090A0D` |
| `surface-lane` | `#F2F3F6` | `#121418` |
| `surface-2` | `#FFFFFF` | `#17191E` |
| `surface-3` | `#F3F4F6` | `#1F2229` |
| `surface-4` | `#FFFFFF` | `#1C1F26` |
| `border-subtle` | `#E5E7EB` | `rgba(255,255,255,0.085)` |
| `border-strong` | `#CFD4DC` | `rgba(255,255,255,0.16)` |
| `text-primary` | `#111318` | `#F4F5F7` |
| `text-secondary` | `#525866` | `#9BA1AE` |
| `text-tertiary` | `#7C828D` | `#6E7482` |
| `text-disabled` | `#A5AAB4` | `#4A4F5B` |
| `accent` / `hover` | `#5E6AD2` / `#4D58C2` | `#7E8AF0` / `#929DF5` |
| `accent-tint` | `rgba(94, 106, 210, 0.10)` | `rgba(126, 138, 240, 0.15)` |
| `on-accent` | `#FFFFFF` | `#FFFFFF` |
| `selection-pill` | `rgba(17, 19, 24, 0.065)` | `rgba(255, 255, 255, 0.08)` |
| `primary-btn-bg` | `#181A1F`（hover `#2C2F38`） | `#5E6AD2`（hover `#6E7AE2`） |
| `success` | `#2E8B57`（tint `0.11`） | `#46B87A`（tint `0.14`） |
| `warning` | `#C27803`（tint `0.11`） | `#E5A93C`（tint `0.14`） |
| `danger` | `#D14343`（tint `0.11`） | `#E55D67`（tint `0.14`） |
| `shadow-card` | `0 1px 2px rgba(17,19,24,0.045)` | `0 1px 2px rgba(0,0,0,0.45), inset 0 1px 0 rgba(255,255,255,0.045)` |
| `shadow-hover` | `0 4px 14px -2px rgba(17,19,24,0.09), 0 1px 3px rgba(17,19,24,0.05)` | `0 8px 20px rgba(0,0,0,0.52), inset 0 1px 0 rgba(255,255,255,0.075)` |
| `shadow-float` | `0 18px 44px -8px rgba(17,19,24,0.16), 0 4px 12px rgba(17,19,24,0.06)` | `0 22px 54px rgba(0,0,0,0.72), inset 0 1px 0 rgba(255,255,255,0.08)` |

### 3.4 12 色目标分类调色板（双方案共用，低饱和耐看）

`#4A77E5`（矢车菊蓝） · `#5E81AC`（霜蓝） · `#4B938B`（鼠尾草青） · `#5C9A64`（极光苔绿） · `#82962E`（橄榄青） · `#C58335`（暖赭） · `#CC7A5E`（陶土珊瑚） · `#C75863`（赤陶红） · `#B35C82`（玫瑰粉） · `#946E94`（极光梅） · `#7869BF`（柔薰衣草） · `#5E6B7D`（极地石板）

---

## 四、统一几何与卡片解剖规范

### 4.1 几何与间距

| 元素 | Windows 桌面端 | Android 移动端 |
|---|---|---|
| 任务/目标/分类卡片圆角 | `10px` | `12dp` |
| 档位列 / 四象限容器圆角 | `12px` | `14dp` |
| 弹窗 / 浮层圆角 | `14px` | `16dp`（BottomSheet 顶部 `20dp`） |
| 按钮 / 输入框圆角 | `7px` | `8dp` |
| 导航项圆角 | `8px` | `10dp`（指示胶囊 `9999px`） |
| 微标签圆角 | `5px` | `6dp` |
| 开关 / 状态徽章 / 勾选框 | `9999px` | `9999px` |
| 卡片内边距 | `12px 14px` | `14dp 16dp` |
| 卡片垂直间距 | `10px` | `10dp` |
| 勾选框尺寸 | `16px`（1.4px 描边） | `20dp`（包裹 `48dp` 触控热区） |

### 4.2 任务卡片结构（概览 / 截止 / 未来 / 逾期 / 四象限共用）

1. **主行**：`[圆形勾选框]` + `[6px 目标色点（可选）+ 13.5px SemiBold 标题]` + `[右上渐进操作组：快速专注 + 6 点拖拽手柄，默认透明，悬停 90ms 浮现]`。
2. **次行（单行收敛元信息，间距 6px）**：
   - 时间（定时任务使用轻主色底等宽时间微标 + 小铃铛）
   - 重复周期（简短文字如 `每周`）
   - 目标归属（收敛为单行轻点 + 截断文字，禁止占满两行厚灰块）
   - 标签 / 人物 / 地点（极简微胶囊）
   - 状态微标（仅在激活时出现：紧急 / 重要 / 逾期 / 失败）
3. **展开态**：单击平滑下展，显示完整目标路径、`surface-3` 内嵌备注框、可增删标签、紧急/重要切换及「编辑详情 ↗ / 删除」操作。

### 4.3 时间轴日程块重构（纵向三层自适应）

彻底取消旧版窄列左右分栏（标题与标签各自挤成 `...`），改为 **`3px` 左侧色条 + 极轻色洗底 + 按高度自适应**：

- **高块（≥ 56px，如 60–90 分钟）**：标题占满整行（最多 2 行）→ 等宽起止时间 + 提醒铃铛 → 底部单行紧凑目标/标签。
- **中块（36–55px，如 40–50 分钟）**：单行标题 → 起止时间 + 首个标签圆点。
- **极矮块（< 36px，如 25 分钟）**：单行左右排布 `[标题 ellipsis]` + `[起始时间 14:00]`，绝不露半行字。

### 4.4 动效规范

- `xs = 90ms`（悬停底色、边框提亮、渐进操作显露）
- `s = 150ms`（勾选填充、开关滑块、按钮按压 `0.97`、展开折叠）
- `m = 225ms`（页面切入 `8px` 微移淡入、弹窗与 BottomSheet 进出）
- 曲线：`cubic-bezier(0.4, 0, 0.2, 1)`，禁止弹簧过冲与回弹。

---

## 五、后续客户端分阶段落地清单（选定方案后执行）

> 以下步骤**当前未执行**，待你审阅两份 HTML 原型并选定最终方案后再启动。

1. **Windows 端（`src/DayNew.App/`）**：
   - 更新 `Themes/Light.xaml` 与 `Themes/Dark.xaml`（严格保持双端 Token Key 完全一致，并视选定方案补充 `SurfaceLane`、`PrimaryBtnBg`、`CardHighlight` 等键）。
   - 更新 `Themes/Styles.xaml`：`AppFont` 切至原生字体栈，重构 9 级语义文本样式与 `CheckDot` 圆形勾选、10px `CardBorder`、导航指示态。**注：原有 `Assets/Fonts/` 下字体文件在未获你明确许可前予以保留，仅取消样式引用或按需再决定是否清理。**
   - 更新 `Views/MainWindow.xaml`：重构 `TaskCardTemplate`（留白、渐进显露操作组、单行收敛元信息）、时间轴日程块模板（改为纵向三层自适应）、以及各页标题栏与弹窗分组留白。
   - 同步刷新 `Views/FocusMiniWindow.xaml`、`Views/McpDeleteConfirmWindow.xaml` 与主题切换时的时间轴画刷。
2. **Android 端（`android/app/`）**：
   - 更新 `ui/theme/NordFrostTheme.kt`（补齐 `surfaceLane`、`primaryBtnBg` 等与桌面端完全对应的 Token）与 `ui/theme/Type.kt`（完整 9 级 Material3 + 自定义语义字阶）。
   - 更新 `ui/components/ScheduleCard.kt`：`RoundedCornerShape(12.dp)`、`20.dp` 圆形勾选（保留 `48.dp` 热区）、精简元信息胶囊与 `tnum` 对齐。
   - 统一 `TimelineScreen.kt`、`FocusScreen.kt`、`GoalsScreen.kt`、`CatalogScreen.kt` 与两款 Glance 桌面小组件配色圆角。
3. **验证与回归**：
   - Windows 端编译并实机检查深/浅色、最大化、拖拽开缝与各弹窗。
   - Android 端跑通 `:core-sync:test` 与 `:app:assembleDebug`，核对真机/模拟器触控热区与深浅色对比度。
