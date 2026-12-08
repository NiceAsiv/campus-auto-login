<p align="center"><img src="assets/logo.png" width="120" alt="CampusAutoLogin logo"></p>

# 校园网自动连接 · CampusAutoLogin

[![CI](https://github.com/NiceAsiv/campus-auto-login/actions/workflows/ci.yml/badge.svg)](https://github.com/NiceAsiv/campus-auto-login/actions/workflows/ci.yml)
[![License: MIT](https://img.shields.io/badge/license-MIT-blue.svg)](LICENSE)

Windows 校园网自动连接工具：连接指定 Wi-Fi，检测联网状态，并在认证失效后自动登录。提供 WPF / XAML 图形界面、托盘运行和开机自启的系统服务。

**[下载安装包](https://github.com/NiceAsiv/campus-auto-login/releases/latest) · [使用说明](docs/USAGE.zh-CN.md) · [更新日志](docs/CHANGELOG.md)**

![WPF 配置界面，无真实账号](docs/images/wpf-interface.png)

## 功能

- 配置 Wi-Fi 名称、Wi-Fi 密码、网页认证账号密码及可选认证地址。
- Windows 服务常驻，开机后无需登录桌面即可开始检测。
- 最小化或点击关闭时隐藏到托盘；双击托盘图标恢复窗口。
- 托盘菜单“彻底退出（停止检测）”会停止本次服务并退出界面，下一次开机仍自动启动。
- 自选安装目录，升级自动填入已有目录并保留账号配置。
- 使用 Windows DPAPI 加密保存密码，日志不记录密码或原始认证响应。
- 提供开始菜单、系统卸载入口、故障重试和认证拒绝暂停机制。
- WPF 自动布局：标签与输入框分别排布，窄窗口自动切换单列，长页面滚动，保存操作固定在底部。
- 有线模式、自定义表单、联网探测和诊断报告导出。

## 适配范围

当前内置 `XJTUEIE_5G` 使用的 **PortalServer / webAuthAction** 认证流程，另提供普通账号密码 **POST 表单**适配器：可配置登录路径、账号密码字段及静态 JSON 参数。有线模式跳过 Wi-Fi 管理。**不保证其他学校仅更换网址就能使用**；需要动态 CSRF 表单字段、深澜挑战加密、Dr.COM 特殊协议、短信或验证码的系统需专门适配。自定义表单未通过联网验证会暂停提交，避免账号锁定。

支持 Windows 10 / 11 x64，依赖系统自带 .NET Framework 4.x、Windows PowerShell 5.1 和 WLAN AutoConfig。安装和管理系统服务需要管理员权限。

## 快速开始

1. 从 Releases 下载 `CampusAutoLogin-Setup-版本号.exe`。
2. 安装到程序专用目录，从开始菜单打开。
3. 填写 Wi-Fi 与认证信息，点击“保存并启用服务”。
4. 最小化或关闭窗口即可托盘运行；完整卸载使用 Windows“已安装的应用”。

升级前请从旧程序托盘菜单选择“彻底退出（停止检测）”。较早版本没有托盘功能时，直接关闭配置窗口即可。

## 从源码构建

在 Windows PowerShell 中运行：

```powershell
git clone https://github.com/NiceAsiv/campus-auto-login.git
cd campus-auto-login
powershell.exe -NoProfile -ExecutionPolicy Bypass -File .\scripts\build.ps1
powershell.exe -NoProfile -ExecutionPolicy Bypass -File .\scripts\test.ps1 -SkipBuild
```

构建安装程序需要 [Inno Setup 6](https://jrsoftware.org/isinfo.php)：

```powershell
powershell.exe -NoProfile -ExecutionPolicy Bypass -File .\scripts\build-installer.ps1
```

版本统一由 `VERSION` 管理，输出到 `artifacts/<版本>/`。安装包附带 SHA-256 校验文件。PNG 和多尺寸 ICO 已包含在仓库；更换 PNG 后可运行 `scripts/build-icons.ps1` 重建 ICO。

## 仓库结构

```text
assets/       Logo 与 Windows 图标
src/          WPF / XAML 界面、Windows 服务宿主、认证引擎
installer/    安装、升级、卸载脚本及随附说明
scripts/      构建与离线检查入口
tests/        认证、服务流程、系统账户启动回归检查
docs/         使用说明、更新记录、Logo 生成说明
legacy/       早期脚本入口，仅作兼容保留
.github/      CI、版本发布与问题反馈模板
```

离线检查使用模拟凭据和本机回环服务器，不提交真实登录、不安装服务、不修改实际 Wi-Fi。现有测试覆盖了 72 项断言，其中 WPF 布局检查会渲染三个页面、三种窗口宽度及四种 DPI 输出比例，并检查最小视口的底部操作区。DPI 渲染不能替代实际跨屏缩放测试；真实校园网络认证、开机恢复和安装升级需要在目标电脑验证。

欢迎通过 Issue 反馈可脱敏复现的问题，提交代码前请阅读 [贡献指南](CONTRIBUTING.md)。请勿上传真实账号、密码、配置、抓包或未脱敏日志。安全问题参见 [SECURITY.md](SECURITY.md)。

代码使用 [MIT License](LICENSE)。
