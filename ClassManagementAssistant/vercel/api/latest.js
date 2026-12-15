import {
  OWNER,
  REPO,
  WORKFLOW_FILE,
  TOKEN,
  setCors,
  normalizeArch,
  archOf,
  versionFromTag,
  pickArch,
  resolveBaseUrl,
  fetchLatestRelease,
  fetchLatestArtifacts,
} from '../lib/github.js';

/**
 * GET /api/latest
 *
 * 返回最新可用的单文件 exe 产物信息（Release 资产优先，Actions 产物兜底）。
 * 查询参数：
 *   arch=x86|x64  选择优先返回哪个架构（默认 x86，32 位包在 32/64 位系统都能跑）
 *   redirect=1    不返回 JSON，直接 302 到下载地址
 */
export default async function handler(req, res) {
  setCors(res);
  if (req.method === 'OPTIONS') return res.status(204).end();
  if (req.method !== 'GET' && req.method !== 'HEAD') {
    return res.status(405).json({ ok: false, error: 'Method Not Allowed' });
  }

  const arch = normalizeArch(req.query?.arch);
  const wantRedirect = String(req.query?.redirect || '') === '1';

  try {
    // 1) 最新 Release（由 GitHub Actions 在打 tag / 手动触发时创建）
    const release = await fetchLatestRelease();
    if (release && release.assets.length > 0) {
      const assets = release.assets;
      const downloads = {};
      for (const a of assets) {
        if (!a.arch || !downloads[a.arch]) {
          downloads[a.arch || 'any'] = { name: a.name, size: a.size, url: a.url, arch: a.arch || 'any' };
        }
      }

      const chosen = pickArch(
        Object.fromEntries(Object.entries(downloads).filter(([k]) => k === 'x86' || k === 'x64')),
        arch,
      ) || assets[0];

      if (wantRedirect && chosen) {
        res.setHeader('Cache-Control', 'no-store');
        res.setHeader('Location', chosen.url);
        return res.status(302).end();
      }

      res.setHeader('Cache-Control', 'public, s-maxage=300, stale-while-revalidate=600');
      return res.status(200).json({
        ok: true,
        version: release.version,
        tag: release.tag,
        publishedAt: release.publishedAt,
        notes: release.notes,
        htmlUrl: release.htmlUrl,
        source: 'release',
        archive: 'zip',
        filename: chosen?.name || '',
        size: chosen?.size || 0,
        downloadUrl: chosen?.url || '',
        downloads,
        assets: assets.map((a) => ({
          name: a.name,
          size: a.size,
          arch: a.arch || '',
          url: a.url,
        })),
      });
    }

    // 2) 兜底：Actions 最近一次成功构建的产物（需要 GITHUB_TOKEN）
    const artifacts = await fetchLatestArtifacts();
    if (artifacts && Object.keys(artifacts.downloads).length > 0) {
      const base = resolveBaseUrl(req);
      const downloads = {};
      for (const [key, item] of Object.entries(artifacts.downloads)) {
        downloads[key] = {
          name: item.name,
          size: item.size,
          arch: key,
          updatedAt: item.updatedAt,
          url: `${base}/api/download?arch=${encodeURIComponent(key)}`,
        };
      }

      const chosen = pickArch(downloads, arch);
      if (wantRedirect && chosen) {
        res.setHeader('Cache-Control', 'no-store');
        res.setHeader('Location', chosen.url);
        return res.status(302).end();
      }

      res.setHeader('Cache-Control', 'no-store');
      return res.status(200).json({
        ok: true,
        version: artifacts.version,
        tag: `v${artifacts.version}`,
        publishedAt: artifacts.updatedAt,
        notes: '',
        htmlUrl: `https://github.com/${OWNER}/${REPO}/actions`,
        source: 'artifact',
        archive: 'zip',
        filename: chosen?.name || '',
        size: chosen?.size || 0,
        downloadUrl: chosen?.url || '',
        downloads,
        assets: Object.entries(downloads).map(([key, item]) => ({
          name: item.name,
          size: item.size,
          arch: key,
          url: item.url,
        })),
      });
    }

    res.setHeader('Cache-Control', 'no-store');
    return res.status(404).json({
      ok: false,
      error: TOKEN
        ? `仓库 ${OWNER}/${REPO} 还没有可用的 Release 或 Actions 产物，请先运行 ${WORKFLOW_FILE}。`
        : `仓库 ${OWNER}/${REPO} 还没有 Release 或 Actions 产物；配置 GITHUB_TOKEN 后可读取 Actions 产物。`,
    });
  } catch (err) {
    res.setHeader('Cache-Control', 'no-store');
    return res.status(502).json({ ok: false, error: String((err && err.message) || err) });
  }
}
