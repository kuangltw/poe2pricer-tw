using System.Text.RegularExpressions;
using OpenCvSharp;
using Tune = Poe2Pricer.Core.Tuning.OmenGroups;

namespace Poe2Pricer.Core;

// Omens that share one artwork and differ only in the colour of their sparks, e.g.
// VoodooOmens2Yellow (Sinistral Exaltation) and VoodooOmens2Purple (Sinistral Annulment).
// A greyed-out one (not affordable with the current tribute) loses that colour, so the
// symbol alone cannot name it: it is marked uncertain ("!") until its tooltip is read.
public sealed partial class OmenGroups
{

    private readonly Dictionary<string, string[]> groupOf;
    private readonly Dictionary<string, CatalogItem> byId;

    // The hues of each member's art, as Hues gives them.
    private readonly Dictionary<string, double[]> hues = [];

    // dataDirectory: the catalogue's folder, for the art of the members.
    public OmenGroups(Catalog catalog, string dataDirectory)
    {
        byId = catalog.Items.ToDictionary(i => i.Id);
        groupOf = catalog
            .Items.Select(i => (i.Id, Art: ArtName().Match(i.Art)))
            .Where(i => i.Art.Success)
            .GroupBy(i => i.Art.Groups[1].Value)
            .Where(g => g.Count() > 1)
            .SelectMany(g => g.Select(i => (i.Id, Members: g.Select(m => m.Id).ToArray())))
            .ToDictionary(i => i.Id, i => i.Members);
        foreach (var id in groupOf.Keys)
        {
            using var art = Cv2.ImRead(Path.Combine(dataDirectory, byId[id].Image), ImreadModes.Unchanged);
            if (art.Empty() || art.Channels() != 4)
                continue;
            using var drawn = OnBlack(art);
            if (Hues(drawn) is { } of)
                hues[id] = of;
        }
    }

    private static Mat OnBlack(Mat bgra)
    {
        var bgr = new Mat(bgra.Size(), MatType.CV_8UC3);
        for (int y = 0; y < bgra.Rows; y++)
        for (int x = 0; x < bgra.Cols; x++)
        {
            var p = bgra.At<Vec4b>(y, x);
            bgr.Set(y, x, new Vec3b((byte)(p.Item0 * p.Item3 / 255), (byte)(p.Item1 * p.Item3 / 255), (byte)(p.Item2 * p.Item3 / 255)));
        }
        return bgr;
    }

    // How the hues of the coloured pixels of a cell (or of the art) are shared out, 1 in all;
    // null with too few of them.
    private static double[]? Hues(Mat bgr)
    {
        using var hsv = new Mat();
        Cv2.CvtColor(bgr, hsv, ColorConversionCodes.BGR2HSV);
        var counts = new double[Tune.HueBins];
        int n = 0;
        int edge = Math.Max(1, hsv.Rows / 20);
        for (int y = edge; y < hsv.Rows - edge; y++)
        for (int x = edge; x < hsv.Cols - edge; x++)
        {
            if (y < hsv.Rows * Tune.HueTop && x < hsv.Cols * Tune.HueLeft || y >= hsv.Rows * Tune.HueBottom && x >= hsv.Cols * Tune.HueRight)
                continue;
            var p = hsv.At<Vec3b>(y, x);
            if (p.Item1 < Tune.HueSaturation || p.Item2 < Tune.HueValue)
                continue;
            // OpenCV's hue runs from 0 to 179.
            counts[Math.Min(Tune.HueBins - 1, p.Item0 * Tune.HueBins / 180)]++;
            n++;
        }
        if (n < Tune.HuePixels)
            return null;
        return Enumerable.Range(0, Tune.HueBins)
            .Select(i => (counts[(i + Tune.HueBins - 1) % Tune.HueBins] + 2 * counts[i] + counts[(i + 1) % Tune.HueBins]) / (4.0 * n))
            .ToArray();
    }

    // The members of a group have the same shape, and the recognition compares colours point by
    // point: where the art lies a little off, or the stack number's backing covers sparks, the
    // colour of the wrong member can fit better, and with a clear lead. The hues as a whole do
    // not depend on where a spark lies. Named by them when one member leads; when none does and
    // the recognition's name is not the best, the name is open ("!") until the tooltip gives it.
    private ItemMatch ByHue(Mat bgr, ItemMatch item, string[] group)
    {
        var box = item.Bounds.Rect().Intersect(new Rect(0, 0, bgr.Width, bgr.Height));
        if (box.Width <= 0 || box.Height <= 0)
            return item;
        using var cell = new Mat(bgr, box);
        if (Hues(cell) is not { } seen || group.Any(id => !hues.ContainsKey(id)))
            return item;
        var ranked = group.Select(id => (Id: id, Share: hues[id].Zip(seen, Math.Min).Sum())).OrderByDescending(m => m.Share).ToArray();
        if (ranked[0].Share - ranked[1].Share < Tune.HueLead)
            return ranked[0].Id == item.CatalogId ? item : item with { Uncertain = true, Group = group };
        return item with { CatalogId = ranked[0].Id, Name = byId[ranked[0].Id].NameEn, Uncertain = false };
    }

    [GeneratedRegex(@"/(VoodooOmens\d+)[A-Za-z]*$")]
    private static partial Regex ArtName();

    public string[]? GroupOf(string? id) => id is not null && groupOf.TryGetValue(id, out var g) ? g : null;

    public Recognition MarkGreyed(Mat bgr, Recognition recognition, bool treatAllAsGrey = false)
    {
        var items = recognition
            .Items.Select(item =>
                item.Columns * item.Rows != 1 || GroupOf(item.CatalogId) is not { } group ? item
                : treatAllAsGrey || IsGrey(bgr, item.Bounds) ? item with { Uncertain = true, Group = group }
                // A guess the shape does not carry stays one: its colour says nothing.
                : item.Score < Tuning.Recognition.MinimumScore ? item
                : ByHue(bgr, item, group)
            )
            .ToArray();
        return recognition with { Items = items };
    }

    private static bool IsGrey(Mat bgr, Box cell)
    {
        double s = cell.Width / Tune.CellWidth;
        var inner = new Rect(
            cell.X + (int)(Tune.InnerX * s),
            cell.Y + (int)(Tune.InnerY * s),
            (int)(Tune.InnerWidth * s),
            (int)(Tune.InnerHeight * s)
        ).Intersect(new Rect(0, 0, bgr.Width, bgr.Height));
        using var roi = new Mat(bgr, inner);
        using var hsv = new Mat();
        Cv2.CvtColor(roi, hsv, ColorConversionCodes.BGR2HSV);
        var saturation = new List<byte>();
        for (int y = 0; y < hsv.Rows; y++)
        for (int x = 0; x < hsv.Cols; x++)
        {
            var p = hsv.At<Vec3b>(y, x);
            if (p.Item2 >= Tune.MinimumValue)
                saturation.Add(p.Item1);
        }
        if (saturation.Count <= Tune.MinimumPixels)
            return false;
        saturation.Sort();
        return saturation[(int)(saturation.Count * Tune.Percentile)] < Tune.GreySaturation;
    }
}
