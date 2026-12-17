#nullable enable

using System;
using Microsoft.Xna.Framework;
using StarBreaker.Entities;
using StarBreaker.Entities.Components;
using StarBreaker.Tiles;

namespace StarBreaker.Players;

public sealed class PlayerPhysics
{
        public const float JumpHeight = 1.5f;
        public const double TimeToApex = 0.3;
        public const double Gravity = 2 * JumpHeight / (TimeToApex * TimeToApex);

        public readonly Entity _entity;
        public readonly TileMap _map;
        public readonly TileColliderComponent _collider;
        public double _height;
        public double _verticalVelocity;

        public float FootZ => (float)_height;
        public float VerticalVelocity => (float)_verticalVelocity;
        public bool IsGrounded { get; set; } = true;

        public PlayerPhysics(Entity entity, TileMap map)
        {
                _entity = entity;
                _map = map;
                var size = new Vector2(map.TileSize * 0.5f);
                _collider = new TileColliderComponent(size, -size * 0.5f, maxStepUp: 0) { AutoUpdateElevation = false };
                _height = _collider.GetSupportElevation(entity, map);
        }

        public void SetVerticalVelocity(float verticalVelocity) => _verticalVelocity = verticalVelocity;

        public Vector2 Update(Vector2 velocity, bool jumpPressed, float deltaSeconds)
        {
                if (deltaSeconds <= 0f)
                        return Vector2.Zero;

                if (jumpPressed && IsGrounded)
                        _verticalVelocity = Gravity * TimeToApex;

                Vector2 start = _entity.Position;
                int steps = (int)MathF.Ceiling(deltaSeconds * 60f);
                float dt = deltaSeconds / steps;
                for (int i = 0; i < steps; ++i)
                {
                        Move(velocity * dt, dt);
                }

                return _entity.Position - start;
        }

        public void Move(Vector2 delta, float dt)
        {
                double nextHeight = _height + (_verticalVelocity - Gravity * dt * 0.5) * dt;
                _verticalVelocity -= Gravity * dt;
                _collider.CurrentElevation = (int)Math.Floor(Math.Max(_height, nextHeight));
                _collider.MoveAndCollide(_entity, _map, delta);

                int support = _collider.GetSupportElevation(_entity, _map);
                IsGrounded = nextHeight <= support;
                _height = IsGrounded ? support : nextHeight;
                if (IsGrounded)
                        _verticalVelocity = 0;
        }
}
