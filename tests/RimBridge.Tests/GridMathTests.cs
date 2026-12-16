using System.Linq;
using RimBridge.Core;
using Xunit;

public class GridMathTests
{
    private static (float[], bool[]) Make(int w, int h, float fill = 1f)
    {
        var v = new float[w * h]; var k = new bool[w * h];
        for (int i = 0; i < v.Length; i++) { v[i] = fill; k[i] = true; }
        return (v, k);
    }

    [Fact]
    public void EncodeRowsExactSmallCase()
    {
        var v = new float[] { 0f, 0.9f, 1.4f, -1f };
        var k = new[] { true, true, true, true };
        Assert.Equal("069.", GridMath.EncodeRows(v, k, 4, 1));
        k[1] = false;
        Assert.Equal("0?9.", GridMath.EncodeRows(v, k, 4, 1));
    }

    [Fact]
    public void BlockAveragesIgnoreUnknownAndUngrowable()
    {
        var (v, k) = Make(4, 4, 1f);
        v[0] = -1f; k[1] = false; v[2] = 0.5f; v[3] = 0.5f;           // top-left block: 2 cells grow (v[4],v[5]) => 1.0
        int bw, bh;
        var b = GridMath.BlockAverages(v, k, 4, 4, 2, out bw, out bh);
        Assert.Equal(2, bw); Assert.Equal(2, bh);
        Assert.Equal(1f, b[0], 3);
        Assert.Equal(0.75f, b[1], 3);                                    // (0.5+0.5+1+1)/4
        for (int i = 0; i < v.Length; i++) { v[i] = -1f; }
        Assert.All(GridMath.BlockAverages(v, k, 4, 4, 2, out bw, out bh), x => Assert.Equal(-1f, x));
    }

    [Fact]
    public void FindRegionsSeparatesAndSortsAndFilters()
    {
        // 6x3: region A (cells 0..2 in row 0 + row 1 col 0) = 4 cells; region B = 2 cells at far right; low cell breaks connectivity
        var (v, k) = Make(6, 3, 0f);
        foreach (var i in new[] { 0, 1, 2, 6 }) v[i] = 1f;
        foreach (var i in new[] { 4, 5 }) v[i] = 1.2f;
        var r = GridMath.FindRegions(v, k, 6, 3, 0.9f, 2, 10);
        Assert.Equal(2, r.Count);
        Assert.Equal(4, r[0].Cells); Assert.Equal(0, r[0].MinX); Assert.Equal(2, r[0].MaxX); Assert.Equal(0, r[0].MinZ); Assert.Equal(1, r[0].MaxZ);
        Assert.Equal(2, r[1].Cells); Assert.Equal(1.2, r[1].AvgValue, 3);
        Assert.Single(GridMath.FindRegions(v, k, 6, 3, 0.9f, 3, 10));    // minCells filter
        Assert.Single(GridMath.FindRegions(v, k, 6, 3, 0.9f, 2, 1));     // maxRegions cap
    }

    [Fact]
    public void FindRegionsIgnoresUnknownCells()
    {
        var (v, k) = Make(3, 1, 1f);
        k[1] = false;                                                    // hidden cell splits the strip
        Assert.Equal(2, GridMath.FindRegions(v, k, 3, 1, 0.5f, 1, 10).Count);
    }

    [Fact]
    public void ComponentSizesLargestFirst()
    {
        var m = new[] { true, true, false, false, false, false, true, false, true };   // 3x3 => 2,1,1
        Assert.Equal(new[] { 2, 1, 1 }, GridMath.ComponentSizes(m, 3, 3).ToArray());
    }

    [Fact]
    public void LargeGridDoesNotOverflowStack()
    {
        var (v, k) = Make(250, 250, 1f);
        var r = GridMath.FindRegions(v, k, 250, 250, 0.5f, 1, 5);
        Assert.Single(r); Assert.Equal(62500, r[0].Cells);
    }
}
