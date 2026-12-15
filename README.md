# 班级管理助手（ClassManagementAssistant）

仿「班级优化大师」的本地化班级管理软件：学生加减分、光荣榜、积分记录、奖品兑换、批量导入、数据备份恢复，
并内置英语单词听写（仿希沃白板听写界面，离线 Piper 神经语音）。

- 技术栈：C# / .NET 10 / WPF / HandyControl / SQLite / ClosedXML
- 所有数据只存本机（`%APPDATA%\ClassManagementAssistant`），完全离线可用
- 界面适配触控屏：整页划动滚动、悬浮球开关主窗口、单实例限制

## 目录结构

```
ClassManagementAssistant/        主程序工程
  Services/Dictation/            听写语音（Piper + SAPI 兜底 + 音频后处理）
  Views/ ViewModels/             界面与逻辑
  ReleaseTools/                  环境体检.exe 等打包辅助工具
vercel/                          更新接口（Vercel Serverless，零依赖）
.github/workflows/release.yml    GitHub Actions：构建单文件 exe 并发布 Release
```

## 构建与发布

本地构建：

```powershell
cd ClassManagementAssistant
dotnet publish ClassManagementAssistant.csproj -c Release -r win-x86 --self-contained true `
  -p:PublishSingleFile=true -o ..\out\win-x86
```

GitHub Actions（`.github/workflows/release.yml`）：

- push 到 `master`：自动构建 64 位 / 32 位单文件 exe 包（内含 `dictation\`、`piper\` 与诊断工具）并上传 Artifact
- push `v*` tag 或手动触发并填写 `tag`：额外创建 GitHub Release 并附上两个 zip 包

## 自动检查更新 & Vercel 更新接口

- 客户端：启动后后台查询最新版本，发现新版本才询问下载；也可在「设置 → 关于 → 检查更新」手动检查。
- 更新源：默认直接查 GitHub 最新 Release；在「设置 → 关于 → 更新检查地址」填入 Vercel 接口地址即可走自建接口。
- 下载加速：返回的 Release 下载链接统一套 `https://v4.gh-proxy.org/` 前缀（Vercel 侧可用环境变量 `GH_PROXY` 更换/关闭），客户端解析 GitHub 直链时同样自动套前缀。
- Vercel 接口见 [`vercel/`](vercel/README.md)，部署时 Root Directory 选 `vercel`：

| 接口 | 说明 |
|---|---|
| `GET /api/latest` | 返回最新单文件 exe 包信息（`version`、`downloadUrl`、`downloads.x86/x64` …） |
| `GET /api/latest?arch=x64&redirect=1` | 直接 302 到对应架构的下载地址 |
| `GET /api/download?arch=x86` | 302 下载最新包（Release 直链；无 Release 时用 Token 换 Actions 产物链接） |

## 版本

当前版本 **v1.2.6**：听写选词默认全部不勾选（全部显示，由老师自己挑词）；下载走 GitHub 加速；修复听写音频头尾截断/不清晰；新增自动检查更新与 Vercel 更新接口。
