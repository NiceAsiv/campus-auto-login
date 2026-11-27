# 贡献指南

本项目目前针对 PortalServer 认证流程适配。报告其他学校或厂商问题时，请说明协议差异，不要上传真实认证账号或会话数据。

1. Fork 仓库，从 `main` 创建功能分支。
2. 修改源码；涉及行为变化时补充可离线运行的回归检查。
3. 运行 `scripts/test.ps1`；修改安装流程时运行 `scripts/build-installer.ps1`。
4. 在 Pull Request 中说明问题、修改后的行为和验证结果，区分离线检查与真实系统测试。

代码目录使用 `.editorconfig` 和 `.gitattributes` 约定。Windows PowerShell 5.1 脚本保留 UTF-8 BOM，避免中文被错误解析。版本号统一维护在 `VERSION`；发布前更新 `docs/CHANGELOG.md`。

提交前确认没有真实账号、密码、配置、日志、证书私钥、系统截图或抓包。编译输出留在忽略的 `artifacts/`，安装包通过 Releases 分发。

发布维护流程：确保 CI 通过，再推送与 `VERSION` 一致的 `vX.Y.Z` 标签；Release workflow 将构建、测试并发布安装包和 SHA-256 校验文件。
