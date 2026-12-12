# OUC 校园网自动认证工具

**[下载 Windows 版 EXE（v1.0.0）](https://github.com/Distance-CC/OUC-CampusAuth/releases/download/v1.0.0/OUC-CampusAuth-1.0.exe)** · **[下载源码 ZIP](https://github.com/Distance-CC/OUC-CampusAuth/archive/refs/tags/v1.0.0.zip)**

适用于中国海洋大学校园网。程序支持有线和无线认证、状态查询、断线后重新认证和托盘运行。

## 使用

1. 连接校园网，下载并双击 EXE。选择有线或无线认证，再选择对应网卡或 WiFi。
2. 输入自己的校园网账号和密码，点击「立即认证」。确认成功后，可按需开启自动认证。
3. 勾选「记住密码」时，程序使用 Windows 当前用户的保护机制加密密码。按 F1 打开使用说明。

## 源码与构建

仓库中的 C# 源码和资源从发布版 1.0 EXE 恢复。Release 附件保留原始 EXE。恢复后的工程已通过编译，重新构建所得文件的哈希会与原始 EXE 不同。

在装有 .NET Framework 4.8 的 Windows 10 或 11 上，从仓库目录运行 `./build.ps1`。生成文件位于 `dist/OUC-CampusAuth-1.0.exe`。

Lucide 图标的许可文本见 [IscsNas.Lucide.License](IscsNas.Lucide.License)。
