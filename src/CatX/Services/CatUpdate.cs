using System.Diagnostics;
using System.IO;
using System.Net.Http;
using System.Security.Cryptography;
using System.Text.Json;

namespace CatX.Services;

internal sealed record CatUpdate(Version Version, string Url, long Size, string Digest)
{
    internal static readonly Version Current = typeof(CatUpdate).Assembly.GetName().Version!;
    private const string Publisher = "Daniel Roberts Jr.";
    private static readonly HttpClient Client = new()
    {
        DefaultRequestHeaders = { { "User-Agent", $"CatX/{Current.ToString(3)}" } },
        MaxResponseContentBufferSize = 1024 * 1024
    };

    internal static async Task<CatUpdate?> CheckAsync(CancellationToken token)
    {
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(token);
        timeout.CancelAfter(TimeSpan.FromSeconds(15));
        var json = await Client.GetStringAsync("https://api.github.com/repos/digitalrcs/CatX/releases/latest", timeout.Token);
        return Select(json, Current);
    }

    internal static CatUpdate? Select(string json, Version current)
    {
        using var document = JsonDocument.Parse(json);
        var release = document.RootElement;
        var tag = release.GetProperty("tag_name").GetString();
        if (release.GetProperty("draft").GetBoolean() || release.GetProperty("prerelease").GetBoolean() ||
            tag is not { Length: > 1 and <= 32 } || tag[0] != 'v' ||
            !Version.TryParse(tag[1..], out var version) || version.Build < 0 ||
            tag != $"v{version.ToString(3)}") throw new InvalidDataException();
        if (version <= current) return null;

        var name = $"CatX-Setup-{version}.exe";
        var url = $"https://github.com/digitalrcs/CatX/releases/download/{tag}/{name}";
        var asset = release.GetProperty("assets").EnumerateArray().Single(a => a.GetProperty("name").GetString() == name);
        var size = asset.GetProperty("size").GetInt64();
        var digest = asset.GetProperty("digest").GetString();
        if (size is <= 0 or > 536870912 || asset.GetProperty("state").GetString() != "uploaded" ||
            asset.GetProperty("browser_download_url").GetString() != url ||
            digest is not { Length: 71 } || !digest.StartsWith("sha256:", StringComparison.Ordinal) ||
            !digest[7..].All(Uri.IsHexDigit)) throw new InvalidDataException();
        return new(version, url, size, digest[7..]);
    }

    internal async Task DownloadAsync(string path, IProgress<int> progress, CancellationToken token)
    {
        using var response = await Client.GetAsync(Url, HttpCompletionOption.ResponseHeadersRead, token);
        response.EnsureSuccessStatusCode();
        await using var source = await response.Content.ReadAsStreamAsync(token);
        await using var output = new FileStream(path, FileMode.CreateNew, FileAccess.Write, FileShare.None, 81920, true);
        var buffer = new byte[81920];
        int last = -1;
        while (await source.ReadAsync(buffer, token) is int count && count > 0)
        {
            if (output.Position + count > Size) throw new InvalidDataException();
            await output.WriteAsync(buffer.AsMemory(0, count), token);
            int percent = (int)(100 * output.Position / Size);
            if (percent != last) progress.Report(last = percent);
        }
        if (output.Position != Size) throw new InvalidDataException();
    }

    internal void Verify(FileStream file)
    {
        var info = FileVersionInfo.GetVersionInfo(file.Name);
        // Inno Setup pads its version resource strings with spaces.
        if (file.Length != Size || !Convert.ToHexString(SHA256.HashData(file)).Equals(Digest, StringComparison.OrdinalIgnoreCase)
            || info.ProductName?.TrimEnd(' ') != "CatX Keyboard Guard"
            || info.FileDescription?.TrimEnd(' ') != "CatX Keyboard Guard Installer"
            || new Version(info.FileMajorPart, info.FileMinorPart, info.FileBuildPart) != Version
            || VerifyPublisher(file.Name) != null) throw new InvalidDataException();
    }

    // Use the system copy of Windows PowerShell and its built-in module.
    // Pass the path as data, keep the command fixed and use only exit codes.
    // No waiting on redirected output. A stalled trust check has a deadline.
    internal static string? VerifyPublisher(string path)
    {
        const string command =
            "$ErrorActionPreference='Stop';try {" +
            "Import-Module ($PSHOME+'\\Modules\\Microsoft.PowerShell.Security\\Microsoft.PowerShell.Security.psd1');" +
            "$s=Microsoft.PowerShell.Security\\Get-AuthenticodeSignature -LiteralPath $env:CATX_INSTALLER;" +
            "if($s.Status -ne 'Valid' -or !$s.TimeStamperCertificate){exit 2};" +
            "$c=$s.SignerCertificate;" +
            "$dn=$c.SubjectName.Decode([System.Security.Cryptography.X509Certificates.X500DistinguishedNameFlags]::UseNewLines);" +
            "if($c.GetNameInfo('SimpleName',$false) -cne '" + Publisher + "' -or " +
            "($dn -split '\\r?\\n') -cnotcontains 'O=" + Publisher + "'){exit 3};exit 0" +
            "}catch{exit 4}";
        var shell = Path.Combine(Environment.SystemDirectory, @"WindowsPowerShell\v1.0\powershell.exe");
        var start = new ProcessStartInfo(shell, "-NoLogo -NoProfile -NonInteractive -Command \"" + command + "\"")
        {
            WorkingDirectory = Environment.SystemDirectory,
            WindowStyle = ProcessWindowStyle.Hidden, UseShellExecute = false, CreateNoWindow = true
        };
        start.EnvironmentVariables["CATX_INSTALLER"] = path;
        using (var check = Process.Start(start))
        {
            if (check == null) return "Windows could not check the signature.";
            if (!check.WaitForExit(30000))
            {
                if (!check.HasExited) check.Kill();
                return "The Windows signature check timed out.";
            }
            switch (check.ExitCode)
            {
                case 0: return null;
                case 2: return "The signature or timestamp is missing or invalid.";
                case 3: return "This installer was signed by a different publisher.";
                default: return "Windows could not check the signature.";
            }
        }
    }
}
