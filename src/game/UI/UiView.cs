#nullable enable

using System;
using System.Collections.Generic;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;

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
        Element[]? Children = null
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
            ) { }
    }

    public readonly (Element Element, Point Origin)[] _elements;
    public int _hoveredElement = -1;
    public int _pressedElement = -1;
    public bool _leftButtonWasPressed;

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
            _elements[hovered].Element.OnClick?.Invoke();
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
