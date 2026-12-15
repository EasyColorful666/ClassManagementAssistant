// GitHub 访问与产物选择的公共逻辑，被 api/latest.js 和 api/download.js 共用。
// 不依赖任何第三方包；Vercel 的 Node 18+ 自带 fetch。

export const OWNER = (process.env.GITHUB_OWNER || 'EasyColorful666').trim();
export const REPO = (process.env.GITHUB_REPO || 'ClassManagementAssistant').trim();
export const WORKFLOW_FILE = (process.env.GITHUB_WORKFLOW || 'release.yml').trim();
export const TOKEN = (process.env.GITHUB_TOKEN || '').trim();

/**
 * GitHub Release 下载加速前缀（ghproxy 系规则：前缀 + 原始 GitHub 链接）。
 * 默认 https://v4.gh-proxy.org/ ；配 GH_PROXY 可换节点 / 留空关闭加速。
 */
export const GH_PROXY = (() => {
  const raw = process.env.GH_PROXY === undefined ? 'https://v4.gh-proxy.org/' : process.env.GH_PROXY;
  const v = String(raw).trim();
  if (!v) return '';
  return v.endsWith('/') ? v : `${v}/`;
})();

const API = 'https://api.github.com';

/** 给 GitHub 下载链接套加速前缀；非 GitHub 链接、已套过前缀的不重复处理 */
export function withProxy(url) {
  const u = String(url || '').trim();
  if (!u || !GH_PROXY) return u;
  if (u.startsWith(GH_PROXY)) return u;
  if (!/^https:\/\/(www\.)?github\.com\//i.test(u)) return u;
  return GH_PROXY + u;
}

/** 允许任意来源读取（App 或浏览器直接请求） */
export function setCors(res) {
  res.setHeader('Access-Control-Allow-Origin', '*');
  res.setHeader('Access-Control-Allow-Methods', 'GET,HEAD,OPTIONS');
  res.setHeader('Access-Control-Allow-Headers', 'Content-Type');
}

function ghHeaders(extra = {}) {
  const headers = {
    'User-Agent': 'cma-update-api',
    'Accept': 'application/vnd.github+json',
    'X-GitHub-Api-Version': '2022-11-28',
    ...extra,
  };
  if (TOKEN) headers.Authorization = `Bearer ${TOKEN}`;
  return headers;
}

/** 查询参数或简写 → x64 / x86（默认 x86：32 位包在 32/64 位系统都能跑） */
export function normalizeArch(value) {
  const k = String(value || '').trim().toLowerCase();
  if (['x64', '64', '64位', 'amd64', 'win-x64', 'x86_64'].includes(k)) return 'x64';
  return 'x86';
}

/** 从文件名 / 产物名里判断是 64 位还是 32 位 */
export function archOf(name) {
  const s = String(name || '').toLowerCase();
  if (/(^|[^a-z0-9])(x64|amd64|win-x64|x86_64|64位|64bit|64-bit)([^a-z0-9]|$)/.test(s)) {
    return 'x64';
  }
  if (/(^|[^a-z0-9])(x86|i386|win32|win-x86|32位|32bit|32-bit)([^a-z0-9]|$)/.test(s)) {
    return 'x86';
  }
  if (s.includes('x64') || s.includes('amd64') || s.includes('64位')) return 'x64';
  if (s.includes('x86') || s.includes('32位')) return 'x86';
  return '';
}

export function versionFromTag(tag) {
  const raw = String(tag || '').trim().replace(/^v/i, '');
  const cut = raw.search(/[-+ ]/);
  return cut >= 0 ? raw.slice(0, cut) : raw;
}

export function pickArch(downloads, arch) {
  const first = normalizeArch(arch);
  const second = first === 'x86' ? 'x64' : 'x86';
  return downloads[first] || downloads[second] || Object.values(downloads)[0] || null;
}

export function resolveBaseUrl(req) {
  const proto = String(req.headers['x-forwarded-proto'] || 'https').split(',')[0].trim();
  const host = String(req.headers['x-forwarded-host'] || req.headers.host || '').split(',')[0].trim();
  return host ? `${proto}://${host}` : '';
}

async function fetchJson(url) {
  const r = await fetch(url, { headers: ghHeaders(), cache: 'no-store' });
  let body = null;
  try {
    body = await r.json();
  } catch {
    body = null;
  }
  return { status: r.status, ok: r.ok, body };
}

/** 最新 Release（没有发布过时返回 null） */
export async function fetchLatestRelease() {
  const r = await fetchJson(`${API}/repos/${OWNER}/${REPO}/releases/latest`);
  if (r.status === 404) return null;
  if (!r.ok || !r.body) {
    throw new Error(`GitHub Releases API 返回 ${r.status}${TOKEN ? '' : '（可配置 GITHUB_TOKEN 避免限流）'}`);
  }

  const j = r.body;
  const assets = (Array.isArray(j.assets) ? j.assets : [])
    .filter((a) => a && /\.(zip|exe)$/i.test(a.name || ''))
    .map((a) => ({
      name: a.name,
      size: a.size || 0,
      url: withProxy(a.browser_download_url),
      arch: archOf(a.name),
    }))
    .filter((a) => a.url);

  return {
    version: versionFromTag(j.tag_name),
    tag: j.tag_name || '',
    publishedAt: j.published_at || '',
    notes: j.body || '',
    htmlUrl: j.html_url || '',
    assets,
  };
}

/**
 * 回退：如果还没有 Release，就读 Actions 最近一次成功运行的产物（需要 GITHUB_TOKEN）。
 * 产物名由 workflow 写成 ClassManagementAssistant-v{版本}-win-x64 / win-x86。
 */
export async function fetchLatestArtifacts() {
  if (!TOKEN) return null;

  const runs = await fetchJson(
    `${API}/repos/${OWNER}/${REPO}/actions/workflows/${encodeURIComponent(WORKFLOW_FILE)}/runs?status=success&per_page=8`,
  );
  if (!runs.ok || !runs.body || !Array.isArray(runs.body.workflow_runs)) return null;

  for (const run of runs.body.workflow_runs) {
    const arts = await fetchJson(`${API}/repos/${OWNER}/${REPO}/actions/runs/${run.id}/artifacts?per_page=30`);
    if (!arts.ok || !arts.body || !Array.isArray(arts.body.artifacts)) continue;

    const downloads = {};
    let version = '';
    for (const a of arts.body.artifacts) {
      if (!a || a.expired || !a.id) continue;
      const arch = archOf(a.name);
      if (!arch || downloads[arch]) continue;

      const m = String(a.name || '').match(/(\d+\.\d+\.\d+)/);
      if (m && !version) version = m[1];

      downloads[arch] = {
        name: `${a.name}.zip`,
        size: a.size_in_bytes || 0,
        artifactId: a.id,
        runId: run.id,
        updatedAt: a.updated_at || run.updated_at || '',
      };
    }

    if (Object.keys(downloads).length > 0) {
      return {
        version: version || '0.0.0',
        updatedAt: run.updated_at || '',
        runId: run.id,
        downloads,
      };
    }
  }

  return null;
}

/** 下载时解析：优先 Release 资产，其次 Actions 产物的临时签名地址 */
export async function resolveDownload(arch) {
  const release = await fetchLatestRelease();
  if (release && release.assets.length > 0) {
    const downloads = {};
    for (const a of release.assets) {
      if (a.arch && !downloads[a.arch]) downloads[a.arch] = a;
    }
    const chosen = pickArch(downloads, arch);
    if (chosen) return { source: 'release', url: chosen.url, name: chosen.name, size: chosen.size };
  }

  if (!TOKEN) return null;
  const artifacts = await fetchLatestArtifacts();
  if (!artifacts) return null;
  const chosen = pickArch(artifacts.downloads, arch);
  if (!chosen) return null;

  const r = await fetch(`${API}/repos/${OWNER}/${REPO}/actions/artifacts/${chosen.artifactId}/zip`, {
    headers: ghHeaders(),
    redirect: 'manual',
    cache: 'no-store',
  });
  const location = r.headers.get('location');
  if (location) return { source: 'artifact', url: location, name: chosen.name, size: chosen.size };
  return null;
}
