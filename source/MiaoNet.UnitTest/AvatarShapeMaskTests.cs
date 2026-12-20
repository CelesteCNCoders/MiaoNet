using Celeste.Mod.MiaoNet;

namespace MiaoNet.UnitTest;

[TestClass]
public class AvatarShapeMaskTests
{
    [TestMethod]
    public void Rectangle_PreservesEveryPixel()
    {
        Assert.AreEqual(1f, AvatarShapeMask.GetCoverage(AvatarShape.Rectangle, 0.5f, 0.5f, 64));
        Assert.AreEqual(1f, AvatarShapeMask.GetCoverage(AvatarShape.Rectangle, 63.5f, 63.5f, 64));
    }

    [TestMethod]
    public void Circle_ClearsCornersAndPreservesCenter()
    {
        Assert.AreEqual(0f, AvatarShapeMask.GetCoverage(AvatarShape.Circle, 0.5f, 0.5f, 64));
        Assert.AreEqual(1f, AvatarShapeMask.GetCoverage(AvatarShape.Circle, 32f, 32f, 64));
    }

    [TestMethod]
    public void RoundedRectangle_RoundsCornersAndPreservesStraightEdges()
    {
        Assert.AreEqual(0f, AvatarShapeMask.GetCoverage(AvatarShape.RoundedRectangle, 0.5f, 0.5f, 64));
        Assert.AreEqual(1f, AvatarShapeMask.GetCoverage(AvatarShape.RoundedRectangle, 0.5f, 32f, 64));
    }
}
