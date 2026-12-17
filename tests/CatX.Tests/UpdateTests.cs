using CatX.Services;
using System.Text.Json;
using System.IO;

namespace CatX.Tests;

[TestClass]
public class UpdateTests
{
    private static string Release(string number) => JsonSerializer.Serialize(new
    {
        tag_name = "v" + number, draft = false, prerelease = false,
        assets = new[] { new {
            name = $"CatX-Setup-{number}.exe", size = 123, state = "uploaded",
            browser_download_url = $"https://github.com/digitalrcs/CatX/releases/download/v{number}/CatX-Setup-{number}.exe",
            digest = "sha256:" + new string('a', 64)
        } }
    });

    [TestMethod]
    public void OnlyNewerStableVersions()
    {
        var current = new Version(1,5,0,0);
        Assert.IsNull(CatUpdate.Select(Release("1.4.9"), current));
        Assert.IsNull(CatUpdate.Select(Release("1.5.0"), current));
        Assert.AreEqual(new Version(1,10,0), CatUpdate.Select(Release("1.10.0"), current)?.Version);
        foreach (var version in new[] { "1.6", "1.6.0-beta", "1.6.0.0", "1.x.0" })
            Assert.Throws<InvalidDataException>(() => CatUpdate.Select(Release(version), current));
    }

    [TestMethod]
    public void RejectUnexpectedAssetOrPreview()
    {
        var json = Release("1.5.1");
        foreach (var invalid in new[] { json.Replace("github.com", "example.com"), json.Replace("sha256:", "sha512:"),
            json.Replace("false", "true"), json.Replace("123", "0") })
            Assert.Throws<InvalidDataException>(() => CatUpdate.Select(invalid, new Version(1,5,0)));
    }
}
