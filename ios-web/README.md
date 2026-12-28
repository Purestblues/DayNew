# 日新 · DayNew iOS 客户端

基于 **React 19 + TypeScript + Capacitor 7 + SwiftUI ActivityKit** 打造的 DayNew iOS 端，采用 **Nord Frost × iOS 液态玻璃** 视觉设计，与 Windows / Android v2 数据及同步协议完全兼容。

## 核心能力

- **全功能日程管理**：概览（五档位推导 + 手势拖拽改期）、24 小时时间轴（按住空白拖出新建、选中后上下双向拖边调时长、自动避让重叠）、三模式沉浸专注（任务倒计时 / 自由正计时 / 自动间歇）、目标与交互式目标树、整理中心（逾期 / 截止日期 / 未来事项 / 四象限 / 标签·人物·地点 / 快捷预设）。
- **防误触表单交互**：所有新建/编辑弹窗开启 `preventAccidentalDismiss`，正文滚动、键盘收起和误点遮罩均不会丢失草稿。
- **真正适配 iPhone 硬件灵动岛（原生 `.ipa`）**：
  - 内置 `DayNewLiveActivityExtension`（SwiftUI + `ActivityKit` + `WidgetKit`），通过 `DayNewIsland` Capacitor 插件实时向 iPhone 硬件灵动岛与锁屏推送 **专注计时 / 当前时间轴时段 / 即将开始时段 / 今日目标进度与逾期角标**。
  - 原生构建通过 `CapacitorHttp` 直连 WebDAV / S3（无需前端代理）。
- **PWA 网页版兼容性**：同样支持在 Safari 中直接预览或「添加到主屏幕」，默认应用内灵动胶囊设为「仅专注时」，避免与硬件灵动岛视觉叠层。

## 在 Windows 上本地预览 / 实测 PWA

```powershell
cd ios-web
npm.cmd install
npm.cmd run dev:iphone
```

> 说明：Windows PowerShell 若拦截 `.ps1`，请使用 `npm.cmd` / `npx.cmd`。

## 自动打包 `.ipa`（GitHub Actions 云端 macOS 编译）

由于 Apple 要求原生 iOS `.ipa` 与 `ActivityKit` 扩展必须在 macOS + Xcode 中编译，本仓库已内置 [`.github/workflows/ios-ipa.yml`](../.github/workflows/ios-ipa.yml)：

1. 将本仓库代码 push 到 GitHub（或 Fork 后推送到你的仓库）。
2. 打开 GitHub 仓库 → **Actions** → 选择 **Build iOS IPA (Dynamic Island ActivityKit)**（推送 `ios-web/**` 时会自动触发，也可点击 **Run workflow** 手动触发）。
3. 等待云端 `macos-15-intel` 编译完成（约 3～5 分钟），在运行结果底部的 **Artifacts** 下载 `DayNew-iOS-unsigned-ipa`，解压得到 **`DayNew-iOS-unsigned.ipa`**。
4. 若推送以 `ios-v` 开头的标签（如 `git tag ios-v1.0.0 && git push origin ios-v1.0.0`），工作流会自动把 `.ipa` 发布到 GitHub **Releases**。

## 侧载安装到 iPhone

`DayNew-iOS-unsigned.ipa` 为未签名构建包（内含主应用及 `DayNewLiveActivityExtension.appex` 硬件灵动岛扩展）：

- **AltStore / SideStore / Sideloadly**（免费 Apple ID 自签，每 7 天续签）：导入 `.ipa` → 输入 Apple ID 自动签名安装。
  > 提示：免费 Apple ID 自签时工具会自动将主应用和灵动岛扩展的 Bundle ID 改写为你的个人前缀。
- **TrollStore（巨魔）**：直接导入永久安装。
- **Xcode（有 Mac 时）**：在 `ios-web` 下执行 `npm run ios:prepare`，再用 Xcode 打开 `ios/App/App.xcodeproj`，给 `App` 和 `DayNewLiveActivityExtension` 两个 Target 选择同一个 Signing Team，连接真机运行。

## 本地测试与构建

```powershell
cd ios-web
npm.cmd run test   # 100% 校验 Windows/Android 黄金同步向量、v2 备份加密及核心规则
npm.cmd run build  # TypeScript 检查 + Vite 生产打包
```
