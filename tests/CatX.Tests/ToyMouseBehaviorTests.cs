using CatX.Services;
using System.Windows;

namespace CatX.Tests;

[TestClass]
public sealed class ToyMouseBehaviorTests
{
    [TestMethod]
    public void LongGiftTripCompletesDespiteNapDeadlineAndExcitedCursor()
    {
        var area = new Rect(-3840, -200, 3840, 1600);
        var cats = Enumerable.Range(0, 2).Select(i => new CatBehavior(area, i, i, 2)).ToArray();
        var mouse = new ToyMouseBehavior(7);
        mouse.RequestVisit(); mouse.Step(.05, area, cats, true);
        SetMouse(mouse, "Activity", MouseActivity.SeekingCheese);
        SetMouse(mouse, "Position", cats[0].Center);
        SetMouse(mouse, "Hunter", cats[0]);
        cats[0].PreviewPose(CatMood.MouseChase, .05);
        Assert.IsTrue(mouse.TryCatch(cats[0]));
        SetField(cats[0], "_napIn", .01);
        var travelSeconds = 0d;
        var stillDeliveringAfterOldLimit = false;
        for (var i = 0; i < 1200 && mouse.Meals == 0; i++)
        {
            mouse.Step(.05, area, cats, true);
            if (mouse.Activity == MouseActivity.Offering)
            {
                travelSeconds += .05;
                if (travelSeconds > 12 && mouse.Gifts == 0) stillDeliveringAfterOldLimit = true;
            }
            foreach (var cat in cats)
                cat.Step(.05, area, new Point(-1800 + i % 2 * 350, 400), cats, mouse);
        }
        Assert.IsTrue(stillDeliveringAfterOldLimit, "Long deliveries must outlive the former 10-second deadline.");
        Assert.AreEqual(1, mouse.Gifts);
        Assert.AreEqual(1, mouse.Meals);
        Assert.AreEqual(0, mouse.Escapes);
        Assert.IsGreaterThan(20d, travelSeconds);
    }

    [TestMethod]
    public void RandomHunterIsExclusiveAndPettingPassesTheTurnToAnotherCat()
    {
        var area = new Rect(0, 0, 1920, 1080);
        var cats = Enumerable.Range(0, 8).Select(i => new CatBehavior(area, i, i, 8) { ChaseCursor = false }).ToArray();
        var mouse = new ToyMouseBehavior(42);
        var hunters = new HashSet<CatBehavior>();
        for (var trip = 0; trip < 30; trip++)
        {
            mouse.Reset(); mouse.RequestVisit();
            mouse.Step(.05, area, cats, true);
            mouse.Step(.05, area, cats, true);
            Assert.IsNotNull(mouse.Hunter);
            hunters.Add(mouse.Hunter);
        }
        Assert.IsGreaterThan(3, hunters.Count);
        var previousHunter = mouse.Hunter!;
        previousHunter.BeginPetting();
        mouse.Step(.05, area, cats, true);
        Assert.AreNotSame(previousHunter, mouse.Hunter);
        Assert.AreEqual(CatMood.SettlingForPets, previousHunter.Mood);
        SetMouse(mouse, "Activity", MouseActivity.SeekingCheese);
        var bystander = cats.First(cat => cat != mouse.Hunter && cat != previousHunter);
        bystander.PreviewPose(CatMood.MouseChase, .05);
        SetMouse(mouse, "Position", bystander.Center);
        Assert.IsFalse(mouse.TryCatch(bystander), "A bystander cannot steal the designated hunter's catch.");
        mouse.Reset();
        Assert.IsNull(mouse.Hunter);
    }

    [TestMethod]
    public void StalledMouseCommitsToEscapeThenResumesCheeseTrip()
    {
        var area = new Rect(-1280, -100, 1280, 800);
        var cat = new CatBehavior(area, 1) { PlayfulMouse = false };
        var mouse = new ToyMouseBehavior(42);
        mouse.RequestVisit();
        mouse.Step(.05, area, [], true);
        SetMouse(mouse, "Activity", MouseActivity.SeekingCheese);
        SetMouse(mouse, "Position", cat.Center + new Vector(100, 0));
        SetMouse(mouse, "CheesePosition", cat.Center);
        SetField(mouse, "_target", cat.Center);
        SetField(mouse, "_nimble", true);
        var origin = mouse.Position;
        for (var i = 0; i < 100 && mouse.Escapes == 0; i++) mouse.Step(.05, area, [cat], true);
        Assert.IsGreaterThan(0, mouse.Escapes, "An unreachable target must trigger recovery.");
        for (var i = 0; i < 30; i++)
        {
            var before = mouse.Position;
            mouse.Step(.05, area, [cat], true);
            Assert.IsLessThanOrEqualTo(ToyMouseBehavior.EscapeSpeed * .05 + .001, (mouse.Position - before).Length);
            Assert.IsTrue(area.Contains(mouse.Position));
        }
        Assert.IsGreaterThan(150d, (mouse.Position - origin).Length);
        for (var i = 0; i < 3000 && mouse.Deliveries == 0; i++) mouse.Step(.05, area, [], true);
        Assert.AreEqual(1, mouse.Deliveries);
    }

    [TestMethod]
    public void CapturedMouseIsOfferedWithHeartsThenEatenWithoutEscape()
    {
        var area = new Rect(0, 0, 1280, 800);
        var cats = Enumerable.Range(0, 2).Select(i => new CatBehavior(area, i, i, 2) { ChaseCursor = false }).ToArray();
        var mouse = new ToyMouseBehavior(7);
        mouse.RequestVisit(); mouse.Step(.05, area, cats, true);
        SetMouse(mouse, "Activity", MouseActivity.SeekingCheese);
        SetMouse(mouse, "Position", cats[0].Center);
        SetMouse(mouse, "Hunter", cats[0]);
        cats[0].PreviewPose(CatMood.MouseChase, .05);
        Assert.IsTrue(mouse.TryCatch(cats[0]));
        var offered = false;
        for (var i = 0; i < 300 && mouse.Gifts == 0; i++)
        {
            mouse.Step(.05, area, cats, true);
            offered |= mouse.Activity == MouseActivity.Offering;
            foreach (var cat in cats) cat.Step(.05, area, new Point(), cats, mouse);
        }
        Assert.IsTrue(offered);
        Assert.AreEqual(1, mouse.Gifts);
        Assert.IsTrue(cats.All(cat => cat.LoveOffering));
        for (var i = 0; i < 30 && mouse.Activity == MouseActivity.Offering; i++)
        {
            mouse.Step(.05, area, cats, true);
            foreach (var cat in cats) cat.Step(.05, area, new Point(), cats, mouse);
        }
        Assert.AreEqual(MouseActivity.Eaten, mouse.Activity);
        Assert.AreEqual(1, mouse.Meals);
        Assert.AreEqual(CatMood.Eating, cats[1].Mood);
        Assert.AreEqual(0, mouse.Escapes);
        Assert.IsNull(mouse.GiftCarrier);
        Assert.AreEqual(1, mouse.Catches);
        Assert.IsTrue(cats.All(cat => !mouse.TryCatch(cat)));
    }

    [TestMethod]
    public void StalledGiftAndRemovedRecipientReleaseMouseAndResetClearsRecovery()
    {
        foreach (var removeFriend in new[] { false, true })
        {
            var area = new Rect(0, 0, 1280, 800);
            var cats = Enumerable.Range(0, 2).Select(i => new CatBehavior(area, i, i, 2)).ToArray();
            var mouse = new ToyMouseBehavior(7);
            mouse.RequestVisit(); mouse.Step(.05, area, cats, true);
            SetMouse(mouse, "Activity", MouseActivity.SeekingCheese);
            SetMouse(mouse, "Position", cats[0].Center);
            SetMouse(mouse, "Hunter", cats[0]);
            cats[0].PreviewPose(CatMood.MouseChase, .05);
            Assert.IsTrue(mouse.TryCatch(cats[0]));
            for (var i = 0; i < 45; i++) mouse.Step(.05, area, cats, true);
            Assert.AreEqual(MouseActivity.Offering, mouse.Activity);
            // Freeze the cats: even an unreachable recipient must not hold the scene.
            for (var i = 0; i < 210 && mouse.Activity == MouseActivity.Offering; i++)
                mouse.Step(.05, area, removeFriend ? [cats[0]] : cats, true);
            Assert.AreEqual(MouseActivity.SeekingCheese, mouse.Activity);
            Assert.AreEqual(0, mouse.Gifts);
            mouse.Step(.05, area, cats, false);
            Assert.IsFalse(mouse.Visible);
            Assert.IsNull(mouse.GiftCarrier);
            mouse.RequestVisit(); mouse.Step(.05, area, cats, true);
            SetMouse(mouse, "Activity", MouseActivity.SeekingCheese);
            SetMouse(mouse, "Position", cats[0].Center);
            SetMouse(mouse, "Hunter", cats[0]);
            SetField(cats[0], "_caughtFor", 0d);
            cats[0].PreviewPose(CatMood.MouseChase, .05);
            Assert.IsTrue(mouse.TryCatch(cats[0]), "Reset must clear temporary escape protection.");
        }
    }

    private static void SetMouse(ToyMouseBehavior mouse, string name, object value) =>
        typeof(ToyMouseBehavior).GetProperty(name)!.SetValue(mouse, value);
    private static void SetField(object instance, string name, object value) =>
        instance.GetType().GetField(name, System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)!.SetValue(instance, value);

    [TestMethod]
    public void MouseFindsCheeseCarriesItAndDeliversThroughSameHole()
    {
        foreach (var seed in new[] { 7, 42, 1234 })
        {
            var area = new Rect(-1920, -120, 1920, 1080);
            var mouse = new ToyMouseBehavior(seed);
            mouse.RequestVisit();
            var points = new List<Point>();
            var hole = new Point();
            Point? previous = null;
            var visited = false;
            var returned = false;
            var carried = false;
            var reachedCheese = false;
            for (var i = 0; i < 150 * 60; i++)
            {
                mouse.Step(1d / 60, area, [], true);
                if (mouse.Visible)
                {
                    if (previous is Point last)
                    {
                        Assert.AreEqual(hole, mouse.Hole);
                        Assert.IsLessThanOrEqualTo(ToyMouseBehavior.WalkSpeed / 60 + .001, (mouse.Position - last).Length);
                    }
                    else hole = mouse.Hole;
                    Assert.IsTrue(area.Contains(new Rect(mouse.Position.X - 29, mouse.Position.Y - 17, 58, 34)));
                    carried |= mouse.CarryingCheese;
                    reachedCheese |= (mouse.Position - mouse.CheesePosition).Length < 3;
                    points.Add(mouse.Position);
                    previous = mouse.Position;
                    visited |= mouse.Activity == MouseActivity.SeekingCheese;
                }
                else if (previous.HasValue)
                {
                    Assert.IsLessThanOrEqualTo(3d, (mouse.Position - (hole - new Vector(mouse.Outward * 40, 0))).Length);
                    returned = true;
                    break;
                }
            }
            Assert.IsTrue(visited && returned, $"Seed {seed}: {mouse.Activity}, position {mouse.Position}, hole {mouse.Hole}, cheese {mouse.CheesePosition}, delivered {mouse.Deliveries}");
            Assert.IsTrue(carried && reachedCheese);
            Assert.AreEqual(1, mouse.Deliveries);
            Assert.AreEqual(0, mouse.Catches);
            Assert.IsGreaterThan(500d, points.Max(p => (p - hole).Length));
        }
    }

    [TestMethod]
    public void EightCatsTakeTurnsFollowingOneMouseWithoutDelayingNaps()
    {
        var area = new Rect(0, 0, 1920, 1080);
        var cats = Enumerable.Range(0, 8).Select(i => new CatBehavior(area, i, i, 8) { ChaseCursor = false }).ToArray();
        var mouse = new ToyMouseBehavior(42);
        var returns = 0;
        var followers = new HashSet<CatBehavior>();
        var sleepers = new HashSet<CatBehavior>();
        for (var i = 0; i < 600 * 60; i++)
        {
            var previous = mouse.Position;
            var wasVisible = mouse.Visible;
            mouse.Step(1d / 60, area, cats, true);
            if (wasVisible && !mouse.Visible) returns++;
            if (wasVisible && mouse.Visible)
                Assert.IsLessThanOrEqualTo(ToyMouseBehavior.EscapeSpeed / 60 + .001, (mouse.Position - previous).Length);
            foreach (var cat in cats)
            {
                cat.Step(1d / 60, area, new Point(), cats, mouse);
                if (cat.Mood == CatMood.MouseChase) followers.Add(cat);
                if (cat.Mood == CatMood.Sleeping) sleepers.Add(cat);
                Assert.IsTrue(area.Contains(new Rect(cat.Position, new Size(CatBehavior.Width, CatBehavior.Height))));
            }
            Assert.IsLessThanOrEqualTo(1, cats.Count(cat => cat.Mood == CatMood.MouseChase), "Only the selected hunter may chase.");
        }
        Assert.IsGreaterThan(0, returns, "The shared mouse must be able to return even with eight cats.");
        Assert.IsGreaterThan(1, followers.Count, "Hunting should rotate among randomly selected cats.");
        Assert.HasCount(8, sleepers);
    }

    [TestMethod]
    public void CatsCanCatchMouseAndMouseCanWinCheeseTrips()
    {
        var area = new Rect(0, 0, 1600, 1000);
        var catches = 0;
        var deliveries = 0;
        var ran = false;
        for (var seed = 0; seed < 8; seed++)
        {
            var cats = Enumerable.Range(0, 3).Select(i => new CatBehavior(area, seed * 10 + i, i, 3) { ChaseCursor = false }).ToArray();
            var mouse = new ToyMouseBehavior(seed);
            mouse.RequestVisit();
            for (var i = 0; i < 240 * 20; i++)
            {
                mouse.Step(.05, area, cats, true);
                foreach (var cat in cats)
                {
                    cat.Step(.05, area, new Point(), cats, mouse);
                    ran |= cat.Mood == CatMood.MouseChase && cat.Speed > 170;
                }
                if (mouse.Activity == MouseActivity.Caught)
                {
                    Assert.IsFalse(mouse.CarryingCheese);
                    var count = mouse.Catches;
                    foreach (var cat in cats) Assert.IsFalse(mouse.TryCatch(cat));
                    Assert.AreEqual(count, mouse.Catches, "Only one cat can win a catch.");
                }
            }
            catches += mouse.Catches;
            deliveries += mouse.Deliveries;
        }
        Assert.IsTrue(ran);
        Assert.IsGreaterThan(0, catches);
        Assert.IsGreaterThan(0, deliveries);
    }

    [TestMethod]
    public void DisableDisplayChangeAndLongPauseAreHandled()
    {
        var area = new Rect(0, 0, 1280, 800);
        var mouse = new ToyMouseBehavior(42);
        mouse.RequestVisit();
        mouse.Step(.016, area, [], true);
        Assert.IsTrue(mouse.Visible);
        var before = mouse.Position;
        mouse.Step(60, area, [], true);
        Assert.IsLessThanOrEqualTo(ToyMouseBehavior.WalkSpeed * .05 + .001, (mouse.Position - before).Length);
        mouse.Step(.016, new Rect(-1280, 0, 1280, 800), [], true);
        Assert.IsFalse(mouse.Visible);
        mouse.RequestVisit();
        mouse.Step(.016, area, [], true);
        mouse.Step(.016, area, [], false);
        Assert.IsFalse(mouse.Visible);
        mouse.RequestVisit();
        mouse.Step(.016, new Rect(-100, 0, 100, 100), [], true);
        Assert.IsFalse(mouse.Visible);
    }
}
