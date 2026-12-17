using CatX.Services;
using Microsoft.Win32;

namespace CatX.Tests;

[TestClass]
public class WindowsStartupTests
{
    [TestMethod]
    public void StartupTracksExactCopyAndPreservesOtherEntries()
    {
        var path = $@"Software\CatX-Test-{Guid.NewGuid():N}";
        using var key = Registry.CurrentUser.CreateSubKey(path);
        try
        {
            var installed = new WindowsStartup(@"C:\My Apps\CatX.exe", path);
            var portable = new WindowsStartup(@"D:\CatX.exe", path);
            key.SetValue("Other", "unchanged");
            Assert.IsFalse(installed.Enabled);
            installed.Enabled = true;
            Assert.AreEqual("\"C:\\My Apps\\CatX.exe\" --startup", key.GetValue("CatX"));
            Assert.IsTrue(installed.Enabled);
            portable.Enabled = false;
            Assert.IsTrue(installed.Enabled);
            installed.Enabled = false;
            Assert.IsNull(key.GetValue("CatX"));
            Assert.AreEqual("unchanged", key.GetValue("Other"));
        }
        finally { Registry.CurrentUser.DeleteSubKey(path); }
    }
}
