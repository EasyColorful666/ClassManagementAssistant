using System.Diagnostics;
using System.Net.Http;
using System.Reflection;
using System.Text.Json;

namespace ClassManagementAssistant.Services;

/// <summary>一个可下载的更新包（zip 或 exe）</summary>
public sealed record UpdateAsset(string Arch, string Name, long Size, string Url);

/// <summary>从更新接口拿到的最新版本信息</summary>
public sealed record UpdateInfo
{
    public required string Version { get; init; }
    public string Tag { get; init; } = "";
    public string Notes { get; init; } = "";
    public string DownloadUrl { get; init; } = "";
    public string HtmlUrl { get; init; } = "";
    public string Source { get; init; } = "";
    public List<UpdateAsset> Assets { get; init; } = new();
}

/// <summary>
/// 检查更新。
/// 更新源支持两种返回格式：
///   1) 本项目自带的 Vercel 接口（vercel/api/latest.js）：{ version, downloadUrl, downloads: { x64, x86 } ... }
///   2) GitHub Releases API：{ tag_name, assets: [{ name, browser_download_url }] ... }
/// 没有配置更新地址时直接查 GitHub 最新 Release，配置了就走自定义接口（比如 Vercel）。
/// </summary>
public static class UpdateService
{
    public const string GitHubOwner = "EasyColorful666";
    public const string GitHubRepo = "ClassManagementAssistant";
    public const string DefaultGitHubLatestApi =
        $"https://api.github.com/repos/{GitHubOwner}/{GitHubRepo}/releases/latest";

    /// <summary>GitHub Release 下载加速前缀（ghproxy 规则：前缀 + 原始链接）</summary>
    public const string GitHubProxy = "https://v4.gh-proxy.org/";

    /// <summary>给 GitHub 下载链接套加速前缀；非 GitHub 链接、已套过前缀的不重复处理</summary>
    public static string WithProxy(string? url)
    {
        var u = (url ?? "").Trim();
        if (u.Length == 0) return u;
        if (u.StartsWith(GitHubProxy, StringComparison.OrdinalIgnoreCase)) return u;
        if (!u.StartsWith("https://github.com/", StringComparison.OrdinalIgnoreCase)
            && !u.StartsWith("https://www.github.com/", StringComparison.OrdinalIgnoreCase))
            return u;
        return GitHubProxy + u;
    }

    private static readonly HttpClient Http = CreateClient();

    private static HttpClient CreateClient()
    {
        var client = new HttpClient { Timeout = TimeSpan.FromSeconds(12) };
        client.DefaultRequestHeaders.UserAgent.ParseAdd("ClassManagementAssistant-Updater/1.0");
        client.DefaultRequestHeaders.Accept.ParseAdd("application/json");
        return client;
    }

    /// <summary>当前程序版本（取程序集版本，三段）</summary>
    public static Version CurrentVersion =>
        Assembly.GetExecutingAssembly().GetName().Version ?? new Version(1, 0, 0);

    public static string CurrentVersionText =>
        $"{CurrentVersion.Major}.{CurrentVersion.Minor}.{CurrentVersion.Build}";

    /// <summary>
    /// 更新接口地址：环境变量 CMA_UPDATE_URL &gt; config.json 的 updateApiUrl &gt; GitHub 最新 Release。
    /// </summary>
    public static string ResolveEndpoint()
    {
        var env = Environment.GetEnvironmentVariable("CMA_UPDATE_URL");
        if (!string.IsNullOrWhiteSpace(env) && IsHttpUrl(env)) return env.Trim();

        try
        {
            var cfg = AppConfig.Current.UpdateApiUrl;
            if (!string.IsNullOrWhiteSpace(cfg) && IsHttpUrl(cfg)) return cfg.Trim();
        }
        catch
        {
            // 配置读不到就用默认
        }

        return DefaultGitHubLatestApi;
    }

    public static bool IsHttpUrl(string? url) =>
        Uri.TryCreate(url?.Trim(), UriKind.Absolute, out var uri)
        && (uri.Scheme == Uri.UriSchemeHttp || uri.Scheme == Uri.UriSchemeHttps);

    /// <summary>查询最新版本；网络/接口异常会抛异常，由调用方决定是静默还是提示</summary>
    public static async Task<UpdateInfo> FetchLatestAsync(string? endpoint = null, CancellationToken ct = default)
    {
        var url = string.IsNullOrWhiteSpace(endpoint) ? ResolveEndpoint() : endpoint.Trim();
        if (!IsHttpUrl(url)) throw new InvalidOperationException("更新接口地址不是有效的 http/https 地址。");

        using var cts = CancellationTokenSource.CreateLinkedTokenSource(ct);
        cts.CancelAfter(TimeSpan.FromSeconds(12));

        using var resp = await Http.GetAsync(url, cts.Token).ConfigureAwait(false);
        var body = await resp.Content.ReadAsStringAsync(cts.Token).ConfigureAwait(false);
        if (!resp.IsSuccessStatusCode)
        {
            var snippet = body.Length > 160 ? body[..160] : body;
            throw new InvalidOperationException($"更新接口返回 {(int)resp.StatusCode}：{snippet}");
        }

        var info = Parse(body);
        if (info is null || string.IsNullOrWhiteSpace(info.Version))
            throw new InvalidOperationException("更新接口返回的数据无法识别。");
        return info;
    }

    /// <summary>解析 Vercel 接口或 GitHub Releases API 的 JSON</summary>
    public static UpdateInfo? Parse(string json)
    {
        try
        {
            using var doc = JsonDocument.Parse(json);
            var root = doc.RootElement;
            if (root.ValueKind != JsonValueKind.Object) return null;

            var rawVersion = FirstString(root, "version", "tag_name", "tag");
            var version = NormalizeVersion(rawVersion);
            if (string.IsNullOrEmpty(version)) return null;

            var tag = FirstString(root, "tag", "tag_name") ?? ("v" + version);
            var notes = FirstString(root, "notes", "body", "changelog") ?? "";
            var htmlUrl = FirstString(root, "html_url", "htmlUrl", "releaseUrl", "pageUrl") ?? "";
            var downloadUrl = WithProxy(FirstString(root, "downloadUrl", "download_url", "url") ?? "");
            var source = FirstString(root, "source") ?? "";

            var assets = new List<UpdateAsset>();

            // 形式一：assets 数组（GitHub Release / Vercel 原样透传）
            if (root.TryGetProperty("assets", out var arr) && arr.ValueKind == JsonValueKind.Array)
            {
                foreach (var item in arr.EnumerateArray())
                {
                    if (item.ValueKind != JsonValueKind.Object) continue;
                    var name = FirstString(item, "name", "filename") ?? "";
                    var assetUrl = WithProxy(FirstString(item, "browser_download_url", "url", "downloadUrl", "download_url") ?? "");
                    if (string.IsNullOrWhiteSpace(assetUrl)) continue;
                    var size = FirstLong(item, "size", "sizeBytes");
                    var arch = DetectArch(FirstString(item, "arch") ?? "", name);
                    assets.Add(new UpdateAsset(arch, name, size, assetUrl));
                }
            }

            // 形式二：downloads 对象 { x86: {...}, x64: {...} }（Vercel 接口的紧凑格式）
            if (root.TryGetProperty("downloads", out var downloads) && downloads.ValueKind == JsonValueKind.Object)
            {
                foreach (var prop in downloads.EnumerateObject())
                {
                    var arch = DetectArch(prop.Name, "");
                    if (string.IsNullOrEmpty(arch)) arch = NormalizeArchKey(prop.Name) ?? "";
                    string url, name;
                    long size;

                    if (prop.Value.ValueKind == JsonValueKind.String)
                    {
                        url = prop.Value.GetString() ?? "";
                        name = "";
                        size = 0;
                    }
                    else if (prop.Value.ValueKind == JsonValueKind.Object)
                    {
                        url = FirstString(prop.Value, "url", "downloadUrl", "download_url",
                            "browser_download_url") ?? "";
                        name = FirstString(prop.Value, "name", "filename") ?? "";
                        size = FirstLong(prop.Value, "size", "sizeBytes");
                        if (string.IsNullOrWhiteSpace(arch))
                            arch = DetectArch(FirstString(prop.Value, "arch") ?? "", name);
                    }
                    else
                    {
                        continue;
                    }

                    if (string.IsNullOrWhiteSpace(url)) continue;
                    assets.Add(new UpdateAsset(arch, name, size, WithProxy(url)));
                }
            }

            return new UpdateInfo
            {
                Version = version!,
                Tag = tag ?? "",
                Notes = notes ?? "",
                DownloadUrl = downloadUrl ?? "",
                HtmlUrl = htmlUrl ?? "",
                Source = source ?? "",
                Assets = assets
            };
        }
        catch
        {
            return null;
        }
    }

    /// <summary>当前版本是否需要更新</summary>
    public static bool IsNewerThanCurrent(string remoteVersion, Version? current = null)
    {
        var remote = ParseVersion(remoteVersion);
        if (remote is null) return false;
        var cur = current ?? CurrentVersion;
        return remote > new Version(cur.Major, cur.Minor, Math.Max(cur.Build, 0));
    }

    /// <summary>
    /// 按当前进程位数选下载地址：32 位进程选 32 位包，64 位进程选 64 位包；
    /// 找不到对应架构就用接口给的默认 downloadUrl，再退到发布页。
    /// </summary>
    public static string PickDownloadUrl(UpdateInfo info, bool? is64BitProcess = null)
    {
        var wantX64 = is64BitProcess ?? Environment.Is64BitProcess;
        var want = wantX64 ? "x64" : "x86";
        var other = wantX64 ? "x86" : "x64";

        var exact = info.Assets.FirstOrDefault(a => a.Arch == want && !string.IsNullOrWhiteSpace(a.Url));
        if (exact is not null) return exact.Url;

        // 名称里能看出来的（比如 "班级管理助手_v1.2.4_32位_单文件版.zip"）
        var named = info.Assets.FirstOrDefault(a =>
            !string.IsNullOrWhiteSpace(a.Url) && DetectArch("", a.Name) == want);
        if (named is not null) return named.Url;

        if (!string.IsNullOrWhiteSpace(info.DownloadUrl)) return info.DownloadUrl;

        var fallback = info.Assets.FirstOrDefault(a =>
            a.Arch != other && !string.IsNullOrWhiteSpace(a.Url));
        return fallback?.Url ?? info.HtmlUrl;
    }

    public static void OpenDownload(string url)
    {
        if (!IsHttpUrl(url)) return;
        try
        {
            Process.Start(new ProcessStartInfo { FileName = url.Trim(), UseShellExecute = true });
        }
        catch
        {
            // 打不开浏览器也不该让程序崩
        }
    }

    public static string NormalizeVersion(string? raw)
    {
        if (string.IsNullOrWhiteSpace(raw)) return "";
        var v = raw.Trim().TrimStart('v', 'V');
        var cut = v.IndexOfAny(new[] { '-', '+', ' ' });
        if (cut >= 0) v = v[..cut];
        return ParseVersion(v) is { } parsed ? $"{parsed.Major}.{parsed.Minor}.{Math.Max(parsed.Build, 0)}" : "";
    }

    private static Version? ParseVersion(string? raw)
    {
        if (string.IsNullOrWhiteSpace(raw)) return null;
        var v = raw.Trim().TrimStart('v', 'V');
        var cut = v.IndexOfAny(new[] { '-', '+', ' ' });
        if (cut >= 0) v = v[..cut];
        if (!Version.TryParse(v, out var parsed)) return null;
        return new Version(parsed.Major, parsed.Minor, Math.Max(parsed.Build, 0));
    }

    private static string? NormalizeArchKey(string key)
    {
        var k = key.Trim().ToLowerInvariant();
        if (k is "x64" or "amd64" or "win-x64" or "64" or "64位" or "x86_64" or "x64位") return "x64";
        if (k is "x86" or "win-x86" or "32" or "32位" or "i386" or "x86位") return "x86";
        return null;
    }

    private static string DetectArch(string archHint, string name)
    {
        var key = NormalizeArchKey(archHint);
        if (key is not null) return key;

        var text = (archHint + " " + name).ToLowerInvariant();
        if (text.Contains("x64") || text.Contains("amd64") || text.Contains("64位") || text.Contains("win-x64") || text.Contains("x86_64"))
            return "x64";
        if (text.Contains("x86") || text.Contains("32位") || text.Contains("win-x86") || text.Contains("ia32"))
            return "x86";
        return "";
    }

    private static string? FirstString(JsonElement obj, params string[] names)
    {
        foreach (var n in names)
        {
            foreach (var p in obj.EnumerateObject())
            {
                if (!p.Name.Equals(n, StringComparison.OrdinalIgnoreCase)) continue;
                if (p.Value.ValueKind == JsonValueKind.String) return p.Value.GetString();
            }
        }

        return null;
    }

    private static long FirstLong(JsonElement obj, params string[] names)
    {
        foreach (var n in names)
        {
            foreach (var p in obj.EnumerateObject())
            {
                if (!p.Name.Equals(n, StringComparison.OrdinalIgnoreCase)) continue;
                if (p.Value.ValueKind == JsonValueKind.Number && p.Value.TryGetInt64(out var v)) return v;
            }
        }

        return 0;
    }
}
