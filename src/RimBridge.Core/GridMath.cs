using System;
using System.Collections.Generic;
using System.Text;

namespace RimBridge.Core
{
    public sealed class Region
    {
        public int Cells, MinX, MinZ, MaxX, MaxZ;
        public double CenterX, CenterZ, AvgValue;
    }

    /// <summary>Pure grid helpers (no game types) so they can be unit tested. Index = z * w + x.</summary>
    public static class GridMath
    {
        public const float DigitStep = 0.15f;   // digit d  =>  value in [d*0.15, (d+1)*0.15), 9 = >=1.35

        /// <summary>One line per row (z=0 first). '?' unknown/hidden, '.' cannot grow, '0'-'9' growth bucket, '#' blocked.</summary>
        public static string EncodeRows(float[] v, bool[] known, int w, int h)
        {
            var sb = new StringBuilder(w * h + h);
            for (int z = 0; z < h; z++)
            {
                for (int x = 0; x < w; x++)
                {
                    int i = z * w + x;
                    if (!known[i]) sb.Append('?');
                    else if (v[i] < 0f) sb.Append('.');
                    else sb.Append((char)('0' + Math.Min(9, (int)(v[i] / DigitStep + 1e-4f))));
                }
                if (z < h - 1) sb.Append('\n');
            }
            return sb.ToString();
        }

        /// <summary>Average of known, growable (v &gt;= 0) cells per block; -1 where a block has none.</summary>
        public static float[] BlockAverages(float[] v, bool[] known, int w, int h, int block, out int bw, out int bh)
        {
            bw = (w + block - 1) / block; bh = (h + block - 1) / block;
            var res = new float[bw * bh];
            for (int bz = 0; bz < bh; bz++)
                for (int bx = 0; bx < bw; bx++)
                {
                    double sum = 0; int n = 0;
                    for (int z = bz * block; z < Math.Min(h, (bz + 1) * block); z++)
                        for (int x = bx * block; x < Math.Min(w, (bx + 1) * block); x++)
                        {
                            int i = z * w + x;
                            if (known[i] && v[i] >= 0f) { sum += v[i]; n++; }
                        }
                    res[bz * bw + bx] = n == 0 ? -1f : (float)(sum / n);
                }
            return res;
        }

        /// <summary>4-connected regions of known cells with v &gt;= minValue, largest first.</summary>
        public static List<Region> FindRegions(float[] v, bool[] known, int w, int h, float minValue, int minCells, int maxRegions)
        {
            var seen = new bool[w * h];
            var regions = new List<Region>();
            var stack = new Stack<int>();
            for (int start = 0; start < w * h; start++)
            {
                if (seen[start] || !known[start] || v[start] < minValue) continue;
                var r = new Region { MinX = int.MaxValue, MinZ = int.MaxValue, MaxX = -1, MaxZ = -1 };
                double sx = 0, sz = 0, sv = 0;
                stack.Push(start); seen[start] = true;
                while (stack.Count > 0)
                {
                    int i = stack.Pop(); int x = i % w, z = i / w;
                    r.Cells++; sx += x; sz += z; sv += v[i];
                    if (x < r.MinX) r.MinX = x; if (x > r.MaxX) r.MaxX = x;
                    if (z < r.MinZ) r.MinZ = z; if (z > r.MaxZ) r.MaxZ = z;
                    if (x > 0) Visit(i - 1);
                    if (x < w - 1) Visit(i + 1);
                    if (z > 0) Visit(i - w);
                    if (z < h - 1) Visit(i + w);
                }
                if (r.Cells >= minCells)
                {
                    r.CenterX = sx / r.Cells; r.CenterZ = sz / r.Cells; r.AvgValue = sv / r.Cells;
                    regions.Add(r);
                }
                void Visit(int j)
                {
                    if (!seen[j] && known[j] && v[j] >= minValue) { seen[j] = true; stack.Push(j); }
                }
            }
            regions.Sort((a, b) => b.Cells.CompareTo(a.Cells));
            if (regions.Count > maxRegions) regions.RemoveRange(maxRegions, regions.Count - maxRegions);
            return regions;
        }

        /// <summary>Sizes of 4-connected components of mask, largest first.</summary>
        public static List<int> ComponentSizes(bool[] mask, int w, int h)
        {
            var v = new float[w * h]; var known = new bool[w * h];
            for (int i = 0; i < v.Length; i++) { known[i] = mask[i]; v[i] = 1f; }
            var res = new List<int>();
            foreach (var r in FindRegions(v, known, w, h, 0f, 1, int.MaxValue)) res.Add(r.Cells);
            return res;
        }
    }
}
