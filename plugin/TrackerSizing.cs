using System;

internal enum DeckTrackerSide { Auto, Left, Right }

/// <summary>Client-free size and scroll maths for the deck tracker panel (NativeMatchTracker). The panel's default size is what the
/// tracker computes from the screen and the list; it is also the maximum. The player's size is kept as a share of that default
/// (50-100% of the width, 75-100% of the height), so it holds across resolutions, UI scales and list lengths.</summary>
internal static class TrackerSizing
{
    internal const float MinWidthShare = .5f, MinHeightShare = .75f;

    internal static bool AnchorsLeft(DeckTrackerSide side, bool phone) =>
        side == DeckTrackerSide.Left || (side == DeckTrackerSide.Auto && phone);

    internal static float PanelX(float screenWidth, float panelWidth, float margin, bool left) =>
        left ? margin : Math.Max(margin, screenWidth - margin - panelWidth);

    internal static float CornerX(float x, float width, float itemWidth, bool right) =>
        right ? x + width - itemWidth : x;

    /// <summary>A share held to [min, 1]; a missing, NaN or infinite value means the default size.</summary>
    internal static float ClampShare(float share, float min)
    {
        if (float.IsNaN(share) || float.IsInfinity(share)) return 1f;
        return Math.Max(min, Math.Min(1f, share));
    }

    internal static float WidthShare(float share) => ClampShare(share, MinWidthShare);
    internal static float HeightShare(float share) => ClampShare(share, MinHeightShare);

    /// <summary>The panel's size in pixels for a share of its default size. Never above the default, never below the minimum.</summary>
    internal static float Size(float defaultSize, float share, float minShare) => Math.Max(0f, defaultSize) * ClampShare(share, minShare);

    /// <summary>The share after a drag of the corner handle that grew the panel by <paramref name="grow"/> pixels (negative shrinks).</summary>
    internal static float ShareAfterDrag(float startShare, float defaultSize, float grow, float minShare)
    {
        if (defaultSize <= 0f || float.IsNaN(grow) || float.IsInfinity(grow)) return ClampShare(startShare, minShare);
        return ClampShare(ClampShare(startShare, minShare) + grow / defaultSize, minShare);
    }

    internal static int ToPercent(float share) => (int)Math.Round(ClampShare(share, 0f) * 100f);
    internal static float FromPercent(int percent) => percent / 100f;

    internal static float MaxScroll(float content, float view) => Math.Max(0f, content - view);

    internal static float ClampScroll(float scroll, float content, float view)
    {
        if (float.IsNaN(scroll)) return 0f;
        return Math.Max(0f, Math.Min(MaxScroll(content, view), scroll));
    }

    /// <summary>The scrollbar thumb's length on a track as long as the view: the view's share of the content, never under
    /// <paramref name="minLength"/> (or the track).</summary>
    internal static float ThumbLength(float content, float view, float minLength)
    {
        if (view <= 0f) return 0f;
        if (content <= view) return view;
        return Math.Min(view, Math.Max(minLength, view * view / content));
    }

    /// <summary>The thumb's offset down the track for a scroll position.</summary>
    internal static float ThumbOffset(float scroll, float content, float view, float thumb)
    {
        float max = MaxScroll(content, view);
        if (max <= 0f) return 0f;
        return ClampScroll(scroll, content, view) / max * Math.Max(0f, view - thumb);
    }

    /// <summary>The scroll position for a thumb offset: the inverse of <see cref="ThumbOffset"/>.</summary>
    internal static float ScrollAtThumbOffset(float offset, float content, float view, float thumb)
    {
        float travel = view - thumb;
        if (travel <= 0f) return 0f;
        return ClampScroll(offset / travel * MaxScroll(content, view), content, view);
    }
}
