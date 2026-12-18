using System;
using System.Diagnostics;
using System.IO;
using System.Security.Cryptography;
using System.Threading.Tasks;
using System.Web.Script.Serialization;
using System.Windows.Forms;
using System.Collections.Generic;
using System.Net;

internal static class ClientUpdates
{
    private sealed class UpdateWebClient : WebClient
    {
        protected override WebRequest GetWebRequest(Uri address)
        {
            WebRequest request = base.GetWebRequest(address);
            request.Timeout = 120000;
            var http = request as HttpWebRequest;
            if (http != null) http.ReadWriteTimeout = 120000;
            return request;
        }
    }

    internal sealed class Release
    {
        public string tag_name { get; set; }
        public Asset[] assets { get; set; }
    }
    internal sealed class Asset
    {
        public string name { get; set; }
        public string browser_download_url { get; set; }
    }

    private static WebClient CreateClient()
    {
        ServicePointManager.SecurityProtocol |= SecurityProtocolType.Tls12;
        var client = new UpdateWebClient();
        client.Headers[HttpRequestHeader.UserAgent] = "WorkStation-lan/" + ReleaseInfo.Version;
        client.Encoding = System.Text.Encoding.UTF8;
        return client;
    }

    internal static Release Latest()
    {
        try { return LatestFromApi(); }
        catch (WebException)
        {
            // Anonymous GitHub API requests can hit a shared IP rate limit.
            ServicePointManager.SecurityProtocol |= SecurityProtocolType.Tls12;
            var request = (HttpWebRequest)WebRequest.Create("https://github.com/" + ReleaseInfo.Repository + "/releases/latest");
            request.UserAgent = "WorkStation-lan/" + ReleaseInfo.Version;
            request.Method = "HEAD";
            request.Timeout = 120000;
            using (var response = (HttpWebResponse)request.GetResponse())
            {
                string prefix = "/" + ReleaseInfo.Repository + "/releases/tag/";
                string path = response.ResponseUri.AbsolutePath;
                if (response.ResponseUri.Host != "github.com" || !path.StartsWith(prefix, StringComparison.Ordinal))
                    throw new IOException("无法解析最新发布版本。");
                string tag = Uri.UnescapeDataString(path.Substring(prefix.Length));
                Version version;
                if (!Version.TryParse(tag.TrimStart('v'), out version)) throw new IOException("版本号格式无效。");
                string asset = "WorkStation-lan-" + version + "-Setup.exe";
                string root = "https://github.com/" + ReleaseInfo.Repository + "/releases/download/" + Uri.EscapeDataString(tag) + "/";
                return new Release { tag_name = tag, assets = new[] {
                    new Asset { name = asset, browser_download_url = root + asset },
                    new Asset { name = "SHA256SUMS.txt", browser_download_url = root + "SHA256SUMS.txt" }
                } };
            }
        }
    }

    private static Release LatestFromApi()
    {
        using (WebClient client = CreateClient())
        {
            string json = client.DownloadString("https://api.github.com/repos/" + ReleaseInfo.Repository + "/releases/latest");
            var release = new JavaScriptSerializer().Deserialize<Release>(json);
            if (release == null || string.IsNullOrEmpty(release.tag_name) || release.assets == null)
                throw new IOException("版本信息不完整，请稍后重试。");
            return release;
        }
    }

    private static string AssetUrl(Release release, string name)
    {
        foreach (Asset asset in release.assets)
        {
            Uri url;
            if (asset.name == name && Uri.TryCreate(asset.browser_download_url, UriKind.Absolute, out url) &&
                url.Scheme == Uri.UriSchemeHttps && url.Host == "github.com" &&
                url.AbsolutePath.StartsWith("/" + ReleaseInfo.Repository + "/releases/download/", StringComparison.Ordinal))
                return url.AbsoluteUri;
        }
        throw new IOException("此版本缺少安装包或校验文件，请稍后重试。");
    }

    internal static string Download(Release release, Version version, string directory)
    {
        string name = "WorkStation-lan-" + version + "-Setup.exe";
        string installer = Path.Combine(directory, name);
        using (WebClient client = CreateClient())
        {
            client.DownloadFile(AssetUrl(release, name), installer);
            client.DownloadFile(AssetUrl(release, "SHA256SUMS.txt"), Path.Combine(directory, "SHA256SUMS.txt"));
        }
        string expected = null;
        foreach (string line in File.ReadAllLines(Path.Combine(directory, "SHA256SUMS.txt")))
        {
            string[] parts = line.Split(new[] { ' ', '\t' }, StringSplitOptions.RemoveEmptyEntries);
            if (parts.Length == 2 && parts[1] == name) expected = parts[0];
        }
        using (var stream = File.OpenRead(installer))
        using (var hash = SHA256.Create())
            if (!string.Equals(expected, BitConverter.ToString(hash.ComputeHash(stream)).Replace("-", ""), StringComparison.OrdinalIgnoreCase))
                throw new IOException("安装包校验失败，请重新检查更新。");
        return installer;
    }

    internal static async void Check(Form owner, Button button)
    {
        button.Enabled = false;
        button.Text = "正在检查…";
        string temporary = null;
        try
        {
            Release release = await Task.Run(() => Latest());
            string tag = release.tag_name;
            Version next;
            if (!System.Version.TryParse(tag.TrimStart('v'), out next)) throw new IOException("版本号格式无效。");
            if (next <= new Version(ReleaseInfo.Version))
            {
                MessageBox.Show(owner, "当前已是最新版本 " + ReleaseInfo.Version, "检查更新");
                return;
            }
            if (MessageBox.Show(owner, "发现新版本 " + next + "，下载并安装？", "更新工作站",
                MessageBoxButtons.OKCancel, MessageBoxIcon.Question) != DialogResult.OK) return;
            temporary = Path.Combine(Path.GetTempPath(), "WorkStation-update-" + Guid.NewGuid());
            Directory.CreateDirectory(temporary);
            string directory = temporary;
            button.Text = "正在下载…";
            string installer = await Task.Run(() => Download(release, next, directory));
            Process.Start(new ProcessStartInfo(installer, "/SP-") { UseShellExecute = true });
            temporary = null;
            Application.ExitThread();
        }
        catch (Exception ex)
        {
            if (MessageBox.Show(owner, "更新失败。\n" + ex.Message +
                "\n请检查网络及系统代理。是否打开版本页面手动下载？", "检查更新",
                MessageBoxButtons.YesNo, MessageBoxIcon.Warning) == DialogResult.Yes)
                Process.Start(new ProcessStartInfo("https://github.com/" + ReleaseInfo.Repository + "/releases/latest") { UseShellExecute = true });
        }
        finally
        {
            if (temporary != null)
                try
                {
                    foreach (string file in Directory.GetFiles(temporary)) File.Delete(file);
                    Directory.Delete(temporary);
                }
                catch (IOException) { }
                catch (UnauthorizedAccessException) { }
            if (!button.IsDisposed) { button.Enabled = true; button.Text = "检查更新"; }
        }
    }
}
