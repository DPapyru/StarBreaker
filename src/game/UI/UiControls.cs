#nullable enable

using System;
using System.Text;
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

        public static UiView.Element InputField(
            Texture2D pixel,
            Rectangle bounds,
            Action<string>? onTextChanged = null,
            string initialText = ""
        )
        {
                var localBounds = Place(bounds, Point.Zero);
                var text = new StringBuilder(initialText);
                var focused = false;

                return new UiView.Element(
                    (batch, origin) =>
                    {
                            var field = Place(bounds, origin);
                            batch.Draw(pixel, field, Color.Black);
                            batch.Draw(
                        pixel,
                        new Rectangle(field.X, field.Bottom - 1, field.Width, 1),
                        focused ? Color.CornflowerBlue : Color.LightSlateGray
                    );
                    },
                    localBounds.Contains,
                    Offset: bounds.Location,
                    OnTextInput: character => ApplyTextInput(text, character, onTextChanged),
                    OnFocusChanged: isFocused => focused = isFocused,
                    TextInputSize: new Point(bounds.Width, bounds.Height)
                );
        }

        public static void ApplyTextInput(
            StringBuilder text,
            char character,
            Action<string>? onTextChanged
        )
        {
                if (character == '\b')
                {
                        if (text.Length == 0)
                        {
                                return;
                        }

                        text.Length -= 1;
                        onTextChanged?.Invoke(text.ToString());
                        return;
                }

                if (char.IsControl(character))
                {
                        return;
                }

                text.Append(character);
                onTextChanged?.Invoke(text.ToString());
        }

        public static Rectangle Place(Rectangle bounds, Point origin)
        {
                bounds.Location = origin;
                return bounds;
        }
}
