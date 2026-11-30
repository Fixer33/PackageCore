using System;
using Core.Utilities;
using UnityEngine;

namespace Core.Layout
{
    public enum LayoutOrientation
    {
        Landscape = 0,
        Portrait = 1,
        /// <summary>Width and height are equal.</summary>
        Square = 2,
    }

    /// <summary>
    /// What the screen looks like right now: size, orientation, aspect, safe area and platform. Views pick their
    /// variant from it (see ui-core). Two layouts are equal when all fields are equal.
    /// </summary>
    public readonly struct ScreenLayout : IEquatable<ScreenLayout>
    {
        /// <summary>Screen (or Game view) size in pixels.</summary>
        public readonly Vector2Int Size;
        /// <summary>Safe area in pixels, as <see cref="Screen.safeArea"/> reports it.</summary>
        public readonly Rect SafeArea;
        public readonly PlatformSpecification Platform;

        public ScreenLayout(Vector2Int size, Rect safeArea, PlatformSpecification platform)
        {
            Size = size;
            SafeArea = safeArea;
            Platform = platform;
        }

        public LayoutOrientation Orientation =>
            Size.x > Size.y ? LayoutOrientation.Landscape :
            Size.x < Size.y ? LayoutOrientation.Portrait : LayoutOrientation.Square;

        public bool IsPortrait => Orientation == LayoutOrientation.Portrait;
        public bool IsLandscape => Orientation == LayoutOrientation.Landscape;

        /// <summary>Width / height. 0 when the size is unknown.</summary>
        public float Aspect => Size.y > 0 ? (float)Size.x / Size.y : 0f;

        /// <summary>
        /// Short side / long side, 0..1, the same in both orientations. Phones are about 0.45-0.56, tablets about
        /// 0.65-0.8, square screens 1. Use it for "tablet" conditions.
        /// </summary>
        public float ShortSideRatio
        {
            get
            {
                var longSide = Mathf.Max(Size.x, Size.y);
                return longSide > 0 ? (float)Mathf.Min(Size.x, Size.y) / longSide : 0f;
            }
        }

        /// <summary>The layout of the current screen.</summary>
        public static ScreenLayout FromScreen() =>
            new(new Vector2Int(Screen.width, Screen.height), Screen.safeArea, PlatformUtility.CurrentPlatform);

        public bool Equals(ScreenLayout other) =>
            Size == other.Size && SafeArea == other.SafeArea && Platform == other.Platform;

        public override bool Equals(object obj) => obj is ScreenLayout other && Equals(other);
        public override int GetHashCode() => HashCode.Combine(Size, SafeArea, (int)Platform);
        public static bool operator ==(ScreenLayout a, ScreenLayout b) => a.Equals(b);
        public static bool operator !=(ScreenLayout a, ScreenLayout b) => !a.Equals(b);

        public override string ToString() =>
            $"{Size.x}x{Size.y} {Orientation} (ratio {ShortSideRatio:0.00}), safe area {SafeArea}, {Platform}";
    }
}
