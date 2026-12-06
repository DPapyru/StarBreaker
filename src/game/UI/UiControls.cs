#nullable enable

using System;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;

namespace StarBreaker.UI;

public static class UiControls
{
    public static UiView.Element Panel(
        Texture2D pixel,
        Rectangle bounds,
        Color color,
        params UiView.Element[] children
    )
    {
        return new UiView.Element(
            (batch, origin) => batch.Draw(pixel, Place(bounds, origin), color),
            Offset: bounds.Location,
            Children: children
        );
    }

    public static UiView.Element Button(
        Texture2D pixel,
        Rectangle bounds,
        Color color,
        Action onClick
    )
    {
        var localBounds = Place(bounds, Point.Zero);
        var hovered = false;
        var hoverColor = Color.Lerp(color, Color.White, 0.25f);

        return new UiView.Element(
            (batch, origin) =>
                batch.Draw(pixel, Place(bounds, origin), hovered ? hoverColor : color),
            localBounds.Contains,
            OnClick: onClick,
            OnMouseEnter: () => hovered = true,
            OnMouseLeave: () => hovered = false,
            Offset: bounds.Location
        );
    }

    public static UiView.Element ProgressBar(
        Texture2D pixel,
        Rectangle bounds,
        Color trackColor,
        Color fillColor,
        Func<float> progress
    )
    {
        return new UiView.Element(
            (batch, origin) =>
            {
                var track = Place(bounds, origin);
                batch.Draw(pixel, track, trackColor);

                var fraction = Math.Clamp(progress(), 0f, 1f);
                var fill = track;
                fill.Width = fraction > 0f ? (int)(track.Width * (double)fraction) : 0;
                if (fill.Width > 0)
                {
                    batch.Draw(pixel, fill, fillColor);
                }
            },
            Offset: bounds.Location
        );
    }

    public static UiView.Element InputField(Texture2D pixel, Rectangle bounds)
    {
        // TODO: 接入文本输入和编辑。
        return new UiView.Element(
            (batch, origin) =>
            {
                var field = Place(bounds, origin);
                batch.Draw(pixel, field, Color.Black);
                batch.Draw(
                    pixel,
                    new Rectangle(field.X, field.Bottom - 1, field.Width, 1),
                    Color.LightSlateGray
                );
            },
            Offset: bounds.Location
        );
    }

    public static Rectangle Place(Rectangle bounds, Point origin)
    {
        bounds.Location = origin;
        return bounds;
    }
}
