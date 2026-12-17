#nullable enable

using System;
using Microsoft.Xna.Framework;
using StarBreaker.Entities;
using StarBreaker.Entities.Components;
using StarBreaker.Tiles;

namespace StarBreaker.Players;

public sealed class PlayerPhysics
{
        public static readonly float DefaultJumpHeight = 1.5f;
        public static readonly double DefaultTimeToApex = 0.3;
        public static readonly float DefaultColliderTileRatio = 0.5f;
        public static readonly float DefaultSubstepRate = 60f;

        public readonly Entity _entity;
        public readonly TileMap _map;
        public readonly TileColliderComponent _collider;
        public double _height;
        public double _verticalVelocity;

        public float JumpHeight { get; set; } = DefaultJumpHeight;
        public double TimeToApex { get; set; } = DefaultTimeToApex;
        public float SubstepRate { get; set; } = DefaultSubstepRate;
        public double Gravity => 2.0 * JumpHeight / (TimeToApex * TimeToApex);
        public float FootZ => (float)_height;
        public float VerticalVelocity
        {
                get => (float)_verticalVelocity;
                set => _verticalVelocity = value;
        }

        public bool IsGrounded { get; set; } = true;

        public PlayerPhysics(Entity entity, TileMap map)
        {
                _entity = entity;
                _map = map;
                var size = new Vector2(map.TileSize * DefaultColliderTileRatio);
                _collider = new TileColliderComponent(size, -size * 0.5f, maxStepUp: 0) { AutoUpdateElevation = false };
                _height = _collider.GetSupportElevation(entity, map);
        }

        public Vector2 Update(Vector2 velocity, bool jumpPressed, float deltaSeconds)
        {
                if (deltaSeconds <= 0f)
                        return Vector2.Zero;

                if (jumpPressed && IsGrounded)
                        _verticalVelocity = Gravity * TimeToApex;

                Vector2 start = _entity.Position;
                int steps = (int)MathF.Ceiling(deltaSeconds * SubstepRate);
                float dt = deltaSeconds / steps;
                for (int i = 0; i < steps; ++i)
                {
                        Move(velocity * dt, dt);
                }

                return _entity.Position - start;
        }

        public void Move(Vector2 delta, float dt)
        {
                double gravity = Gravity;
                double nextHeight = _height + (_verticalVelocity - gravity * dt * 0.5) * dt;
                _verticalVelocity -= gravity * dt;
                _collider.CurrentElevation = (int)Math.Floor(Math.Max(_height, nextHeight));
                _collider.MoveAndCollide(_entity, _map, delta);

                int support = _collider.GetSupportElevation(_entity, _map);
                IsGrounded = nextHeight <= support;
                _height = IsGrounded ? support : nextHeight;
                if (IsGrounded)
                        _verticalVelocity = 0;
        }
}
