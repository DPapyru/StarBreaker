#nullable enable

using System;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;

namespace StarBreaker.UI;

public sealed class UiView
{
    public readonly record struct Element(
        Action<SpriteBatch> Draw,
        Func<Point, bool>? HitTest = null,
        Action? OnClick = null,
        Action? OnMouseEnter = null,
        Action? OnMouseLeave = null
    );

    public readonly Element[] _elements;
    public int _hoveredElement = -1;
    public int _pressedElement = -1;
    public bool _leftButtonWasPressed;

    public UiView(params Element[] elements)
    {
        _elements = elements;
    }

    public void Update(Point? pointer, bool leftButtonPressed)
    {
        var hovered = pointer is Point position ? FindElement(position) : -1;
        SetHoveredElement(hovered);

        if (pointer is null || (leftButtonPressed && !_leftButtonWasPressed))
        {
            _pressedElement = hovered;
        }

        var released = _leftButtonWasPressed && !leftButtonPressed;
        _leftButtonWasPressed = leftButtonPressed;

        if (released && hovered >= 0 && hovered == _pressedElement)
        {
            _elements[hovered].OnClick?.Invoke();
        }
    }

    public void Draw(SpriteBatch spriteBatch)
    {
        foreach (var element in _elements)
        {
            element.Draw(spriteBatch);
        }
    }

    public int FindElement(Point pointer)
    {
        for (var index = _elements.Length - 1; index >= 0; index--)
        {
            if (_elements[index].HitTest?.Invoke(pointer) == true)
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
            _elements[previous].OnMouseLeave?.Invoke();
        }

        if (hovered >= 0)
        {
            _elements[hovered].OnMouseEnter?.Invoke();
        }
    }
}
