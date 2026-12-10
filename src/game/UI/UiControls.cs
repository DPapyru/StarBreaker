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
                    (batch, origin) => DrawRect(batch, pixel, Place(bounds, origin), color),
                    Offset: bounds.Location,
                    Children: children
                );
        }

        public static UiView.Element Label(
                SystemFontRenderer? fontRenderer,
                Rectangle bounds,
                Color textColor,
                Func<string> textProvider,
                float fontSize = SystemFontRenderer.DefaultFontSize,
                bool centered = false
        )
        {
                return new UiView.Element(
                        (batch, origin) => DrawLabelText(
                                batch,
                                Place(bounds, origin),
                                fontRenderer,
                                textProvider,
                                textColor,
                                fontSize,
                                centered
                        ),
                        Offset: bounds.Location
                );
        }

        public static UiView.Element Label(
                SystemFontRenderer? fontRenderer,
                Rectangle bounds,
                Color textColor,
                string text,
                float fontSize = SystemFontRenderer.DefaultFontSize,
                bool centered = false
        )
        {
                return Label(fontRenderer, bounds, textColor, () => text, fontSize, centered);
        }

        public static UiView.Element Button(
            Texture2D pixel,
            Rectangle bounds,
            Color color,
            Action onClick
        )
        {
                return Button(pixel, bounds, color, onClick, null, (Func<string>?)null);
        }

        public static UiView.Element Button(
                Texture2D? pixel,
                Rectangle bounds,
                Color color,
                Action onClick,
                SystemFontRenderer? fontRenderer,
                string label,
                Color? textColor = null,
                float fontSize = SystemFontRenderer.DefaultFontSize
        )
        {
                return Button(
                        pixel,
                        bounds,
                        color,
                        onClick,
                        fontRenderer,
                        () => label,
                        textColor,
                        fontSize
                );
        }

        public static UiView.Element Button(
                Texture2D? pixel,
                Rectangle bounds,
                Color color,
                Action onClick,
                SystemFontRenderer? fontRenderer,
                Func<string>? textProvider,
                Color? textColor = null,
                float fontSize = SystemFontRenderer.DefaultFontSize
        )
        {
                var localBounds = Place(bounds, Point.Zero);
                var hovered = false;
                var hoverColor = Color.Lerp(color, Color.White, 0.25f);
                var resolvedTextColor = textColor ?? Color.White;

                return new UiView.Element(
                    (batch, origin) =>
                    {
                            var target = Place(bounds, origin);
                            DrawRect(batch, pixel, target, hovered ? hoverColor : color);
                            DrawLabelText(
                                    batch,
                                    target,
                                    fontRenderer,
                                    textProvider,
                                    resolvedTextColor,
                                    fontSize,
                                    centered: true
                            );
                    },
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

        public static Vector2 CalculateTextPosition(
                Rectangle bounds,
                Vector2 textSize,
                bool centered
        )
        {
                float x = centered
                        ? bounds.X + (bounds.Width - textSize.X) * 0.5f
                        : bounds.X;
                float y = bounds.Y + (bounds.Height - textSize.Y) * 0.5f;
                return new Vector2(MathF.Round(x), MathF.Round(y));
        }

        public static void DrawRect(
                SpriteBatch? batch,
                Texture2D? pixel,
                Rectangle target,
                Color color
        )
        {
                if (batch is null || batch.IsDisposed || pixel is null || pixel.IsDisposed)
                {
                        return;
                }

                batch.Draw(pixel, target, color);
        }

        public static void DrawLabelText(
                SpriteBatch? batch,
                Rectangle target,
                SystemFontRenderer? fontRenderer,
                Func<string>? textProvider,
                Color textColor,
                float fontSize,
                bool centered
        )
        {
                if (
                        batch is null
                        || batch.IsDisposed
                        || fontRenderer is not { IsReady: true }
                        || textProvider is null
                )
                {
                        return;
                }

                string text = textProvider();
                if (string.IsNullOrEmpty(text))
                {
                        return;
                }

                Vector2 size = fontRenderer.MeasureText(text, fontSize);
                Vector2 position = CalculateTextPosition(target, size, centered);
                fontRenderer.DrawText(batch, text, position, textColor, fontSize);
        }
}
