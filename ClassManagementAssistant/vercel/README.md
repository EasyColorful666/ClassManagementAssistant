# 班级管理助手 · 更新接口（Vercel）

一个零依赖的 Vercel Serverless 项目：返回 GitHub 仓库 `EasyColorful666/ClassManagementAssistant`
最新的 **单文件 exe 发布包**（由 GitHub Actions 构建）。

## 接口

| 路径 | 说明 |
|---|---|
| `GET /api/latest` | 返回 JSON：`version`、`downloadUrl`、`downloads.x86 / x64`、`filename`、`size`、`notes` … |
| `GET /api/latest?arch=x64` | 优先选 64 位包（默认 `x86`，32 位包在 32/64 位系统都能跑） |
| `GET /api/latest?redirect=1` | 直接 302 跳到最新包下载地址 |
| `GET /api/download?arch=x86` | 302 跳到最新包下载地址（Release 资产直链；没有 Release 时用 Token 换 Actions 产物签名链接） |

数据来源优先级：
1. **GitHub Releases 最新版**的资产（`.zip` / `.exe`，由 Actions 在打 `v*` tag 或手动触发时创建）；
2. 没有 Release 时，回退到 Actions 工作流 `release.yml` 最近一次成功构建的产物（这一步需要 `GITHUB_TOKEN`）。

## 部署

### 方式一：Vercel 网站（推荐）

1. 把本项目推到 GitHub 后，在 [Vercel](https://vercel.com/new) 导入 `ClassManagementAssistant` 仓库；
2. **Root Directory** 选 `vercel`（重要），Framework Preset 选 `Other`；
3. 在 Environment Variables 里按需添加（可选）：

| 变量 | 必填 | 默认值 | 说明 |
|---|---|---|---|
| `GITHUB_TOKEN` | 否 | 空 | 回退读取 Actions 产物、提高 GitHub API 限流额度时需要；公开仓库经典 Token 勾 `public_repo` 即可 |
| `GH_PROXY` | 否 | `https://v4.gh-proxy.org/` | GitHub Release 下载加速前缀；填 `https://v4.gh-proxy.org/` 等 ghproxy 系地址，留空则返回 GitHub 原始直链 |
| `GITHUB_OWNER` | 否 | `EasyColorful666` | 仓库所有者 |
| `GITHUB_REPO` | 否 | `ClassManagementAssistant` | 仓库名 |
| `GITHUB_WORKFLOW` | 否 | `release.yml` | Actions 工作流文件名 |

4. Deploy 后得到 `https://<你的项目>.vercel.app`。

> 下载加速：接口返回的 Release 资产链接会自动套上 `GH_PROXY` 前缀（例如
> `https://v4.gh-proxy.org/https://github.com/.../releases/download/...`），
> 浏览器和应用内下载都会走加速节点；Actions 产物回退链路由 GitHub 临时签名地址提供，不受该前缀影响。

### 方式二：Vercel CLI

```bash
cd vercel
npx vercel --prod
# 提示设置环境变量：npx vercel env add GITHUB_TOKEN production
```

## 部署后验证

```bash
curl -s https://<你的项目>.vercel.app/api/latest
curl -sI "https://<你的项目>.vercel.app/api/download?arch=x86"
```

## 填进客户端

在班级管理助手 → 设置 → 关于 → 「更新检查地址」填入：

```
https://<你的项目>.vercel.app/api/latest
```

留空时客户端会直接查 GitHub 最新 Release（同一个仓库，不经过 Vercel 也能用）。
