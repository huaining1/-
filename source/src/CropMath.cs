using System;

namespace DramaAdPopup
{
    public struct IntRect : IEquatable<IntRect>
    {
        public int Left;
        public int Top;
        public int Right;
        public int Bottom;

        public int Width { get { return Math.Max(0, Right - Left); } }
        public int Height { get { return Math.Max(0, Bottom - Top); } }

        public IntRect(int left, int top, int right, int bottom)
        {
            Left = left;
            Top = top;
            Right = right;
            Bottom = bottom;
        }

        public bool Equals(IntRect other)
        {
            return Left == other.Left && Top == other.Top && Right == other.Right && Bottom == other.Bottom;
        }

        public override bool Equals(object obj)
        {
            return obj is IntRect && Equals((IntRect)obj);
        }

        public override int GetHashCode()
        {
            unchecked
            {
                int hash = Left;
                hash = (hash * 397) ^ Top;
                hash = (hash * 397) ^ Right;
                hash = (hash * 397) ^ Bottom;
                return hash;
            }
        }
    }

    public static class CropMath
    {
        /// <summary>
        /// Converts normalized [0,1] crop ratios into clamped physical pixel bounds of the source window.
        /// </summary>
        public static IntRect ComputeSourceRect(int srcWidth, int srcHeight, CropRectRatio crop)
        {
            if (srcWidth <= 0) srcWidth = 1;
            if (srcHeight <= 0) srcHeight = 1;

            CropRectRatio safe = (crop ?? new CropRectRatio()).Clamped();

            int left = (int)Math.Round(safe.Left * srcWidth);
            int top = (int)Math.Round(safe.Top * srcHeight);
            int right = (int)Math.Round(safe.Right * srcWidth);
            int bottom = (int)Math.Round(safe.Bottom * srcHeight);

            left = ClampInt(left, 0, Math.Max(0, srcWidth - 1));
            top = ClampInt(top, 0, Math.Max(0, srcHeight - 1));
            right = ClampInt(right, left + 1, srcWidth);
            bottom = ClampInt(bottom, top + 1, srcHeight);

            return new IntRect(left, top, right, bottom);
        }

        /// <summary>
        /// Computes an ideal DIP height for the upper video area given the cropped source aspect ratio.
        /// </summary>
        public static double ComputeVideoAreaHeightDip(
            int srcCropW,
            int srcCropH,
            double popupWidthDip,
            double minHeightDip,
            double maxHeightDip)
        {
            if (srcCropW <= 0 || srcCropH <= 0 || popupWidthDip <= 0)
            {
                return Math.Round(popupWidthDip * 9.0 / 16.0);
            }

            double ideal = popupWidthDip * srcCropH / srcCropW;
            if (ideal < minHeightDip) ideal = minHeightDip;
            if (ideal > maxHeightDip) ideal = maxHeightDip;
            return Math.Round(ideal);
        }

        /// <summary>
        /// Computes a centered, aspect-ratio-preserving destination rectangle inside a container box.
        /// </summary>
        public static IntRect ComputeFitDestinationRect(
            int containerX,
            int containerY,
            int containerW,
            int containerH,
            int srcCropW,
            int srcCropH)
        {
            if (containerW <= 0) containerW = 1;
            if (containerH <= 0) containerH = 1;
            if (srcCropW <= 0 || srcCropH <= 0)
            {
                return new IntRect(containerX, containerY, containerX + containerW, containerY + containerH);
            }

            double scale = Math.Min((double)containerW / srcCropW, (double)containerH / srcCropH);
            int fitW = Math.Max(1, (int)Math.Round(srcCropW * scale));
            int fitH = Math.Max(1, (int)Math.Round(srcCropH * scale));

            int offsetX = (containerW - fitW) / 2;
            int offsetY = (containerH - fitH) / 2;

            return new IntRect(
                containerX + offsetX,
                containerY + offsetY,
                containerX + offsetX + fitW,
                containerY + offsetY + fitH);
        }

        /// <summary>
        /// Maps a physical pixel click point in destination coordinates back to source window coordinates.
        /// </summary>
        public static bool MapDestClickToSourcePoint(
            int clickPxX,
            int clickPxY,
            IntRect destRect,
            IntRect srcRect,
            out int srcX,
            out int srcY)
        {
            srcX = 0;
            srcY = 0;

            if (destRect.Width <= 0 || destRect.Height <= 0 || srcRect.Width <= 0 || srcRect.Height <= 0)
            {
                return false;
            }

            if (clickPxX < destRect.Left || clickPxX >= destRect.Right ||
                clickPxY < destRect.Top || clickPxY >= destRect.Bottom)
            {
                return false;
            }

            double relX = (double)(clickPxX - destRect.Left) / destRect.Width;
            double relY = (double)(clickPxY - destRect.Top) / destRect.Height;

            srcX = srcRect.Left + ClampInt((int)Math.Floor(relX * srcRect.Width), 0, srcRect.Width - 1);
            srcY = srcRect.Top + ClampInt((int)Math.Floor(relY * srcRect.Height), 0, srcRect.Height - 1);
            return true;
        }

        /// <summary>
        /// Computes a centered portrait 9:16 crop preset inside the source dimensions.
        /// </summary>
        public static CropRectRatio ComputeCenteredAspectCrop(int srcWidth, int srcHeight, double targetAspectWOverH)
        {
            if (srcWidth <= 0 || srcHeight <= 0 || targetAspectWOverH <= 0)
            {
                return new CropRectRatio(0.0, 0.0, 1.0, 1.0);
            }

            double currentAspect = (double)srcWidth / srcHeight;
            if (currentAspect > targetAspectWOverH)
            {
                // Source is wider than target aspect: crop horizontally
                double widthRatio = targetAspectWOverH / currentAspect;
                double left = (1.0 - widthRatio) / 2.0;
                return new CropRectRatio(left, 0.0, left + widthRatio, 1.0).Clamped();
            }
            else
            {
                // Source is taller than target aspect: crop vertically
                double heightRatio = currentAspect / targetAspectWOverH;
                double top = (1.0 - heightRatio) / 2.0;
                return new CropRectRatio(0.0, top, 1.0, top + heightRatio).Clamped();
            }
        }

        private static int ClampInt(int value, int min, int max)
        {
            if (value < min) return min;
            if (value > max) return max;
            return value;
        }
    }
}
