using Beyon2Reason.Services;

namespace Beyon2Reason.Test;

public class VisibilityMapTests
{
    static VisibilityMap CreateMap() => new(new NavigationGrid(640f, 640f, 32f), new[] { 0, 1 });

    [Test]
    public void ANewMap_IsAllUnexplored()
    {
        var map = CreateMap();

        Assert.That(map.StateAt(0, 300f, 300f), Is.EqualTo(VisibilityMap.Unexplored));
        Assert.That(map.Tracks(0), Is.True);
        Assert.That(map.Tracks(5), Is.False);
    }

    [Test]
    public void TwoSourcesInOneCell_KeepTheLargerRanges()
    {
        var map = CreateMap();
        map.BeginUpdate(0);
        map.AddSource(0, 300f, 300f, 100f, 0f);
        map.AddSource(0, 305f, 305f, 200f, 0f); // the same cell: sight 200 wins
        map.EndUpdate(0);

        Assert.That(map.StateAt(0, 300f + 150f, 300f), Is.EqualTo(VisibilityMap.Visible));
    }

    [Test]
    public void SightWinsOverRadar_AndRadarOverNothing()
    {
        var map = CreateMap();
        map.BeginUpdate(0);
        map.AddSource(0, 320f, 320f, 64f, 300f);
        map.EndUpdate(0);

        Assert.That(map.StateAt(0, 320f, 320f), Is.EqualTo(VisibilityMap.Visible));
        Assert.That(map.StateAt(0, 320f + 200f, 320f), Is.EqualTo(VisibilityMap.Radar));
        Assert.That(map.StateAt(0, 620f, 20f), Is.EqualTo(VisibilityMap.Unexplored));
    }

    [Test]
    public void AfterTheSourceIsGone_TheCellsItSawAreExplored_AndTheRadarOnesAreNot()
    {
        var map = CreateMap();
        map.BeginUpdate(0);
        map.AddSource(0, 320f, 320f, 64f, 300f);
        map.EndUpdate(0);

        map.BeginUpdate(0);
        map.EndUpdate(0); // nobody is there any more

        Assert.That(map.StateAt(0, 320f, 320f), Is.EqualTo(VisibilityMap.Explored));
        Assert.That(map.StateAt(0, 320f + 200f, 320f), Is.EqualTo(VisibilityMap.Unexplored), "radar does not explore");
    }

    [Test]
    public void TheTeams_DoNotShareWhatTheySee()
    {
        var map = CreateMap();
        map.BeginUpdate(0);
        map.AddSource(0, 100f, 100f, 100f, 0f);
        map.EndUpdate(0);
        map.BeginUpdate(1);
        map.EndUpdate(1);

        Assert.That(map.StateAt(0, 100f, 100f), Is.EqualTo(VisibilityMap.Visible));
        Assert.That(map.StateAt(1, 100f, 100f), Is.EqualTo(VisibilityMap.Unexplored));
    }

    [Test]
    public void ARangeNearTheEdge_IsCutOffAtTheMap()
    {
        var map = CreateMap();
        map.BeginUpdate(0);
        map.AddSource(0, 5f, 5f, 300f, 0f);

        Assert.DoesNotThrow(() => map.EndUpdate(0));
        Assert.That(map.StateAt(0, 100f, 100f), Is.EqualTo(VisibilityMap.Visible));
    }

    [Test]
    public void TheBase64Frame_UsesTwoBitsPerCell_RowByRow()
    {
        var map = CreateMap();
        map.BeginUpdate(0);
        map.AddSource(0, 16f, 16f, 8f, 0f); // only the very first cell
        map.EndUpdate(0);

        byte[] packed = Convert.FromBase64String(map.EncodeBase64(0));

        Assert.That(packed, Has.Length.EqualTo(20 * 20 / 4));
        Assert.That(packed[0] & 3, Is.EqualTo((int)VisibilityMap.Visible), "cell 0 sits in the lowest two bits of byte 0");
        Assert.That(packed[0] >> 2, Is.EqualTo(0));
        Assert.That(packed.Skip(1).All(value => value == 0), Is.True);
    }
}
