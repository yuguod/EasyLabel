using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.IO.Compression;
using System.Net;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Web.Script.Serialization;

namespace EasyLabel.Core
{
    /// <summary>一条发布信息，来自 update.json 或 GitHub Releases API。</summary>
    public sealed class UpdateInfo
    {
        public string Version = "";
        public string Notes = "";
        public string DownloadUrl = "";
        public string Sha256 = "";
        public long Size = -1;
        public string ReleaseDate = "";
        public string MinVersion = "";
        public bool Mandatory;

        /// <summary>发布版本是否比当前运行的版本新。</summary>
        public bool IsNewer()
        {
            return !string.IsNullOrEmpty(Version) &&
                   UpdateService.CompareVersions(Version, AppInfo.Version) > 0;
        }

        public string DisplayVersion()
        {
            return "v" + Version;
        }
    }

    /// <summary>检查结果：Info 非空表示拿到了清单；Error 可直接展示给用户。</summary>
    public sealed class UpdateCheckResult
    {
        public UpdateInfo Info;
        public string Error;
        /// <summary>默认地址不可用、改用备用清单时置位，界面可据此提示。</summary>
        public bool UsedFallback;
        public bool Success { get { return Info != null; } }
    }

    /// <summary>下载结果：ZipPath 非空表示已下载并通过校验。</summary>
    public sealed class UpdateDownloadResult
    {
        public string ZipPath;
        public string Error;
        public bool Canceled;
        public bool Success { get { return !string.IsNullOrEmpty(ZipPath); } }
    }

    /// <summary>解包结果：Root 为包含 EasyLabel.exe 的目录。</summary>
    public sealed class UpdatePackageResult
    {
        public string Root;
        public string Error;
        public bool Canceled;
        public bool Success { get { return !string.IsNullOrEmpty(Root); } }
    }

    /// <summary>
    /// 在线更新：读取发布清单 → 下载更新包 → 校验 SHA-256 → 解包 → 交给 Updater 替换文件并重启。
    /// 清单既支持自建 update.json，也支持 GitHub Releases API（/releases/latest）的返回体。
    /// </summary>
    public static class UpdateService
    {
        /// <summary>项目主页；安装程序与“关于”页共用同一处地址。</summary>
        public const string RepositoryUrl = "https://github.com/yuguod/EasyLabel";

        /// <summary>项目发布页（给人看的地址）。</summary>
        public const string ReleasesUrl = RepositoryUrl + "/releases";

        /// <summary>
        /// 默认更新地址：GitHub Releases API 的 latest。
        /// 直接读发布本身（版本号 = tag，更新包 = 附件），不再依赖仓库里的 update.json，
        /// 避免 raw.githubusercontent.com 被墙时检查更新直接失败。
        /// 企业内网可在“打印机设置 → 软件更新”里改成自建清单地址。
        /// </summary>
        public const string DefaultFeedUrl = "https://api.github.com/repos/yuguod/EasyLabel/releases/latest";

        /// <summary>默认地址不可用时的备用清单（仅在用户没自定义地址时尝试）。</summary>
        public const string FallbackFeedUrl = "https://raw.githubusercontent.com/yuguod/EasyLabel/main/update.json";

        /// <summary>
        /// GitHub 加速前缀：直连 api.github.com / raw.githubusercontent.com / github.com 附件失败时，
        /// 把完整地址拼到这些前缀后面走国内可达的镜像节点。只用于 GitHub 系地址，内网自建清单不套用。
        /// </summary>
        private static readonly string[] GitHubProxyPrefixes =
        {
            "https://ghproxy.net/",
            "https://mirror.ghproxy.com/",
            "https://gh-proxy.com/",
            "https://ghps.cc/"
        };

        /// <summary>
        /// jsDelivr CDN 上的仓库内 update.json（只覆盖“仓库文件”，不覆盖 Release 附件）。
        /// 直连 raw.githubusercontent.com 与各加速节点都不通时的最后兜底。
        /// </summary>
        private static readonly string[] JsdDelivrFeedUrls =
        {
            "https://cdn.jsdelivr.net/gh/yuguod/EasyLabel@main/update.json",
            "https://fastly.jsdelivr.net/gh/yuguod/EasyLabel@main/update.json",
            "https://gcore.jsdelivr.net/gh/yuguod/EasyLabel@main/update.json"
        };

        private static readonly Regex GitHubPagePattern = new Regex(
            @"^https?://(?:www\.)?github\.com/(?<owner>[^/]+)/(?<repo>[^/?#]+)(?:/releases(?:/(?:tag|download)/(?<tag>[^/?#]+))?.*)?$",
            RegexOptions.IgnoreCase | RegexOptions.Compiled);

        private static readonly Regex Sha256Pattern = new Regex(@"\b[0-9a-fA-F]{64}\b", RegexOptions.Compiled);

        /// <summary>更新程序文件名，随安装包/绿色包一起分发。</summary>
        public const string UpdaterFileName = "EasyLabelUpdater.exe";

        private const string UserAgent = "EasyLabel-Update";
        private const int BufferSize = 64 * 1024;

        static UpdateService()
        {
            // .NET Framework 4.8 默认已启用 TLS 1.2，这里显式打开，避免旧系统策略把它关掉。
            try
            {
                ServicePointManager.SecurityProtocol |= (SecurityProtocolType)3072;
            }
            catch { }
            try { ServicePointManager.DefaultConnectionLimit = 8; } catch { }
        }

        public static string StagingRoot
        {
            get { return Path.Combine(Path.GetTempPath(), "EasyLabel-update"); }
        }

        /// <summary>
        /// 把用户填写的地址换成真正要去请求的清单地址。
        /// 允许直接粘贴 GitHub 页面地址：仓库主页、/releases、/releases/tag/vX、甚至某个附件的下载地址，
        /// 都会换算成对应的 Releases API；自建 update.json 或其他 URL 原样使用。
        /// </summary>
        public static string ResolveFeedUrl(string configured)
        {
            string url = (configured ?? "").Trim();
            if (url.Length == 0) return DefaultFeedUrl;

            // 允许省略协议：github.com/owner/repo
            if (url.StartsWith("github.com/", StringComparison.OrdinalIgnoreCase) ||
                url.StartsWith("www.github.com/", StringComparison.OrdinalIgnoreCase))
            {
                url = "https://" + url;
            }

            // 已经是 API 或 raw 清单地址，直接使用
            if (url.IndexOf("api.github.com", StringComparison.OrdinalIgnoreCase) >= 0 ||
                url.IndexOf("raw.githubusercontent.com", StringComparison.OrdinalIgnoreCase) >= 0 ||
                url.IndexOf(".json", StringComparison.OrdinalIgnoreCase) >= 0)
            {
                return url;
            }

            Match match = GitHubPagePattern.Match(url);
            if (match.Success)
            {
                string owner = match.Groups["owner"].Value;
                string repo = match.Groups["repo"].Value;
                if (repo.EndsWith(".git", StringComparison.OrdinalIgnoreCase))
                    repo = repo.Substring(0, repo.Length - 4);
                string tag = match.Groups["tag"].Value;
                if (tag.Length > 0 && tag.IndexOf(".zip", StringComparison.OrdinalIgnoreCase) >= 0) tag = "";
                return tag.Length > 0
                    ? "https://api.github.com/repos/" + owner + "/" + repo + "/releases/tags/" + tag
                    : "https://api.github.com/repos/" + owner + "/" + repo + "/releases/latest";
            }

            return url;
        }

        /// <summary>地址是不是 GitHub Releases API（决定提示语与校验方式）。</summary>
        public static bool IsGitHubFeed(string url)
        {
            return !string.IsNullOrEmpty(url) &&
                   url.IndexOf("api.github.com/repos/", StringComparison.OrdinalIgnoreCase) >= 0;
        }

        /// <summary>地址是不是 GitHub 系（api / raw / 附件都算），决定能否套加速节点。</summary>
        public static bool IsGitHubUrl(string url)
        {
            if (string.IsNullOrEmpty(url)) return false;
            string text = url.ToLowerInvariant();
            return text.IndexOf("github.com/", StringComparison.Ordinal) >= 0 ||
                   text.IndexOf("githubusercontent.com/", StringComparison.Ordinal) >= 0 ||
                   text.IndexOf("githubassets.com/", StringComparison.Ordinal) >= 0;
        }

        /// <summary>
        /// 按优先级生成“要去请求的清单地址”候选：直连优先，GitHub 系地址随后追加加速节点版本，
        /// 默认配置下再补 jsDelivr 兜底。内网自建地址只尝试自身，不套加速节点。
        /// </summary>
        public static List<string> FeedCandidates(string configured)
        {
            var list = new List<string>();
            var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            Action<string> add = url =>
            {
                url = (url ?? "").Trim();
                if (url.Length > 0 && seen.Add(url)) list.Add(url);
            };

            bool custom = !string.IsNullOrWhiteSpace(configured);
            add(ResolveFeedUrl(configured));

            if (!custom)
            {
                // 没自定义地址时：GitHub API → raw 清单 → jsDelivr 兜底。
                add(DefaultFeedUrl);
                add(FallbackFeedUrl);
                foreach (string feed in JsdDelivrFeedUrls) add(feed);
            }

            // 对 GitHub 系地址追加加速节点版本（只加一次，避免双重前缀）。
            var bases = list.ToArray();
            foreach (string baseUrl in bases)
            {
                if (!IsGitHubUrl(baseUrl)) continue;
                foreach (string prefix in GitHubProxyPrefixes) add(prefix + baseUrl);
            }
            return list;
        }

        /// <summary>下载地址候选：原地址优先，GitHub 附件再追加加速节点版本。</summary>
        public static List<string> DownloadCandidates(string url)
        {
            var list = new List<string>();
            var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            Action<string> add = u =>
            {
                u = (u ?? "").Trim();
                if (u.Length > 0 && seen.Add(u)) list.Add(u);
            };

            string original = (url ?? "").Trim();
            add(original);
            if (IsGitHubUrl(original))
            {
                foreach (string prefix in GitHubProxyPrefixes) add(prefix + original);
            }
            return list;
        }

        // ---------------------------------------------------------------- 版本比较

        /// <summary>按数字段比较版本号，支持 1.6、1.6.0、v1.6.0、1.6.0-beta 这类写法。</summary>
        public static int CompareVersions(string left, string right)
        {
            int[] a;
            int[] b;
            bool preA;
            bool preB;
            ParseVersion(left, out a, out preA);
            ParseVersion(right, out b, out preB);
            for (int i = 0; i < 4; i++)
            {
                if (a[i] != b[i]) return a[i] > b[i] ? 1 : -1;
            }
            if (preA == preB) return 0;
            // 数字段相同时，正式版比预发布版新。
            return preA ? -1 : 1;
        }

        private static void ParseVersion(string text, out int[] parts, out bool prerelease)
        {
            parts = new int[4];
            prerelease = false;
            if (string.IsNullOrEmpty(text)) return;

            string value = text.Trim();
            if (value.StartsWith("v", StringComparison.OrdinalIgnoreCase)) value = value.Substring(1);
            // “+build” 是构建元数据，不参与优先级比较，先截掉，免得被当成预发布版。
            int plus = value.IndexOf('+');
            if (plus >= 0) value = value.Substring(0, plus);
            string[] pieces = value.Split('.', '-', ' ');
            for (int i = 0; i < pieces.Length && i < 4; i++)
            {
                string piece = pieces[i];
                int digits = 0;
                while (digits < piece.Length && char.IsDigit(piece[digits])) digits++;
                int number;
                if (digits > 0 && int.TryParse(piece.Substring(0, digits), NumberStyles.Integer,
                        CultureInfo.InvariantCulture, out number))
                {
                    parts[i] = number;
                }
                if (digits < piece.Length) prerelease = true;
            }
            if (value.IndexOf('-') > 0) prerelease = true;
        }

        // ---------------------------------------------------------------- 检查更新

        /// <summary>拉取并解析发布清单。直连优先，失败自动降级到加速节点 / 备用清单。</summary>
        public static UpdateCheckResult Check(string feedUrl)
        {
            List<string> candidates = FeedCandidates(feedUrl);
            UpdateCheckResult last = null;
            for (int i = 0; i < candidates.Count; i++)
            {
                UpdateCheckResult result = CheckUrl(candidates[i]);
                if (result.Success)
                {
                    // 命中的是备用清单或加速节点时置位，界面可据此提示“已通过镜像访问”。
                    result.UsedFallback = i > 0;
                    return result;
                }
                if (last == null) last = result;
            }
            return last ?? new UpdateCheckResult { Error = "无法访问更新服务器。" };
        }

        private static UpdateCheckResult CheckUrl(string url)
        {
            var result = new UpdateCheckResult();
            string json;
            try
            {
                json = HttpGet(url, 15000);
            }
            catch (WebException ex)
            {
                result.Error = DescribeWebError(ex, url);
                return result;
            }
            catch (Exception ex)
            {
                result.Error = "无法访问更新服务器：" + ex.Message;
                return result;
            }

            string error;
            UpdateInfo info = ParseManifest(json, out error);
            if (info == null)
            {
                result.Error = error;
                return result;
            }
            if (string.IsNullOrEmpty(info.DownloadUrl))
            {
                result.Error = "更新清单里没有下载地址。";
                return result;
            }
            result.Info = info;
            return result;
        }

        /// <summary>解析 JSON 清单。支持自建 update.json 与 GitHub Releases API 两种结构。</summary>
        public static UpdateInfo ParseManifest(string json, out string error)
        {
            error = null;
            if (string.IsNullOrWhiteSpace(json))
            {
                error = "更新清单为空。";
                return null;
            }

            Dictionary<string, object> map;
            try
            {
                var serializer = new JavaScriptSerializer { MaxJsonLength = 4 * 1024 * 1024 };
                map = serializer.Deserialize<Dictionary<string, object>>(json.Trim());
            }
            catch (Exception ex)
            {
                error = "更新清单格式错误（需要 JSON）：" + ex.Message;
                return null;
            }
            if (map == null)
            {
                error = "更新清单格式错误。";
                return null;
            }

            var info = new UpdateInfo();
            if (map.ContainsKey("tag_name"))
            {
                // GitHub Releases API：/repos/{owner}/{repo}/releases/latest
                info.Version = CleanVersion(Str(map, "tag_name"));
                info.Notes = Str(map, "body");
                info.ReleaseDate = ToDateText(Str(map, "published_at"));
                if (info.ReleaseDate.Length == 0) info.ReleaseDate = ToDateText(Str(map, "created_at"));
                if (!PickAsset(map, info))
                {
                    error = "GitHub 发布里没有找到更新包（.zip）。";
                    return null;
                }
                // 校验值优先用附件自带的 digest，其次从发布说明里找 64 位十六进制
                if (info.Sha256.Length == 0)
                {
                    Match hash = Sha256Pattern.Match(info.Notes ?? "");
                    if (hash.Success) info.Sha256 = hash.Value;
                }
            }
            else
            {
                info.Version = CleanVersion(Str(map, "version"));
                info.Notes = Str(map, "notes");
                info.ReleaseDate = Str(map, "releaseDate");
                info.DownloadUrl = Str(map, "url");
                if (info.DownloadUrl.Length == 0) info.DownloadUrl = Str(map, "downloadUrl");
                info.Sha256 = Str(map, "sha256");
                info.MinVersion = Str(map, "minVersion");
                info.Mandatory = Bool(map, "mandatory");
                object size = Value(map, "size");
                long parsed;
                if (size != null && long.TryParse(Convert.ToString(size, CultureInfo.InvariantCulture),
                        NumberStyles.Integer, CultureInfo.InvariantCulture, out parsed))
                    info.Size = parsed;
            }

            if (info.Version.Length == 0)
            {
                error = "更新清单缺少版本号（version）。";
                return null;
            }
            return info;
        }

        /// <summary>从 GitHub 发布里挑出更新包附件，并把地址、大小、校验值填进 info。</summary>
        private static bool PickAsset(Dictionary<string, object> map, UpdateInfo info)
        {
            object assetsValue = Value(map, "assets");
            // JavaScriptSerializer 对数组可能给出 object[] 或 ArrayList，按 IEnumerable 统一处理。
            var assets = assetsValue as System.Collections.IEnumerable;
            if (assets == null || assetsValue is string) return false;

            Dictionary<string, object> chosen = null;
            foreach (object item in assets)
            {
                var asset = item as Dictionary<string, object>;
                if (asset == null) continue;
                string name = Str(asset, "name");
                string url = Str(asset, "browser_download_url");
                if (url.Length == 0 || !name.EndsWith(".zip", StringComparison.OrdinalIgnoreCase)) continue;
                if (name.IndexOf("update", StringComparison.OrdinalIgnoreCase) >= 0)
                {
                    chosen = asset;
                    break;
                }
                if (chosen == null) chosen = asset;
            }
            if (chosen == null) return false;

            info.DownloadUrl = Str(chosen, "browser_download_url");
            object size = Value(chosen, "size");
            long parsed;
            if (size != null && long.TryParse(Convert.ToString(size, CultureInfo.InvariantCulture),
                    NumberStyles.Integer, CultureInfo.InvariantCulture, out parsed))
            {
                info.Size = parsed;
            }
            string digest = Str(chosen, "digest");
            if (digest.StartsWith("sha256:", StringComparison.OrdinalIgnoreCase))
            {
                info.Sha256 = digest.Substring(7).Trim();
            }
            return info.DownloadUrl.Length > 0;
        }

        /// <summary>把 GitHub 的 2026-10-28T15:04:05Z 收成 2026-10-28。</summary>
        private static string ToDateText(string value)
        {
            string text = (value ?? "").Trim();
            if (text.Length < 10) return text;
            DateTime parsed;
            if (DateTime.TryParse(text, CultureInfo.InvariantCulture,
                    DateTimeStyles.AdjustToUniversal | DateTimeStyles.AssumeUniversal, out parsed))
            {
                return parsed.ToLocalTime().ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
            }
            return text.Substring(0, 10);
        }

        private static string CleanVersion(string value)
        {
            string text = (value ?? "").Trim();
            if (text.StartsWith("v", StringComparison.OrdinalIgnoreCase)) text = text.Substring(1);
            return text;
        }

        private static object Value(Dictionary<string, object> map, string key)
        {
            object value;
            return map.TryGetValue(key, out value) ? value : null;
        }

        private static string Str(Dictionary<string, object> map, string key)
        {
            object value = Value(map, key);
            return value == null ? "" : Convert.ToString(value, CultureInfo.InvariantCulture).Trim();
        }

        private static bool Bool(Dictionary<string, object> map, string key)
        {
            object value = Value(map, key);
            if (value == null) return false;
            bool flag;
            if (value is bool) return (bool)value;
            return bool.TryParse(Convert.ToString(value, CultureInfo.InvariantCulture), out flag) && flag;
        }

        // ---------------------------------------------------------------- 下载与解包

        /// <summary>
        /// 下载更新包到临时目录并校验 SHA-256。
        /// 直连失败时自动改用 GitHub 加速节点重试。progress 回调参数为百分比（0–100，未知总量时为 -1）与状态文字。
        /// </summary>
        public static UpdateDownloadResult Download(UpdateInfo info, Action<int, string> progress, CancellationToken token)
        {
            var result = new UpdateDownloadResult();
            // 时间戳精确到毫秒 + 短随机后缀：同一秒内两次下载（手动 + 后台）不会写到同一个目录。
            string dir = Path.Combine(StagingRoot, "dl-" + DateTime.Now.ToString("yyyyMMddHHmmssfff", CultureInfo.InvariantCulture) +
                                           "-" + Guid.NewGuid().ToString("N").Substring(0, 6));
            string zip = Path.Combine(dir, "EasyLabel-" + SafeVersion(info.Version) + "-update.zip");
            try
            {
                Directory.CreateDirectory(dir);
            }
            catch (Exception ex)
            {
                result.Error = "无法创建临时目录：" + ex.Message;
                return result;
            }

            List<string> candidates = DownloadCandidates(info.DownloadUrl);
            string lastError = null;
            for (int i = 0; i < candidates.Count; i++)
            {
                if (progress != null && i > 0)
                    progress(-1, "直连下载失败，改用加速节点 " + i + "/" + (candidates.Count - 1) + "…");

                string error;
                bool canceled;
                if (!DownloadOnce(candidates[i], zip, info, progress, token, out error, out canceled))
                {
                    if (canceled)
                    {
                        SafeDelete(zip);
                        result.Canceled = true;
                        result.Error = "已取消下载。";
                        return result;
                    }
                    lastError = error;
                    SafeDelete(zip);
                    continue;
                }

                // 校验只做一次（下载成功后）；失败不换节点重下，直接报错（包本身坏了或被篡改）。
                if (!string.IsNullOrEmpty(info.Sha256))
                {
                    if (progress != null) progress(100, "正在校验更新包…");
                    string actual;
                    try
                    {
                        actual = ComputeSha256(zip);
                    }
                    catch (Exception ex)
                    {
                        SafeDelete(zip);
                        result.Error = "无法校验更新包：" + ex.Message;
                        return result;
                    }
                    if (!string.Equals(actual, info.Sha256.Trim(), StringComparison.OrdinalIgnoreCase))
                    {
                        SafeDelete(zip);
                        result.Error = "更新包校验失败，文件可能损坏或被篡改。\r\n期望：" + info.Sha256 + "\r\n实际：" + actual;
                        return result;
                    }
                }

                result.ZipPath = zip;
                return result;
            }

            result.Error = lastError ?? "下载失败。";
            return result;
        }

        /// <summary>从单个地址把更新包写到 zip；失败把原因写进 error，取消时置 canceled。</summary>
        private static bool DownloadOnce(string url, string zip, UpdateInfo info,
            Action<int, string> progress, CancellationToken token, out string error, out bool canceled)
        {
            error = null;
            canceled = false;
            try
            {
                var request = (HttpWebRequest)WebRequest.Create(url);
                request.UserAgent = UserAgent + "/" + AppInfo.Version;
                request.Timeout = 30000;
                request.ReadWriteTimeout = 60000;
                request.AllowAutoRedirect = true;

                using (var response = (HttpWebResponse)request.GetResponse())
                using (Stream stream = response.GetResponseStream())
                {
                    if (stream == null)
                    {
                        error = "服务器没有返回内容。";
                        return false;
                    }
                    long total = response.ContentLength;
                    if (total <= 0) total = info.Size;

                    using (var file = new FileStream(zip, FileMode.Create, FileAccess.Write, FileShare.None, BufferSize))
                    {
                        var buffer = new byte[BufferSize];
                        long received = 0;
                        int read;
                        int lastPercent = -2;
                        while ((read = stream.Read(buffer, 0, buffer.Length)) > 0)
                        {
                            token.ThrowIfCancellationRequested();
                            file.Write(buffer, 0, read);
                            received += read;
                            if (progress != null)
                            {
                                int percent = total > 0
                                    ? (int)Math.Min(100, received * 100 / total)
                                    : -1;
                                if (percent != lastPercent)
                                {
                                    lastPercent = percent;
                                    progress(percent,
                                        "正在下载更新包 " + SizeText(received) +
                                        (total > 0 ? " / " + SizeText(total) : "") +
                                        (percent >= 0 ? "（" + percent + "%）" : ""));
                                }
                            }
                        }
                    }
                }
                return true;
            }
            catch (OperationCanceledException)
            {
                canceled = true;
                error = "已取消下载。";
                return false;
            }
            catch (WebException ex)
            {
                error = DescribeWebError(ex, url);
                return false;
            }
            catch (Exception ex)
            {
                error = "下载失败：" + ex.Message;
                return false;
            }
        }

        /// <summary>把更新包解压到临时目录，返回包含 EasyLabel.exe 的根目录。</summary>
        public static UpdatePackageResult Extract(string zipPath)
        {
            var result = new UpdatePackageResult();
            string dir = Path.Combine(StagingRoot, "pkg-" + DateTime.Now.ToString("yyyyMMddHHmmssfff", CultureInfo.InvariantCulture));
            try
            {
                Directory.CreateDirectory(dir);
                ZipFile.ExtractToDirectory(zipPath, dir);
            }
            catch (Exception ex)
            {
                result.Error = "解压更新包失败：" + ex.Message;
                return result;
            }

            string root = dir;
            if (!File.Exists(Path.Combine(root, "EasyLabel.exe")))
            {
                bool found = false;
                foreach (string sub in Directory.GetDirectories(dir))
                {
                    if (File.Exists(Path.Combine(sub, "EasyLabel.exe")))
                    {
                        root = sub;
                        found = true;
                        break;
                    }
                }
                if (!found)
                {
                    result.Error = "更新包里没有 EasyLabel.exe，已放弃本次更新。";
                    return result;
                }
            }
            result.Root = root;
            return result;
        }

        // ---------------------------------------------------------------- 预下载（后台准备好，等用户安装）

        /// <summary>已下载并解包、等待安装的目录；按版本分开放，重启后仍可复用。</summary>
        public static string ReadyRoot(string version)
        {
            return Path.Combine(StagingRoot, "ready-" + SafeVersion(version));
        }

        /// <summary>这个版本是否已经准备好（目录里确实有 EasyLabel.exe）。</summary>
        public static bool TryGetStaged(string version, out string root)
        {
            root = null;
            if (string.IsNullOrWhiteSpace(version)) return false;
            string dir = ReadyRoot(version);
            if (!File.Exists(Path.Combine(dir, "EasyLabel.exe"))) return false;
            root = dir;
            return true;
        }

        /// <summary>
        /// 下载 + 校验 + 解包，把结果放到 ready 目录，返回可直接交给 ApplyAndRestart 的目录。
        /// 后台自动更新与“立即更新”共用这一条路径，保证下次启动能直接安装。
        /// </summary>
        public static UpdatePackageResult Stage(UpdateInfo info, Action<int, string> progress, CancellationToken token)
        {
            var result = new UpdatePackageResult();
            if (info == null)
            {
                result.Error = "没有可用的更新信息。";
                return result;
            }

            UpdateDownloadResult download = Download(info, progress, token);
            if (!download.Success)
            {
                result.Error = download.Error;
                result.Canceled = download.Canceled;
                return result;
            }

            if (progress != null) progress(100, "正在准备更新包…");
            UpdatePackageResult extracted = Extract(download.ZipPath);
            if (!extracted.Success)
            {
                result.Error = extracted.Error;
                return result;
            }

            string ready = ReadyRoot(info.Version);
            try
            {
                if (Directory.Exists(ready)) Directory.Delete(ready, true);
                Directory.CreateDirectory(ready);
                foreach (string source in Directory.GetFiles(extracted.Root, "*", SearchOption.AllDirectories))
                {
                    string relative = source.Substring(extracted.Root.Length).TrimStart(Path.DirectorySeparatorChar);
                    string target = Path.Combine(ready, relative);
                    string parent = Path.GetDirectoryName(target);
                    if (!string.IsNullOrEmpty(parent)) Directory.CreateDirectory(parent);
                    File.Copy(source, target, true);
                }
            }
            catch (Exception ex)
            {
                result.Error = "无法准备更新包：" + ex.Message;
                return result;
            }

            // 临时解压目录与 zip 用完就清掉，只保留 ready 目录。
            try { Directory.Delete(extracted.Root, true); } catch { }
            try
            {
                SafeDelete(download.ZipPath);
                string dir = Path.GetDirectoryName(download.ZipPath);
                if (!string.IsNullOrEmpty(dir) && Directory.Exists(dir) && Directory.GetFileSystemEntries(dir).Length == 0)
                    Directory.Delete(dir, true);
            }
            catch { }

            try { PruneStaged(info.Version); } catch { }
            result.Root = ready;
            return result;
        }

        /// <summary>
        /// 清掉过期的预下载目录，避免旧版本越堆越多。
        /// keepVersion 为空表示全部清掉；非空时保留该版本，并且**不删除比它更新的**目录——
        /// 那可能是已经下载好、等下次启动安装的新版本，误删会让自动更新白跑一趟。
        /// </summary>
        public static void PruneStaged(string keepVersion)
        {
            try
            {
                if (!Directory.Exists(StagingRoot)) return;
                bool pruneAll = string.IsNullOrWhiteSpace(keepVersion);
                string keep = pruneAll
                    ? null
                    : Path.GetFullPath(ReadyRoot(keepVersion)).TrimEnd(Path.DirectorySeparatorChar);
                foreach (string dir in Directory.GetDirectories(StagingRoot, "ready-*"))
                {
                    if (keep != null &&
                        string.Equals(Path.GetFullPath(dir).TrimEnd(Path.DirectorySeparatorChar), keep,
                            StringComparison.OrdinalIgnoreCase))
                        continue;
                    if (!pruneAll)
                    {
                        // 目录名是 ready-<版本>；比保留版本新的不能删。
                        string name = Path.GetFileName(dir);
                        if (name.Length > 6 &&
                            CompareVersions(name.Substring(6), keepVersion) > 0)
                            continue;
                    }
                    try { Directory.Delete(dir, true); } catch { }
                }
            }
            catch { }
        }

        private static string SafeVersion(string version)
        {
            string text = (version ?? "").Trim();
            if (text.Length == 0) text = "unknown";
            foreach (char bad in Path.GetInvalidFileNameChars()) text = text.Replace(bad, '_');
            return text;
        }

        // ---------------------------------------------------------------- 应用更新

        /// <summary>
        /// 用解包后的目录内容覆盖当前程序目录并重启。
        /// 优先交给 EasyLabelUpdater.exe（可替换正在运行的 exe）；没有更新程序时退化为“改名旧 exe 再写入”。
        /// 返回 true 表示已经安排好后继动作，调用方应尽快退出当前进程。
        /// </summary>
        public static bool ApplyAndRestart(string packageRoot, out string error)
        {
            error = null;
            string appDir = AppDomain.CurrentDomain.BaseDirectory.TrimEnd(Path.DirectorySeparatorChar);
            string exe = Path.Combine(appDir, "EasyLabel.exe");
            string updater = Path.Combine(appDir, UpdaterFileName);

            if (File.Exists(updater))
            {
                try
                {
                    var psi = new System.Diagnostics.ProcessStartInfo(updater)
                    {
                        UseShellExecute = false,
                        WorkingDirectory = appDir,
                        Arguments = "--pid " + System.Diagnostics.Process.GetCurrentProcess().Id +
                                    " --src \"" + packageRoot + "\"" +
                                    " --dst \"" + appDir + "\"" +
                                    " --exe \"" + exe + "\"" +
                                    " --restart 1"
                    };
                    System.Diagnostics.Process.Start(psi);
                    return true;
                }
                catch (Exception ex)
                {
                    // 更新程序起不来时退回进程内替换，不能让用户卡在“更新失败”。
                    Logger.Error("启动更新程序失败，改用进程内替换", ex);
                }
            }

            return ApplyInline(packageRoot, appDir, exe, out error);
        }

        private static bool ApplyInline(string packageRoot, string appDir, string exe, out string error)
        {
            error = null;
            try
            {
                string backup = exe + ".old";
                SafeDelete(backup);
                File.Move(exe, backup);
                File.Copy(Path.Combine(packageRoot, "EasyLabel.exe"), exe, true);

                // 其余文件（文档、示例、更新程序）尽量一并覆盖，失败不影响主程序启动。
                foreach (string source in Directory.GetFiles(packageRoot, "*", SearchOption.AllDirectories))
                {
                    string relative = source.Substring(packageRoot.Length).TrimStart(Path.DirectorySeparatorChar);
                    if (string.Equals(relative, "EasyLabel.exe", StringComparison.OrdinalIgnoreCase)) continue;
                    if (relative.StartsWith("data" + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase)) continue;
                    // 便携标记绝不能被更新包带进来：安装版会被“变回”绿色版，数据目录跟着换地方。
                    if (string.Equals(relative, "portable.flag", StringComparison.OrdinalIgnoreCase)) continue;
                    try
                    {
                        string target = Path.Combine(appDir, relative);
                        string parent = Path.GetDirectoryName(target);
                        if (!string.IsNullOrEmpty(parent)) Directory.CreateDirectory(parent);
                        File.Copy(source, target, true);
                    }
                    catch { }
                }

                System.Diagnostics.Process.Start(exe);
                return true;
            }
            catch (Exception ex)
            {
                error = "替换程序文件失败：" + ex.Message + "\r\n请关闭程序后手动解压更新包覆盖，或重新运行安装程序。";
                return false;
            }
        }

        /// <summary>
        /// 启动时清理上次更新留下的 .old 备份与过期临时包。只在成功删干净时静默进行，失败忽略。
        /// </summary>
        public static void CleanupAfterUpdate()
        {
            try
            {
                string appDir = AppDomain.CurrentDomain.BaseDirectory;
                foreach (string file in Directory.GetFiles(appDir, "*.old"))
                {
                    try { File.Delete(file); } catch { }
                }
            }
            catch { }

            try
            {
                if (!Directory.Exists(StagingRoot)) return;
                foreach (string dir in Directory.GetDirectories(StagingRoot))
                {
                    // ready-* 是已经下载好、等下次启动安装的包，不能按时间清掉。
                    if (Path.GetFileName(dir).StartsWith("ready-", StringComparison.OrdinalIgnoreCase)) continue;
                    try
                    {
                        if ((DateTime.Now - Directory.GetLastWriteTime(dir)).TotalDays < 1) continue;
                        Directory.Delete(dir, true);
                    }
                    catch { }
                }
            }
            catch { }
        }

        // ---------------------------------------------------------------- 工具

        private static string HttpGet(string url, int timeout)
        {
            var request = (HttpWebRequest)WebRequest.Create(url);
            request.UserAgent = UserAgent + "/" + AppInfo.Version;
            request.Accept = "application/json";
            request.Timeout = timeout;
            request.ReadWriteTimeout = timeout;
            request.AllowAutoRedirect = true;
            request.CachePolicy = new System.Net.Cache.RequestCachePolicy(System.Net.Cache.RequestCacheLevel.NoCacheNoStore);

            using (var response = (HttpWebResponse)request.GetResponse())
            using (var reader = new StreamReader(response.GetResponseStream(), Encoding.UTF8))
            {
                return reader.ReadToEnd();
            }
        }

        private static string DescribeWebError(WebException ex, string url)
        {
            bool githubApi = IsGitHubFeed(url);
            var response = ex.Response as HttpWebResponse;
            if (response != null)
            {
                int code = (int)response.StatusCode;
                if (code == 404)
                {
                    return githubApi
                        ? "GitHub 上没有找到可用的发布（404）。可能还没发布正式版本，或该版本已被撤回。"
                        : "更新地址不存在（404）：" + url;
                }
                if (code == 403 || code == 429)
                {
                    string remaining = null;
                    try { remaining = response.Headers["X-RateLimit-Remaining"]; } catch { }
                    if (githubApi && remaining == "0")
                        return "GitHub 接口调用次数已用完（403），请过一段时间再试，或在设置里换成自建更新地址。";
                    return "更新服务器拒绝访问（" + code + "），可能需要代理或该地址受限。";
                }
                return "更新服务器返回错误 " + code + "：" + response.StatusDescription;
            }
            switch (ex.Status)
            {
                case WebExceptionStatus.NameResolutionFailure:
                    return "无法解析更新服务器地址，请检查网络或代理设置。";
                case WebExceptionStatus.ConnectFailure:
                    return "无法连接更新服务器，请检查网络或代理设置。";
                case WebExceptionStatus.Timeout:
                    return "连接更新服务器超时。";
                case WebExceptionStatus.TrustFailure:
                case WebExceptionStatus.SecureChannelFailure:
                    return "更新服务器的 HTTPS 证书校验失败。";
                default:
                    return "网络错误：" + ex.Message;
            }
        }

        public static string ComputeSha256(string path)
        {
            using (var sha = SHA256.Create())
            using (var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read, BufferSize))
            {
                byte[] hash = sha.ComputeHash(stream);
                var sb = new StringBuilder(hash.Length * 2);
                foreach (byte b in hash) sb.Append(b.ToString("x2", CultureInfo.InvariantCulture));
                return sb.ToString();
            }
        }

        private static string SizeText(long bytes)
        {
            if (bytes < 1024) return bytes + " B";
            if (bytes < 1024 * 1024) return (bytes / 1024.0).ToString("0.#", CultureInfo.InvariantCulture) + " KB";
            return (bytes / (1024.0 * 1024.0)).ToString("0.0", CultureInfo.InvariantCulture) + " MB";
        }

        private static void SafeDelete(string path)
        {
            try { if (File.Exists(path)) File.Delete(path); } catch { }
        }
    }
}
