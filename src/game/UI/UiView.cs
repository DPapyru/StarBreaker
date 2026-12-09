#nullable enable

using System;
using System.Collections.Generic;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using Microsoft.Xna.Framework.Input;
using StarBreaker.Input;

namespace StarBreaker.UI;

public sealed class UiView
{
        public readonly record struct Element(
            Action<SpriteBatch, Point> Draw,
            Func<Point, bool>? HitTest = null,
            Action? OnClick = null,
            Action? OnMouseEnter = null,
            Action? OnMouseLeave = null,
            Point Offset = default,
            Element[]? Children = null,
            Action<char>? OnTextInput = null,
            Action<bool>? OnFocusChanged = null,
            Point TextInputSize = default
        )
        {
                public Element(
                    Action<SpriteBatch> Draw,
                    Func<Point, bool>? HitTest = null,
                    Action? OnClick = null,
                    Action? OnMouseEnter = null,
                    Action? OnMouseLeave = null
                )
                    : this(
                        (spriteBatch, _) => Draw(spriteBatch),
                        HitTest,
                        OnClick,
                        OnMouseEnter,
                        OnMouseLeave
                    )
                { }
        }

        public readonly (Element Element, Point Origin)[] _elements;
        public int _hoveredElement = -1;
        public int _pressedElement = -1;
        public int _focusedElement = -1;
        public bool _isCapturingRawInput;
        public Action<Keys>? _onRawKeyCaptured;
        public Action<MouseButton>? _onRawMouseCaptured;
        public Action? _onRawInputCancelled;

        public bool IsCapturingRawInput => _isCapturingRawInput;

        public UiView(params Element[] elements)
        {
                var positioned = new List<(Element Element, Point Origin)>();
                AddElements(elements, Point.Zero);
                _elements = positioned.ToArray();

                void AddElements(Element[] siblings, Point parentOrigin)
                {
                        foreach (var element in siblings)
                        {
                                var origin = parentOrigin + element.Offset;
                                positioned.Add((element, origin));
                                if (element.Children is { } children)
                                {
                                        AddElements(children, origin);
                                }
                        }
                }
        }

        public void BeginRawInputCapture(
                Action<Keys>? onKeyCaptured,
                Action<MouseButton>? onMouseCaptured = null,
                Action? onCancelled = null
        )
        {
                CancelRawInputCapture();
                SetFocusedElement(-1);
                SetHoveredElement(-1);
                _pressedElement = -1;
                _isCapturingRawInput = true;
                _onRawKeyCaptured = onKeyCaptured;
                _onRawMouseCaptured = onMouseCaptured;
                _onRawInputCancelled = onCancelled;
        }

        public void CancelRawInputCapture()
        {
                if (!_isCapturingRawInput)
                {
                        return;
                }

                Action? onCancelled = _onRawInputCancelled;
                ClearRawInputCapture();
                onCancelled?.Invoke();
        }

        public void ClearRawInputCapture()
        {
                _isCapturingRawInput = false;
                _onRawKeyCaptured = null;
                _onRawMouseCaptured = null;
                _onRawInputCancelled = null;
        }

        public void Update()
        {
                if (_isCapturingRawInput)
                {
                        InputSystem.UiCapturedMouse = true;
                        InputSystem.UiCapturedKeyboard = true;
                        HandleRawInputCapture();
                        return;
                }

                var pointer = InputSystem.Pointer;
                var hovered = pointer is Point position ? FindElement(position) : -1;
                SetHoveredElement(hovered);
                UpdateMouseActions(pointer, hovered);

                var hadFocus = _focusedElement >= 0;
                UpdateFocusedElement();

                InputSystem.UiCapturedMouse = _isCapturingRawInput || hovered >= 0 || _pressedElement >= 0;
                InputSystem.UiCapturedKeyboard = _isCapturingRawInput || hadFocus || _focusedElement >= 0;
        }

        public void HandleRawInputCapture()
        {
                if (InputSystem.IsKeyPressed(Keys.Escape))
                {
                        CancelRawInputCapture();
                        return;
                }

                if (TryFindPressedKey(out Keys pressedKey))
                {
                        Action<Keys>? onKeyCaptured = _onRawKeyCaptured;
                        ClearRawInputCapture();
                        onKeyCaptured?.Invoke(pressedKey);
                        return;
                }

                if (TryFindPressedMouseButton(out MouseButton pressedButton))
                {
                        Action<MouseButton>? onMouseCaptured = _onRawMouseCaptured;
                        ClearRawInputCapture();
                        onMouseCaptured?.Invoke(pressedButton);
                }
        }

        public static bool TryFindPressedKey(out Keys pressedKey)
        {
                foreach (Keys key in InputSystem.CurrentKeyboard.GetPressedKeys())
                {
                        if (key != Keys.None && InputSystem.IsKeyPressed(key))
                        {
                                pressedKey = key;
                                return true;
                        }
                }

                pressedKey = Keys.None;
                return false;
        }

        public static bool TryFindPressedMouseButton(out MouseButton pressedButton)
        {
                if (InputSystem.IsMousePressed(MouseButton.Left))
                {
                        pressedButton = MouseButton.Left;
                        return true;
                }

                if (InputSystem.IsMousePressed(MouseButton.Right))
                {
                        pressedButton = MouseButton.Right;
                        return true;
                }

                if (InputSystem.IsMousePressed(MouseButton.Middle))
                {
                        pressedButton = MouseButton.Middle;
                        return true;
                }

                pressedButton = default;
                return false;
        }

        public void UpdateMouseActions(Point? pointer, int hovered)
        {
                if (InputSystem.IsMousePressed(MouseButton.Left))
                {
                        _pressedElement = hovered;
                        SetFocusedElement(IsFocusable(hovered) ? hovered : -1);
                }
                else if (pointer is null)
                {
                        _pressedElement = -1;
                }

                HandleMouseRelease(hovered);
        }

        public void HandleMouseRelease(int hovered)
        {
                if (
                    InputSystem.IsMouseReleased(MouseButton.Left)
                    && hovered >= 0
                    && hovered == _pressedElement
                )
                {
                        _elements[hovered].Element.OnClick?.Invoke();
                }

                if (!InputSystem.IsMouseDown(MouseButton.Left))
                {
                        _pressedElement = -1;
                }
        }

        public void UpdateFocusedElement()
        {
                if (_focusedElement < 0)
                {
                        return;
                }

                if (InputSystem.IsKeyPressed(Keys.Escape))
                {
                        SetFocusedElement(-1);
                        return;
                }

                var onTextInput = _elements[_focusedElement].Element.OnTextInput;
                if (onTextInput is null)
                {
                        return;
                }

                foreach (var character in InputSystem.TextInput)
                {
                        onTextInput(character);
                }
        }

        public bool IsFocusable(int index)
        {
                if (index < 0)
                {
                        return false;
                }

                var element = _elements[index].Element;
                return element.OnTextInput is not null || element.OnFocusChanged is not null;
        }

        public void SetFocusedElement(int focused)
        {
                if (focused == _focusedElement)
                {
                        return;
                }

                var previous = _focusedElement;
                _focusedElement = focused;

                if (previous >= 0)
                {
                        _elements[previous].Element.OnFocusChanged?.Invoke(false);
                }

                if (focused < 0)
                {
                        InputSystem.EndTextInput();
                        return;
                }

                var (element, origin) = _elements[focused];
                element.OnFocusChanged?.Invoke(true);
                if (element.OnTextInput is not null)
                {
                        var size = element.TextInputSize;
                        Rectangle? rect =
                            size.X > 0 && size.Y > 0 ? new Rectangle(origin.X, origin.Y, size.X, size.Y) : null;
                        InputSystem.BeginTextInput(rect);
                }
                else
                {
                        InputSystem.EndTextInput();
                }
        }

        public void Draw(SpriteBatch spriteBatch)
        {
                foreach (var (element, origin) in _elements)
                {
                        element.Draw(spriteBatch, origin);
                }
        }

        public int FindElement(Point pointer)
        {
                for (var index = _elements.Length - 1; index >= 0; index--)
                {
                        var (element, origin) = _elements[index];
                        if (element.HitTest?.Invoke(pointer - origin) == true)
                        {
                                return index;
                        }
                }

                return -1;
        }

        public void SetHoveredElement(int hovered)
        {
                if (hovered == _hoveredElement)
                {
                        return;
                }

                var previous = _hoveredElement;
                _hoveredElement = hovered;

                if (previous >= 0)
                {
                        _elements[previous].Element.OnMouseLeave?.Invoke();
                }

                if (hovered >= 0)
                {
                        _elements[hovered].Element.OnMouseEnter?.Invoke();
                }
        }
}
