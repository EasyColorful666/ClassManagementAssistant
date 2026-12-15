import { setCors, normalizeArch, resolveDownload } from '../lib/github.js';

/**
 * GET /api/download?arch=x86|x64
 *
 * 302 跳转到最新单文件 exe 产物的实际下载地址：
 *   1) Release 资产 → 直接跳 GitHub 公共下载地址（不占 Vercel 带宽，无需 Token）；
 *   2) 没有 Release 时 → 用 GITHUB_TOKEN 换 Actions 产物的临时签名地址再跳转。
 */
export default async function handler(req, res) {
  setCors(res);
  if (req.method === 'OPTIONS') return res.status(204).end();
  if (req.method !== 'GET' && req.method !== 'HEAD') {
    return res.status(405).json({ ok: false, error: 'Method Not Allowed' });
  }

  const arch = normalizeArch(req.query?.arch);

  try {
    const target = await resolveDownload(arch);
    if (!target || !target.url) {
      res.setHeader('Cache-Control', 'no-store');
      return res.status(404).json({ ok: false, error: '还没有可下载的单文件 exe 产物。' });
    }

    res.setHeader('Cache-Control', 'no-store');
    res.setHeader('Location', target.url);
    return res.status(302).end();
  } catch (err) {
    res.setHeader('Cache-Control', 'no-store');
    return res.status(502).json({ ok: false, error: String((err && err.message) || err) });
  }
}
