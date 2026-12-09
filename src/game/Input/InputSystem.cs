#nullable enable

using System;
using System.Collections.Generic;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Input;

namespace StarBreaker.Input;

public enum MouseButton
{
        Left,
        Middle,
        Right,
}

public static class InputSystem
{
        public static KeyboardState PreviousKeyboard;
        public static KeyboardState CurrentKeyboard;
        public static MouseState PreviousMouse;
        public static MouseState CurrentMouse;
        public static bool HasSample;
        public static bool IsWindowActive;
        public static Point? Pointer;
        public static Point MouseDelta;
        public static int ScrollDelta;
        public static bool UiCapturedMouse;
        public static bool UiCapturedKeyboard;
        public static bool IsInitialized;
        public static bool IsTextInputActive;
        public static readonly List<char> PendingTextInput = new();
        public static readonly List<char> TextInput = new();
        public static string CompositionText = string.Empty;
        public static int CompositionStart;
        public static int CompositionLength;
        public static long CurrentTickId;
        public static bool HasActiveTickId;
        public static int TickUpdateCount;

        public static void Initialize()
        {
                if (IsInitialized)
                {
                        return;
                }

                TextInputEXT.TextInput += OnTextInput;
                TextInputEXT.TextEditing += OnTextEditing;
                IsInitialized = true;
        }

        public static void Shutdown()
        {
                if (!IsInitialized)
                {
                        return;
                }

                EndTextInput();
                TextInputEXT.TextInput -= OnTextInput;
                TextInputEXT.TextEditing -= OnTextEditing;
                Reset();
                IsInitialized = false;
        }

        public static void Reset()
        {
                PreviousKeyboard = default;
                CurrentKeyboard = default;
                PreviousMouse = default;
                CurrentMouse = default;
                HasSample = false;
                IsWindowActive = false;
                Pointer = null;
                MouseDelta = Point.Zero;
                ScrollDelta = 0;
                UiCapturedMouse = false;
                UiCapturedKeyboard = false;
                PendingTextInput.Clear();
                TextInput.Clear();
                ClearComposition();
                CurrentTickId = 0;
                HasActiveTickId = false;
                TickUpdateCount = 0;
        }

        public static void BeginTick()
        {
                CurrentTickId++;
                HasActiveTickId = false;
                TickUpdateCount = 0;
        }

        public static bool IsSameTickSubStep(long tickId)
        {
                return HasActiveTickId && tickId == CurrentTickId;
        }

        public static void Update(bool isActive, Rectangle viewport)
        {
                Update(isActive, viewport, Keyboard.GetState(), Mouse.GetState());
        }

        public static void Update(
                bool isActive,
                Rectangle viewport,
                KeyboardState keyboard,
                MouseState mouse
        )
        {
                HasActiveTickId = false;
                TickUpdateCount = 1;
                SampleInput(isActive, viewport, keyboard, mouse);
        }

        public static void UpdateForTick(long tickId, bool isActive, Rectangle viewport)
        {
                if (IsSameTickSubStep(tickId))
                {
                        AdvanceSubStep(isActive, viewport);
                        return;
                }

                UpdateForTick(tickId, isActive, viewport, Keyboard.GetState(), Mouse.GetState());
        }

        public static void UpdateForTick(
                long tickId,
                bool isActive,
                Rectangle viewport,
                KeyboardState keyboard,
                MouseState mouse
        )
        {
                if (IsSameTickSubStep(tickId))
                {
                        AdvanceSubStep(isActive, viewport);
                        return;
                }

                CurrentTickId = tickId;
                HasActiveTickId = true;
                TickUpdateCount = 1;
                SampleInput(isActive, viewport, keyboard, mouse);
        }

        public static void SampleInput(
                bool isActive,
                Rectangle viewport,
                KeyboardState keyboard,
                MouseState mouse
        )
        {
                PreviousKeyboard = CurrentKeyboard;
                PreviousMouse = CurrentMouse;
                IsWindowActive = isActive;
                UiCapturedMouse = false;
                UiCapturedKeyboard = false;
                FlushTextInput(isActive);

                if (!isActive)
                {
                        CurrentKeyboard = default;
                        CurrentMouse = CreateReleasedMouseState(mouse);
                        HasSample = true;
                        Pointer = null;
                        MouseDelta = Point.Zero;
                        ScrollDelta = 0;
                        return;
                }

                CurrentKeyboard = keyboard;
                CurrentMouse = mouse;
                if (!HasSample)
                {
                        PreviousMouse = CurrentMouse;
                        HasSample = true;
                }

                Pointer = ResolvePointer(viewport, mouse);
                MouseDelta = new Point(
                        CurrentMouse.X - PreviousMouse.X,
                        CurrentMouse.Y - PreviousMouse.Y
                );
                ScrollDelta = CurrentMouse.ScrollWheelValue - PreviousMouse.ScrollWheelValue;
        }

        public static void AdvanceSubStep(bool isActive, Rectangle viewport)
        {
                TickUpdateCount++;
                PreviousKeyboard = CurrentKeyboard;
                PreviousMouse = CurrentMouse;
                IsWindowActive = isActive;
                UiCapturedMouse = false;
                UiCapturedKeyboard = false;
                TextInput.Clear();
                MouseDelta = Point.Zero;
                ScrollDelta = 0;

                if (!isActive)
                {
                        PendingTextInput.Clear();
                        ClearComposition();
                        CurrentKeyboard = default;
                        CurrentMouse = CreateReleasedMouseState(CurrentMouse);
                        Pointer = null;
                        return;
                }

                Pointer = ResolvePointer(viewport, CurrentMouse);
        }

        public static MouseState CreateReleasedMouseState(MouseState mouse)
        {
                return new MouseState(
                        mouse.X,
                        mouse.Y,
                        mouse.ScrollWheelValue,
                        ButtonState.Released,
                        ButtonState.Released,
                        ButtonState.Released,
                        ButtonState.Released,
                        ButtonState.Released
                );
        }

        public static Point? ResolvePointer(Rectangle viewport, MouseState mouse)
        {
                var pointer = new Point(mouse.X, mouse.Y);
                return viewport.Contains(pointer) ? pointer : null;
        }

        public static void FlushTextInput(bool isActive)
        {
                TextInput.Clear();
                if (isActive)
                {
                        TextInput.AddRange(PendingTextInput);
                }
                else
                {
                        ClearComposition();
                }

                PendingTextInput.Clear();
        }

        public static bool IsKeyDown(Keys key)
        {
                return CurrentKeyboard.IsKeyDown(key);
        }

        public static bool IsKeyPressed(Keys key)
        {
                return CurrentKeyboard.IsKeyDown(key) && PreviousKeyboard.IsKeyUp(key);
        }

        public static bool IsKeyReleased(Keys key)
        {
                return CurrentKeyboard.IsKeyUp(key) && PreviousKeyboard.IsKeyDown(key);
        }

        public static ButtonState GetMouseButtonState(MouseState state, MouseButton button)
        {
                return button switch
                {
                        MouseButton.Left => state.LeftButton,
                        MouseButton.Middle => state.MiddleButton,
                        MouseButton.Right => state.RightButton,
                        _ => ButtonState.Released,
                };
        }

        public static bool IsMouseDown(MouseButton button)
        {
                return GetMouseButtonState(CurrentMouse, button) == ButtonState.Pressed;
        }

        public static bool IsMousePressed(MouseButton button)
        {
                return GetMouseButtonState(CurrentMouse, button) == ButtonState.Pressed
                        && GetMouseButtonState(PreviousMouse, button) == ButtonState.Released;
        }

        public static bool IsMouseReleased(MouseButton button)
        {
                return GetMouseButtonState(CurrentMouse, button) == ButtonState.Released
                        && GetMouseButtonState(PreviousMouse, button) == ButtonState.Pressed;
        }

        public static void BeginTextInput(Rectangle? bounds = null)
        {
                if (bounds is Rectangle rect && TextInputEXT.WindowHandle != IntPtr.Zero)
                {
                        TextInputEXT.SetInputRectangle(rect);
                }

                if (!IsTextInputActive)
                {
                        if (TextInputEXT.WindowHandle != IntPtr.Zero)
                        {
                                TextInputEXT.StartTextInput();
                        }

                        IsTextInputActive = true;
                }
        }

        public static void EndTextInput()
        {
                ClearComposition();
                PendingTextInput.Clear();
                if (IsTextInputActive)
                {
                        if (TextInputEXT.WindowHandle != IntPtr.Zero)
                        {
                                TextInputEXT.StopTextInput();
                        }

                        IsTextInputActive = false;
                }
        }

        public static void ClearComposition()
        {
                CompositionText = string.Empty;
                CompositionStart = 0;
                CompositionLength = 0;
        }

        public static void OnTextInput(char character)
        {
                if (IsTextInputActive)
                {
                        PendingTextInput.Add(character);
                }
        }

        public static void OnTextEditing(string text, int start, int length)
        {
                if (!IsTextInputActive)
                {
                        return;
                }

                CompositionText = text ?? string.Empty;
                CompositionStart = start;
                CompositionLength = length;
        }
}
