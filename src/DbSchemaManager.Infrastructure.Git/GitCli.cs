using System.ComponentModel;
using System.Diagnostics;
using System.Text;
using DbSchemaManager.Application.Git;

namespace DbSchemaManager.Infrastructure.Git;

/// <summary>在指定資料夾執行電腦上的 <c>git</c> 指令。</summary>
internal static class GitCli
{
    public static byte[] RunBytes(string workingDirectory, params string[] args)
    {
        var info = new ProcessStartInfo("git")
        {
            WorkingDirectory = workingDirectory,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            UseShellExecute = false,
            CreateNoWindow = true,
        };
        // 路徑不跳脫成 "\344\275..."，輸出語言固定，錯誤訊息才好辨識
        info.ArgumentList.Add("-c");
        info.ArgumentList.Add("core.quotepath=false");
        foreach (var arg in args)
        {
            info.ArgumentList.Add(arg);
        }

        info.Environment["LC_ALL"] = "C";

        Process process;
        try
        {
            process = Process.Start(info)!;
        }
        catch (Win32Exception ex)
        {
            throw new GitCommandException($"無法執行 git，請確認電腦已安裝 git：{ex.Message}");
        }

        using (process)
        {
            using var output = new MemoryStream();
            var errorTask = process.StandardError.ReadToEndAsync();
            process.StandardOutput.BaseStream.CopyTo(output);
            process.WaitForExit();
            if (process.ExitCode != 0)
            {
                throw new GitCommandException($"git {string.Join(' ', args)} 失敗：{errorTask.Result.Trim()}");
            }

            return output.ToArray();
        }
    }

    public static string Run(string workingDirectory, params string[] args) =>
        Encoding.UTF8.GetString(RunBytes(workingDirectory, args)).TrimEnd('\r', '\n');
}
