using AklatKamay.Shared.Images;

namespace AklatKamay.UnitTests;

public class ImagePlanTests
{
    [Theory]
    [InlineData(100, null, true, 100, 50)]
    [InlineData(null, 100, true, 200, 100)]
    [InlineData(100, 100, true, 100, 50)]
    [InlineData(100, 100, false, 100, 100)]
    [InlineData(null, null, true, 400, 200)]
    public void Resize_follows_the_requested_sides(int? width, int? height, bool keep, int expectedWidth, int expectedHeight) =>
        Assert.Equal((expectedWidth, expectedHeight), ImagePlan.Resize(400, 200, width, height, keep));

    [Fact]
    public void Fit_within_never_enlarges()
    {
        Assert.Equal((400, 200), ImagePlan.FitWithin(400, 200, 1000));
        Assert.Equal((100, 50), ImagePlan.FitWithin(400, 200, 100));
    }

    [Theory]
    [InlineData(0, 10, false)]
    [InlineData(10001, 10, false)]
    [InlineData(8000, 8000, false)]
    [InlineData(800, 600, true)]
    public void Sizes_are_limited(int width, int height, bool allowed) =>
        Assert.Equal(allowed, ImagePlan.Check(ImagePlan.Whole(100, 100, ImagePlan.Png) with { Width = width, Height = height }, 100, 100) is null);
}
