using CatX.Services;
using System.Windows;

namespace CatX.Tests;

[TestClass]
public sealed class CatPettingTests
{
    [TestMethod]
    public void ClickLaysCatDownRubbingPurrsThenCatGetsUp()
    {
        var area = new Rect(-1280, -100, 1280, 800);
        var cat = new CatBehavior(area, 42);
        cat.BeginPetting();
        Assert.AreEqual(CatMood.SettlingForPets, cat.Mood);
        Assert.IsFalse(cat.CanChaseMouse);
        cat.RubBelly(20);
        Assert.IsFalse(cat.Purring, "Purr only once the cat is lying down.");
        var origin = cat.Position;
        for (var i = 0; i < 52; i++) cat.Step(.05, area, new Point());
        Assert.AreEqual(CatMood.Petting, cat.Mood);
        cat.RubBelly(0);
        Assert.IsFalse(cat.Purring, "A stationary pointer is not rubbing.");
        cat.RubBelly(8);
        Assert.IsTrue(cat.Purring);
        for (var i = 0; i < 10; i++) cat.Step(.05, area, new Point());
        Assert.IsFalse(cat.Purring);
        for (var i = 0; i < 400; i++)
        {
            cat.RubBelly(8);
            cat.Step(.05, area, new Point(i % 2 * 500, 100));
        }
        Assert.AreEqual(CatMood.Petting, cat.Mood, "Rubbing keeps the cat content, despite cursor reversals.");
        Assert.AreEqual(origin, cat.Position);
        for (var i = 0; i < 215; i++) cat.Step(.05, area, new Point());
        Assert.IsFalse(cat.BeingPetted);
        Assert.IsFalse(cat.Purring);
        Assert.IsNull(cat.NapSpot);
    }

    [TestMethod]
    public void PettingSleepingCatClearsBedAndCanBeRestartedWhileGettingUp()
    {
        var area = new Rect(0, 0, 1280, 800);
        var cat = new CatBehavior(area, 1) { ChaseCursor = false };
        for (var i = 0; i < 1500 && cat.Mood != CatMood.Sleeping; i++) cat.Step(.05, area, new Point());
        Assert.AreEqual(CatMood.Sleeping, cat.Mood);
        cat.BeginPetting();
        Assert.IsNull(cat.NapSpot);
        for (var i = 0; i < 215; i++) cat.Step(.05, area, new Point());
        Assert.AreEqual(CatMood.GettingUp, cat.Mood);
        cat.BeginPetting();
        Assert.AreEqual(CatMood.SettlingForPets, cat.Mood);
    }

    [TestMethod]
    public void PurrIsFiniteQuietPcmWithNoExternalAudioDependency()
    {
        var wave = PurrSound.CreateWave();
        Assert.AreEqual("RIFF", System.Text.Encoding.ASCII.GetString(wave, 0, 4));
        Assert.AreEqual(22050, BitConverter.ToInt32(wave, 24));
        Assert.HasCount(88244, wave);
        var peak = Enumerable.Range(0, (wave.Length - 44) / 2).Max(i => Math.Abs((int)BitConverter.ToInt16(wave, 44 + i * 2)));
        Assert.IsGreaterThan(100, peak);
        Assert.IsLessThan(8000, peak);
    }
}
