using System;
using System.Diagnostics;
using System.IO;
using System.Security.Cryptography;
using System.Threading.Tasks;
using System.Web.Script.Serialization;
using System.Windows.Forms;
using System.Collections.Generic;

internal static class ClientUpdates
{
    private static string Gh(string arguments)
    {
        using (var process = new Process { StartInfo = new ProcessStartInfo("gh.exe", arguments) {
            UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true, RedirectStandardError = true } })
        {
            process.Start();
            Task<string> output = process.StandardOutput.ReadToEndAsync();
            Task<string> error = process.StandardError.ReadToEndAsync();
            if (!process.WaitForExit(120000)) { process.Kill(); throw new IOException("GitHub 请求超时，请稍后重试。"); }
            Task.WaitAll(output, error);
            if (process.ExitCode != 0) throw new IOException("无法读取私有版本。请确认 GitHub CLI 已登录且有仓库权限。\n" + error.Result);
            return output.Result;
        }
    }

    internal static async void Check(Form owner, Button button)
    {
        button.Enabled = false;
        string temporary = null;
        try
        {
            string json = await Task.Run(() => Gh("release view --repo " + ReleaseInfo.Repository + " --json tagName"));
            var release = new JavaScriptSerializer().Deserialize<Dictionary<string, object>>(json);
            string tag = (string)release["tagName"];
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
            string asset = "WorkStation-lan-" + next.ToString() + "-Setup.exe";
            // Only validated numeric versions are passed to gh.
            string versionTag = "v" + next;
            string directory = temporary;
            await Task.Run(() => Gh("release download " + versionTag + " --repo " + ReleaseInfo.Repository +
                " --pattern " + asset + " --pattern SHA256SUMS.txt --dir \"" + directory + "\""));
            string installer = Path.Combine(temporary, asset);
            string expected = null;
            foreach (string line in File.ReadAllLines(Path.Combine(temporary, "SHA256SUMS.txt")))
            {
                string[] parts = line.Split(new[] { ' ', '\t' }, StringSplitOptions.RemoveEmptyEntries);
                if (parts.Length == 2 && parts[1] == asset) expected = parts[0];
            }
            using (var stream = File.OpenRead(installer))
            using (var hash = SHA256.Create())
                if (!string.Equals(expected, BitConverter.ToString(hash.ComputeHash(stream)).Replace("-", ""), StringComparison.OrdinalIgnoreCase))
                    throw new IOException("安装包校验失败，请重新检查更新。");
            Process.Start(new ProcessStartInfo(installer, "/SP-") { UseShellExecute = true });
            temporary = null;
            Application.ExitThread();
        }
        catch (Exception ex)
        {
            MessageBox.Show(owner, "更新失败。\n" + ex.Message + "\n首次使用请安装 GitHub CLI，并运行 gh auth login。", "检查更新",
                MessageBoxButtons.OK, MessageBoxIcon.Warning);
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
            if (!button.IsDisposed) button.Enabled = true;
        }
    }
}
