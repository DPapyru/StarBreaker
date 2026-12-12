#nullable enable

using System;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;

namespace StarBreaker.Players;

public static class PlayerRenderer
{
        public static void Draw(SpriteBatch batch, Texture2D pixel, Vector2 foot, ReadOnlySpan<PlayerBone> bones)
        {
                float scale = StandingScale(batch.GraphicsDevice.Viewport.Height);
                foreach (PlayerBone bone in bones)
                {
                        var (center, length, rotation) = Project(foot, bone.Start, bone.End, scale);
                        float width = bone.Part switch
                        {
                                PlayerPart.Head => 9f,
                                PlayerPart.UpperBody => 11f,
                                PlayerPart.LowerBody => 8f,
                                PlayerPart.LeftThigh or PlayerPart.RightThigh => 5f,
                                _ => 4f,
                        };
                        batch.Draw(
                                pixel, center, null, FacingColor(bone.FacingRadians), rotation,
                                new Vector2(0.5f), new Vector2(MathF.Max(1f, length), width * scale), SpriteEffects.None, 0f
                        );
                }
        }

        public static Vector2 ProjectFoot(Vector2 position, float footZ, int elevationStep, Vector2 camera) =>
                position - camera - new Vector2(0f, footZ * elevationStep);

        public static float StandingScale(int viewportHeight) => viewportHeight * 0.25f / PlayerPose.StandingHeight;

        public static (Vector2 Center, float Length, float Rotation) Project(Vector2 foot, Vector3 start, Vector3 end, float scale = 1f)
        {
                var a = new Vector2(start.X, start.Y - start.Z);
                var b = new Vector2(end.X, end.Y - end.Z);
                Vector2 axis = b - a;
                return (foot + (a + b) * (0.5f * scale), axis.Length() * scale, MathF.Atan2(axis.Y, axis.X));
        }

        public static Color FacingColor(float radians)
        {
                ReadOnlySpan<float> angles = [0f, MathF.PI / 6f, MathF.PI / 4f, MathF.PI / 2f, 3f * MathF.PI / 4f, 5f * MathF.PI / 6f, MathF.PI];
                radians = MathF.Abs(MathHelper.WrapAngle(radians));
                int slot = 0;
                while (slot + 1 < angles.Length && radians > (angles[slot] + angles[slot + 1]) * 0.5f)
                {
                        ++slot;
                }

                float hue = slot * 6f / angles.Length;
                float x = 1f - MathF.Abs(hue % 2f - 1f);
                return hue switch
                {
                        < 1f => new Color(1f, x, 0f),
                        < 2f => new Color(x, 1f, 0f),
                        < 3f => new Color(0f, 1f, x),
                        < 4f => new Color(0f, x, 1f),
                        < 5f => new Color(x, 0f, 1f),
                        _ => new Color(1f, 0f, x),
                };
        }
}
