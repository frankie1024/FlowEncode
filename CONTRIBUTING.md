# Contributing to FlowEncode

Thank you for your interest in FlowEncode. This guide covers how to report issues, discuss workflows, build locally, and submit pull requests.

> 中文说明见下文：[参与贡献（简体中文）](#参与贡献简体中文)。

## Ways to Contribute

- **Share templates and workflows**: Use [GitHub Discussions](https://github.com/frankie1024/FlowEncode/discussions) for encoding templates (`.profile`), VapourSynth scripts, quality-metric setups, and general questions.
- **Report bugs**: Open a [Bug Report](https://github.com/frankie1024/FlowEncode/issues/new?template=bug_report.yml) with your FlowEncode version, Windows build, reproduction steps, and logs (strip private paths or tokens first).
- **Suggest improvements**: Open a [Feature Request](https://github.com/frankie1024/FlowEncode/issues/new?template=feature_request.yml) explaining the workflow problem you want to solve.
- **Submit code or docs**: Fork the repository, create a feature branch from `main`, and open a Pull Request.

## Local Development Setup

You do **not** need Visual Studio installed to build and test FlowEncode locally.

### Requirements

- Windows 10 (1809 / build 17763) or Windows 11 x64
- [.NET 10 SDK](https://dotnet.microsoft.com/download/dotnet/10.0) (x64)
- Git and PowerShell

### Build and Test

```powershell
# Build the WinUI 3 app and all projects (Debug / Release)
.\scripts\build.ps1 -Configuration Debug
.\scripts\build.ps1 -Configuration Release

# Run the unit test suite
dotnet test .\FlowEncode\FlowEncode.Domain.Tests\FlowEncode.Domain.Tests.csproj -c Release
```

`scripts/build.ps1` uses Visual Studio MSBuild if present and automatically falls back to `dotnet msbuild` when Visual Studio is not installed.

Package versions are managed centrally in [Directory.Packages.props](./Directory.Packages.props).

## Pull Request Guidelines

- Keep changes focused on one issue or feature per PR.
- Run `.\scripts\build.ps1 -Configuration Release` and the test suite before opening a PR.
- Keep `packages.lock.json` updated whenever package references change; CI restores with `/p:RestoreLockedMode=true`.
- Keep Chinese and English user-facing copy aligned when adding or changing UI text or documentation, describing actual behavior and limitations clearly.
- **Licensing boundary**: FlowEncode is licensed under `GPL-3.0-only`. Do not commit or bundle proprietary or license-restricted binaries (such as Dolby Encoding Engine / DEE). External tools remain under their own licenses; see [docs/THIRD_PARTY_LICENSES.md](./docs/THIRD_PARTY_LICENSES.md).

---

## 参与贡献（简体中文）

欢迎参与 FlowEncode 的讨论、反馈和开发。

### 参与方式

- **分享配置与讨论问题**：压制模板（`.profile`）、VapourSynth 脚本、画质指标经验和日常使用问题，请发在 [GitHub Discussions](https://github.com/frankie1024/FlowEncode/discussions)。
- **反馈 Bug**：使用 [Bug 报告模板](https://github.com/frankie1024/FlowEncode/issues/new?template=bug_report.yml)，附上 FlowEncode 版本、Windows 版本、复现步骤和日志（提交前请清理私人路径和敏感信息）。
- **提出建议**：使用 [功能建议模板](https://github.com/frankie1024/FlowEncode/issues/new?template=feature_request.yml) 说明具体的使用场景和需求。
- **提交代码或文档**：从 `main` 切出新分支完成修改后提交 Pull Request。

### 本地构建环境

本地开发只需以下环境，无需安装 Visual Studio：

- Windows 10（1809 / build 17763）或 Windows 11 x64
- [.NET 10 SDK](https://dotnet.microsoft.com/download/dotnet/10.0)（x64）
- Git 与 PowerShell

```powershell
# 构建全部项目（支持 Debug / Release）
.\scripts\build.ps1 -Configuration Debug
.\scripts\build.ps1 -Configuration Release

# 运行单元测试
dotnet test .\FlowEncode\FlowEncode.Domain.Tests\FlowEncode.Domain.Tests.csproj -c Release
```

若本机装有 Visual Studio，构建脚本会调用 VS MSBuild；未安装时会自动回退到 `dotnet msbuild`。NuGet 依赖版本统一定义在 [Directory.Packages.props](./Directory.Packages.props)。

### PR 提交说明

- 单个 PR 聚焦解决一个问题或一项功能。
- 提交前确认 `.\scripts\build.ps1 -Configuration Release` 构建无错误，且测试通过。
- 修改 NuGet 依赖后需同步更新对应项目的 `packages.lock.json`（CI 默认启用锁定模式还原）。
- 修改界面文字或用户文档时，请保持中英文含义一致，文案直接说明实际可用的行为与限制。
- **许可证边界**：本仓库源码采用 `GPL-3.0-only`，请勿提交或附带受授权限制的第三方专有二进制文件（例如 Dolby Encoding Engine / DEE）。第三方工具许可证说明见 [docs/THIRD_PARTY_LICENSES.md](./docs/THIRD_PARTY_LICENSES.md)。
