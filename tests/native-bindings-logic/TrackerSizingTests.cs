// The deck tracker's size and scroll maths (TrackerSizing). Client-free.
internal static class TrackerSizingTests
{
    private static void Check(bool ok, string name)
    {
        if (!ok) throw new Exception("tracker sizing: " + name);
        Console.WriteLine("PASS tracker sizing: " + name);
    }

    private static bool Near(float a, float b) => Math.Abs(a - b) < 1e-4f;

    internal static void Run()
    {
        Check(TrackerSizing.AnchorsLeft(DeckTrackerSide.Auto, true) && !TrackerSizing.AnchorsLeft(DeckTrackerSide.Auto, false)
            && TrackerSizing.AnchorsLeft(DeckTrackerSide.Left, false) && !TrackerSizing.AnchorsLeft(DeckTrackerSide.Right, true)
            && Near(TrackerSizing.PanelX(1280, 400, 12, true), 12) && Near(TrackerSizing.PanelX(1280, 400, 12, false), 868),
            "Phone UI defaults away from End Turn and explicit sides override Auto");
        foreach (bool left in new[] { true, false })
        {
            float x = TrackerSizing.PanelX(1280, 400, 12, left);
            float handle = TrackerSizing.CornerX(x, 400, 24, right: left);
            float minimize = TrackerSizing.CornerX(x + 4, 392, 16, right: !left);
            float verticalGrip = TrackerSizing.CornerX(handle + 4, 16, 3, right: left);
            Check(Near(handle, left ? x + 376 : x) && Near(minimize, left ? x + 4 : x + 380)
                && Near(verticalGrip, left ? handle + 17 : handle + 4),
                "inner handle and mirrored grip, outer minimize button (" + (left ? "left" : "right") + ")");
        }
        // Default is the maximum; the minimum is half the width and three quarters of the height of the default.
        Check(Near(TrackerSizing.Size(400f, 1f, TrackerSizing.MinWidthShare), 400f), "default share keeps the default width");
        Check(Near(TrackerSizing.Size(400f, 2f, TrackerSizing.MinWidthShare), 400f), "no share goes above the default");
        Check(Near(TrackerSizing.Size(400f, 0f, TrackerSizing.MinWidthShare), 200f), "width never goes under 50%");
        Check(Near(TrackerSizing.Size(800f, 0f, TrackerSizing.MinHeightShare), 600f), "height never goes under 75%");
        // The default may depend on the screen: the same share gives the matching size at another resolution.
        Check(Near(TrackerSizing.Size(1000f, .6f, TrackerSizing.MinWidthShare), 600f) && Near(TrackerSizing.Size(500f, .6f, TrackerSizing.MinWidthShare), 300f),
            "a share scales with the default size");
        Check(Near(TrackerSizing.WidthShare(float.NaN), 1f) && Near(TrackerSizing.HeightShare(float.PositiveInfinity), 1f), "a broken saved value means the default");
        Check(Near(TrackerSizing.WidthShare(-3f), .5f) && Near(TrackerSizing.HeightShare(.1f), .75f), "a too-small saved value is raised to the minimum");
        Check(Near(TrackerSizing.Size(-10f, 1f, .5f), 0f), "a negative default is an empty panel, not a negative one");

        // The handle drag: growth in pixels over the default size, clamped.
        Check(Near(TrackerSizing.ShareAfterDrag(1f, 400f, -100f, .5f), .75f), "dragging in by a quarter shrinks by a quarter");
        Check(Near(TrackerSizing.ShareAfterDrag(1f, 400f, -900f, .5f), .5f), "a long drag in stops at the minimum");
        Check(Near(TrackerSizing.ShareAfterDrag(.6f, 400f, 900f, .5f), 1f), "a long drag out stops at the default");
        Check(Near(TrackerSizing.ShareAfterDrag(.8f, 0f, 50f, .5f), .8f), "no default size leaves the share as it was");
        Check(Near(TrackerSizing.ShareAfterDrag(.8f, 400f, float.NaN, .5f), .8f), "a broken delta leaves the share as it was");

        // Saved as whole percentages.
        Check(TrackerSizing.ToPercent(.5f) == 50 && TrackerSizing.ToPercent(1f) == 100 && TrackerSizing.ToPercent(.756f) == 76, "shares round to whole percentages");
        Check(Near(TrackerSizing.FromPercent(75), .75f), "a percentage is a share");

        // Scrolling.
        Check(Near(TrackerSizing.MaxScroll(500f, 300f), 200f) && Near(TrackerSizing.MaxScroll(200f, 300f), 0f), "only a longer list scrolls");
        Check(Near(TrackerSizing.ClampScroll(-5f, 500f, 300f), 0f) && Near(TrackerSizing.ClampScroll(999f, 500f, 300f), 200f), "scroll stays in range");
        Check(Near(TrackerSizing.ClampScroll(50f, 200f, 300f), 0f), "a list that fits is not scrolled (the panel grew)");
        float thumb = TrackerSizing.ThumbLength(600f, 300f, 20f);
        Check(Near(thumb, 150f) && Near(TrackerSizing.ThumbLength(100000f, 300f, 20f), 20f) && Near(TrackerSizing.ThumbLength(200f, 300f, 20f), 300f), "thumb length follows the view, with a minimum");
        Check(Near(TrackerSizing.ThumbOffset(0f, 600f, 300f, thumb), 0f) && Near(TrackerSizing.ThumbOffset(300f, 600f, 300f, thumb), 150f), "thumb runs the whole track");
        Check(Near(TrackerSizing.ScrollAtThumbOffset(75f, 600f, 300f, thumb), 150f) && Near(TrackerSizing.ScrollAtThumbOffset(500f, 600f, 300f, thumb), 300f)
            && Near(TrackerSizing.ScrollAtThumbOffset(-10f, 600f, 300f, thumb), 0f), "dragging the thumb maps back to a clamped scroll");
    }
}
